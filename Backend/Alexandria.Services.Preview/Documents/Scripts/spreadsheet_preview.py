"""Exports the first pages of a spreadsheet to PDF with a layout that suits a preview.

Usage: spreadsheet_preview.py <input> <output.pdf> <work dir> <page limit> <min scale %>

The command-line export keeps each sheet's own print layout, where a wide sheet is cut into
column strips that run down first, so the first pages show only the leftmost columns. This
script switches wide sheets to landscape and shrinks each sheet to the page width as long as
the scale stays at or above the minimum. A sheet too wide for that is split into as few column
strips as the minimum allows, at the largest scale that keeps it to that many, so no strip is
left nearly empty. Pages run left to right so the next columns follow, and the first row repeats.
The print area is set to the used columns and only the rows that can reach the exported pages,
which replaces any print area the file had.

Exit codes: 0 done, 3 LibreOffice itself crashed or was killed, anything else this script failed.
"""

import os
import signal
import subprocess
import sys
import time
import traceback
import uuid

import uno
from com.sun.star.beans import PropertyValue
from com.sun.star.connection import NoConnectException
from com.sun.star.lang import DisposedException

CONNECT_TIMEOUT_SECONDS = 60
SHUTDOWN_WAIT_SECONDS = 30

# LibreOffice runs under a launcher that only exits once it has noticed LibreOffice is gone.
LAUNCHER_EXIT_WAIT_SECONDS = 5

# Bounds the row walk on a sheet whose rows are mostly hidden or very short.
MAX_PRINTED_ROWS = 20000

# com.sun.star.document.MacroExecMode.NEVER_EXECUTE and UpdateDocMode.NO_UPDATE: an uploaded
# file must not run its macros or fetch its external links.
NEVER_EXECUTE = 0
NO_UPDATE = 0

EMPTY_CELL = uno.Enum("com.sun.star.table.CellContentType", "EMPTY")

EXIT_SCRIPT_FAILED = 1
# Not 2, which Python itself exits with when it cannot open this file.
EXIT_OFFICE_DIED = 3


def prop(name, value):
    p = PropertyValue()
    p.Name = name
    p.Value = value
    return p


def connect(office, pipe):
    local = uno.getComponentContext()
    resolver = local.ServiceManager.createInstanceWithContext(
        "com.sun.star.bridge.UnoUrlResolver", local)
    deadline = time.monotonic() + CONNECT_TIMEOUT_SECONDS

    while True:
        try:
            return resolver.resolve(f"uno:pipe,name={pipe};urp;StarOffice.ComponentContext")
        except NoConnectException:
            if office.poll() is not None or time.monotonic() > deadline:
                raise
            time.sleep(0.2)


def used_end(sheet):
    cursor = sheet.createCursor()
    cursor.gotoEndOfUsedArea(False)
    return cursor.RangeAddress.EndColumn, cursor.RangeAddress.EndRow


def column_widths(sheet, last_column, stop_at):
    """Widths of the visible used columns in 1/100 mm, read only until their total passes stop_at."""
    columns = sheet.Columns
    widths = []
    total = 0

    for index in range(last_column + 1):
        column = columns.getByIndex(index)
        if not column.IsVisible:
            continue

        widths.append(column.Width)
        total += column.Width
        if total > stop_at:
            break

    return widths


def limit_print_area(sheet, last_column, last_row, reach):
    """Prints only the rows that can reach the exported pages.

    Every layout change and the export itself repaginate the whole print area, which takes
    seconds per step on a sheet with hundreds of thousands of rows.
    """
    rows = sheet.Rows
    height = 0
    row = 0

    while row < min(last_row, MAX_PRINTED_ROWS) and height <= reach:
        current = rows.getByIndex(row)
        if current.IsVisible:
            height += current.Height
        row += 1

    sheet.setPrintAreas((sheet.getCellRangeByPosition(0, 0, last_column, row).RangeAddress,))


def strips_needed(widths, scale, printable):
    """How many column strips LibreOffice cuts the sheet into: it fills a page column by column."""
    strips = 1
    used = 0

    for width in widths:
        scaled = width * scale / 100
        if used > 0 and used + scaled > printable:
            strips += 1
            used = 0
        used += scaled

    return strips


def choose_scale(widths, printable, min_scale, max_strips):
    total = max(sum(widths), 1)
    fitting = int(printable * 100 / total)

    if fitting >= min_scale:
        return min(100, fitting)

    strips = strips_needed(widths, min_scale, printable)

    # Only the first strips of the first rows are exported, so balancing more is pointless.
    if strips > max_strips:
        return min_scale

    for scale in range(100, min_scale, -1):
        if strips_needed(widths, scale, printable) <= strips:
            return scale

    return min_scale


def page_size(style, landscape):
    short_side = min(style.Width, style.Height)
    long_side = max(style.Width, style.Height)
    if landscape:
        return long_side, short_side
    return short_side, long_side


def lay_out_style(style, sheets_widths, min_scale, max_strips):
    portrait_width, _ = page_size(style, landscape=False)
    portrait_printable = portrait_width - style.LeftMargin - style.RightMargin
    landscape = any(sum(widths) > portrait_printable for widths in sheets_widths)

    style.IsLandscape = landscape
    style.Width, style.Height = page_size(style, landscape)

    # A small margin keeps rounding inside LibreOffice from pushing the last column to a new strip.
    printable = (style.Width - style.LeftMargin - style.RightMargin) * 0.98

    style.ScaleToPagesX = 0
    style.ScaleToPagesY = 0
    style.PageScale = min(choose_scale(widths, printable, min_scale, max_strips) for widths in sheets_widths)
    style.PrintDownFirst = False
    style.HeaderIsOn = False
    style.FooterIsOn = False


def lay_out(doc, min_scale, page_limit):
    styles = doc.StyleFamilies.getByName("PageStyles")
    widths_by_style = {}

    laid_out = 0

    # Sheets can share a page style, so each style gets the smallest scale its sheets need.
    for sheet in doc.Sheets:
        # Every sheet with content starts on a new page, so later sheets never reach the
        # export, and laying them out only costs time on a workbook with many sheets.
        if laid_out >= page_limit:
            break

        try:
            style = styles.getByName(sheet.PageStyle)
            last_column, last_row = used_end(sheet)

            # An empty sheet prints no page, so it does not count towards the limit.
            if last_column == 0 and last_row == 0 and sheet.getCellByPosition(0, 0).Type == EMPTY_CELL:
                continue

            laid_out += 1

            # No exported page can be longer or wider than the page's long side at the minimum
            # scale, so nothing past page_limit of those can reach the export.
            reach = max(style.Width, style.Height) * page_limit * 100 // min_scale

            # The print area goes first so that the later changes repaginate only these rows.
            limit_print_area(sheet, last_column, last_row, reach)

            widths = column_widths(sheet, last_column, reach)
            widths_by_style.setdefault(sheet.PageStyle, []).append(widths)

            sheet.setTitleRows(sheet.getCellRangeByPosition(0, 0, last_column, 0).RangeAddress)
            sheet.PrintTitleRows = True
        except Exception:
            print(f"Keeping the original layout of sheet '{sheet.Name}':", file=sys.stderr)
            traceback.print_exc()

    for name, sheets_widths in widths_by_style.items():
        try:
            lay_out_style(styles.getByName(name), sheets_widths, min_scale, page_limit)
        except Exception:
            print(f"Keeping the original page style '{name}':", file=sys.stderr)
            traceback.print_exc()


def export(desktop, source, target, page_limit, min_scale):
    doc = desktop.loadComponentFromURL(uno.systemPathToFileUrl(source), "_blank", 0, (
        prop("Hidden", True),
        prop("ReadOnly", True),
        prop("MacroExecutionMode", NEVER_EXECUTE),
        prop("UpdateDocMode", NO_UPDATE),
    ))

    try:
        if doc.supportsService("com.sun.star.sheet.SpreadsheetDocument"):
            lay_out(doc, min_scale, page_limit)

        # PyUNO only passes FilterData as a typed sequence through uno.invoke; a plain tuple is
        # silently ignored and the whole document is exported.
        filter_data = uno.Any(
            "[]com.sun.star.beans.PropertyValue", (prop("PageRange", f"1-{page_limit}"),))
        uno.invoke(doc, "storeToURL", (uno.systemPathToFileUrl(target), (
            prop("FilterName", "calc_pdf_Export"),
            prop("FilterData", filter_data),
        )))
    finally:
        doc.close(True)


def office_died(error, office):
    try:
        office.wait(timeout=LAUNCHER_EXIT_WAIT_SECONDS)
        return True
    except subprocess.TimeoutExpired:
        # A dropped connection means LibreOffice is gone even if its launcher has not caught up.
        return isinstance(error, DisposedException)


def stop(office, desktop):
    if desktop is not None and office.poll() is None:
        try:
            desktop.terminate()
            office.wait(timeout=SHUTDOWN_WAIT_SECONDS)
        except subprocess.TimeoutExpired:
            print("LibreOffice did not shut down in time and was killed.", file=sys.stderr)
        except Exception:
            print("LibreOffice did not accept the shutdown request and was killed:", file=sys.stderr)
            traceback.print_exc()

    # Killing the launcher alone would leave LibreOffice running in the worker, so the whole
    # process group goes, which also covers a start that never got as far as connecting.
    try:
        os.killpg(office.pid, signal.SIGKILL)
    except ProcessLookupError:
        # Nothing left in the group, which is the normal case after a clean shutdown.
        return

    office.wait()


def main():
    source, target, work_dir = sys.argv[1], sys.argv[2], sys.argv[3]
    page_limit, min_scale = int(sys.argv[4]), int(sys.argv[5])

    # A profile of its own keeps this instance apart from any other LibreOffice run, and it is
    # deleted with the job's folder.
    profile = uno.systemPathToFileUrl(os.path.join(work_dir, "lo-profile"))
    pipe = f"alexandria-preview-{uuid.uuid4().hex}"
    office = subprocess.Popen([
        "soffice", "--headless", "--invisible", "--norestore", "--nolockcheck", "--nodefault",
        f"-env:UserInstallation={profile}",
        f"--accept=pipe,name={pipe};urp;",
    ], start_new_session=True)
    desktop = None

    try:
        context = connect(office, pipe)
        desktop = context.ServiceManager.createInstanceWithContext(
            "com.sun.star.frame.Desktop", context)
        export(desktop, source, target, page_limit, min_scale)
        return 0
    except Exception as error:
        traceback.print_exc()
        if office_died(error, office):
            # Nothing is left to ask for a clean shutdown, and asking would only log a second error.
            desktop = None
            print(f"LibreOffice exited with code {office.poll()}.", file=sys.stderr)
            return EXIT_OFFICE_DIED
        return EXIT_SCRIPT_FAILED
    finally:
        stop(office, desktop)


sys.exit(main())
