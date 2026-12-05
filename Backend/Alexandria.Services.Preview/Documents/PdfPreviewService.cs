using System.Globalization;
using Alexandria.Common.Exceptions.Infrastructure;
using Alexandria.Common.Exceptions.Preview;
using Alexandria.Common.Exceptions.Preview.Documents;
using Alexandria.Common.Processes;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Microsoft.Extensions.Logging;

namespace Alexandria.Services.Preview.Documents;

public partial class PdfPreviewService(ILogger<PdfPreviewService> logger) : IPdfPreviewService
{
    /// <summary>
    /// How many pages a document, presentation or PDF preview keeps. Links into a file can only
    /// open a page the preview has, so the frontend reads this from the generated MIME catalog.
    /// </summary>
    public const int PreviewPageLimit = 5;

    private const int ThumbnailMaxDimensionPx = 320;

    // Below this a sheet's text gets too small to read, so wider sheets continue on the next page.
    private const int SpreadsheetMinScalePercent = 40;

    // The script exits with 3 when LibreOffice dies under it. Any other failure, including Python
    // being unable to start the script, leaves LibreOffice able to try the plain export.
    private const int SpreadsheetOfficeDiedExitCode = 3;

    private const string SpreadsheetScriptName = "spreadsheet_preview.py";

    private static readonly string SpreadsheetScriptPath =
        Path.Combine(AppContext.BaseDirectory, "Documents", "Scripts", SpreadsheetScriptName);

    // LibreOffice applies the page range to whatever kind of document it opened, whichever export
    // filter is named, so this one option serves text, spreadsheets, presentations and PDFs alike.
    private static readonly string LibreOfficePdfExport =
        $$$"""pdf:writer_pdf_Export:{"PageRange":{"type":"string","value":"1-{{{PreviewPageLimit}}}"}}""";

    // The steps of one preview, fallback included, must total less than the job recovery stall
    // threshold, because preview jobs send no heartbeat and would otherwise be failed while running.
    private static readonly TimeSpan LibreOfficeTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan GhostscriptTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan PdftocairoTimeout = TimeSpan.FromMinutes(2);

    /// <inheritdoc>
    public async Task<PdfPreviewResult> GeneratePreviewAsync(string inputPath, FileCategory fileCategory,
        CancellationToken ct)
    {
        LogGeneratingPreview(logger, inputPath, fileCategory.ToString());

        var previewPath = fileCategory switch
        {
            FileCategory.Pdf => await TrimPdfAsync(inputPath, ct),
            FileCategory.Spreadsheet => await ExportSpreadsheetAsync(inputPath, ct),
            _ => await ConvertToPreviewPdfAsync(inputPath, ct)
        };

        var thumbnailPath = await GenerateThumbnailAsync(previewPath, ct);

        LogPreviewGenerated(logger, previewPath);
        return new PdfPreviewResult(previewPath, thumbnailPath);
    }

    /// <inheritdoc/>
    public async Task<string> GenerateThumbnailAsync(string inputPdfPath, CancellationToken ct)
    {
        var outputBasePath = Path.Combine(
            Path.GetDirectoryName(inputPdfPath) ?? Path.GetTempPath(),
            $"{Path.GetFileNameWithoutExtension(inputPdfPath)}_thumb");
        var expectedOutput = $"{outputBasePath}.png";

        LogThumbnailStarting(logger, inputPdfPath, ThumbnailMaxDimensionPx);

        try
        {
            await RunPdftocairoAsync(inputPdfPath, outputBasePath, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogThumbnailFallback(logger, ex, inputPdfPath);
            await RunGhostscriptThumbnailAsync(inputPdfPath, expectedOutput, ct);
        }

        if (!File.Exists(expectedOutput))
            throw new ThumbnailException(inputPdfPath, expectedOutput);

        LogThumbnailCompleted(logger, expectedOutput);
        return expectedOutput;
    }

    private async Task RunPdftocairoAsync(string inputPdfPath, string outputBasePath, CancellationToken ct)
    {
        var result = await ExternalProcess.RunAsync(
            "pdftocairo",
            $"-png -f 1 -l 1 -scale-to {ThumbnailMaxDimensionPx} -singlefile " +
            $"\"{inputPdfPath}\" \"{outputBasePath}\"",
            PdftocairoTimeout,
            logger,
            ct);

        if (result.ExitCode != 0)
            throw new ThumbnailException(inputPdfPath, result.ExitCode, result.StdErrTail);
    }

    private async Task RunGhostscriptThumbnailAsync(string inputPdfPath, string outputPath, CancellationToken ct)
    {
        var result = await ExternalProcess.RunAsync(
            "gs",
            $"-dNOPAUSE -dBATCH -dSAFER -dFirstPage=1 -dLastPage=1 " +
            $"-sDEVICE=png16m -r150 -dPDFFitPage " +
            $"-sOutputFile=\"{outputPath}\" \"{inputPdfPath}\"",
            GhostscriptTimeout,
            logger,
            ct);

        if (result.ExitCode != 0)
            throw new ThumbnailException(inputPdfPath, result.ExitCode, result.StdErrTail);
    }

    private async Task<string> TrimPdfAsync(string inputPath, CancellationToken ct)
    {
        try
        {
            return await TrimPdfWithGhostscriptAsync(inputPath, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // LibreOffice can still read some PDFs that Ghostscript rejects.
            LogPreviewFallback(logger, ex, inputPath);
            return await ConvertToPreviewPdfAsync(inputPath, ct);
        }
    }

    private async Task<string> ConvertToPreviewPdfAsync(string inputPath, CancellationToken ct)
    {
        var workDir = Path.GetDirectoryName(inputPath) ?? Path.GetTempPath();
        var name = Path.GetFileNameWithoutExtension(inputPath);

        // LibreOffice names its output after the input, which for a PDF source is the source itself.
        var outputDir = Directory.CreateDirectory(Path.Combine(workDir, $"{name}_libreoffice")).FullName;
        var convertedPath = Path.Combine(outputDir, $"{name}.pdf");
        var previewPath = Path.Combine(workDir, $"{name}_preview.pdf");

        LogLibreOfficeStarting(logger, inputPath, outputDir);

        var result = await RunLibreOfficeAsync(
            inputPath,
            [
                "libreoffice", "--headless",
                "--convert-to", LibreOfficePdfExport,
                "--outdir", outputDir,
                inputPath
            ],
            "libreoffice",
            workDir,
            ct);

        if (result.ExitCode != 0)
        {
            LogLibreOfficeFailed(logger, result.ExitCode, inputPath, result.StdErrTail);
            throw new LibreOfficeException(inputPath, result.ExitCode, result.StdErrTail);
        }

        if (!File.Exists(convertedPath))
            throw new LibreOfficeException(inputPath, convertedPath);

        File.Move(convertedPath, previewPath, overwrite: true);

        LogLibreOfficeCompleted(logger, inputPath);
        return previewPath;
    }

    private async Task<string> ExportSpreadsheetAsync(string inputPath, CancellationToken ct)
    {
        var workDir = Path.GetDirectoryName(inputPath) ?? Path.GetTempPath();
        var name = Path.GetFileNameWithoutExtension(inputPath);
        var scriptDir = Directory.CreateDirectory(Path.Combine(workDir, $"{name}_spreadsheet")).FullName;
        var previewPath = Path.Combine(workDir, $"{name}_preview.pdf");

        LogLibreOfficeStarting(logger, inputPath, scriptDir);

        var result = await RunLibreOfficeAsync(
            inputPath,
            [
                "python3", "-I", SpreadsheetScriptPath,
                inputPath, previewPath, scriptDir,
                PreviewPageLimit.ToString(CultureInfo.InvariantCulture),
                SpreadsheetMinScalePercent.ToString(CultureInfo.InvariantCulture)
            ],
            SpreadsheetScriptName,
            workDir,
            ct);

        // Running the same file through LibreOffice again would only hit the same crash or
        // memory limit.
        if (result.ExitCode == SpreadsheetOfficeDiedExitCode)
        {
            LogLibreOfficeFailed(logger, result.ExitCode, inputPath, result.StdErrTail);
            throw new LibreOfficeException(inputPath, result.ExitCode, result.StdErrTail);
        }

        if (result.ExitCode != 0)
        {
            // LibreOffice itself was fine, so the plain export still gives a preview, only with
            // the sheet's own print layout.
            LogSpreadsheetLayoutFailed(logger, inputPath, result.StdErrTail);
            return await ConvertToPreviewPdfAsync(inputPath, ct);
        }

        if (!File.Exists(previewPath))
            throw new LibreOfficeException(inputPath, previewPath);

        LogLibreOfficeCompleted(logger, inputPath);
        return previewPath;
    }

    private async Task<ExternalProcessResult> RunLibreOfficeAsync(
        string inputPath,
        IReadOnlyList<string> command,
        string displayName,
        string workDir,
        CancellationToken ct)
    {
        try
        {
            // LibreOffice loads the whole file even when it exports only the first pages. At the
            // highest OOM score it is the process the kernel kills when the worker's memory limit
            // is reached, so a file that inflates past the limit fails its own job and the
            // worker keeps running.
            return await ExternalProcess.RunAsync(
                "choom",
                ["-n", "1000", "--", .. command],
                displayName,
                LibreOfficeTimeout,
                // LibreOffice keeps large working files in TMPDIR and cannot remove them if it is
                // killed, so they have to land somewhere that gets cleaned up without its help.
                new Dictionary<string, string> { ["TMPDIR"] = workDir },
                logger,
                ct);
        }
        catch (ExternalProcessTimeoutException ex)
        {
            throw new LibreOfficeException(inputPath, LibreOfficeTimeout, ex);
        }
    }

    private async Task<string> TrimPdfWithGhostscriptAsync(string inputPdfPath, CancellationToken ct)
    {
        var outputPath = Path.Combine(
            Path.GetDirectoryName(inputPdfPath) ?? Path.GetTempPath(),
            $"{Path.GetFileNameWithoutExtension(inputPdfPath)}_preview.pdf");

        LogGhostscriptStarting(logger, inputPdfPath, PreviewPageLimit);

        var result = await ExternalProcess.RunAsync(
            "gs",
            $"-dNOPAUSE -dBATCH -dSAFER -sDEVICE=pdfwrite " +
            $"-dFirstPage=1 -dLastPage={PreviewPageLimit} " +
            $"-sOutputFile=\"{outputPath}\" \"{inputPdfPath}\"",
            GhostscriptTimeout,
            logger,
            ct);

        if (result.ExitCode != 0)
        {
            LogGhostscriptFailed(logger, result.ExitCode, inputPdfPath, result.StdErrTail);
            throw new GhostscriptException(inputPdfPath, result.ExitCode, result.StdErrTail);
        }

        if (!File.Exists(outputPath))
            throw new GhostscriptException(inputPdfPath, outputPath);

        LogGhostscriptCompleted(logger, outputPath);
        return outputPath;
    }
}
