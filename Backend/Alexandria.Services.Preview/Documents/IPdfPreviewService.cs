using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;

namespace Alexandria.Services.Preview.Documents;

/// <summary>
/// Generates PDF preview files from various document formats by delegating to
/// LibreOffice (for conversion) and Ghostscript (for page trimming).
/// Everything is written next to the input file, including intermediate files that are left
/// behind on failure, so callers should give each input its own folder and delete the folder.
/// </summary>
public interface IPdfPreviewService
{
    /// <summary>
    /// Generates a PDF preview of the first <see cref="PdfPreviewService.PreviewPageLimit"/> pages of
    /// the given file, plus a thumbnail of its first page. A PDF is trimmed with Ghostscript and
    /// falls back to LibreOffice if Ghostscript cannot read it. Every other file is exported by
    /// LibreOffice, which writes only those pages. A spreadsheet is first laid out for reading:
    /// shrunk towards the page width, landscape when wide, with further columns on the next page
    /// and the first row repeated.
    /// </summary>
    /// <param name="inputPath">Absolute path to the source file on disk. It is left in place.</param>
    /// <param name="fileCategory">
    /// The category of the source file; <see cref="FileCategory.Pdf"/> and
    /// <see cref="FileCategory.Spreadsheet"/> get their own handling.
    /// </param>
    /// <param name="ct">Token for cooperative cancellation.</param>
    /// <returns>The paths to the preview PDF and its thumbnail.</returns>
    /// <exception cref="Alexandria.Common.Exceptions.Preview.Documents.LibreOfficeException">
    /// LibreOffice failed, timed out, was killed for using too much memory, or wrote no output.
    /// </exception>
    Task<PdfPreviewResult> GeneratePreviewAsync(string inputPath, FileCategory fileCategory, CancellationToken ct);

    Task<string> GenerateThumbnailAsync(string inputPdfPath, CancellationToken ct);
}