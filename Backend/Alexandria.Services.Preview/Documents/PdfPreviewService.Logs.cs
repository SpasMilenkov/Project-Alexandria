using Microsoft.Extensions.Logging;

namespace Alexandria.Services.Preview.Documents;

public partial class PdfPreviewService
{
    // GeneratePreviewAsync

    [LoggerMessage(3001, LogLevel.Debug,
        "Generating preview for '{InputPath}' (category: {FileCategory})")]
    private static partial void LogGeneratingPreview(ILogger logger, string inputPath, string fileCategory);

    [LoggerMessage(3002, LogLevel.Warning,
        "Ghostscript could not trim '{InputPath}', falling back to LibreOffice")]
    private static partial void LogPreviewFallback(ILogger logger, Exception ex, string inputPath);

    [LoggerMessage(3003, LogLevel.Debug,
        "Preview generated successfully: '{OutputPath}'")]
    private static partial void LogPreviewGenerated(ILogger logger, string outputPath);

    // LibreOffice

    [LoggerMessage(3010, LogLevel.Debug,
        "Starting LibreOffice conversion: '{InputPath}' -> '{OutputDir}'")]
    private static partial void LogLibreOfficeStarting(ILogger logger, string inputPath, string outputDir);

    [LoggerMessage(3011, LogLevel.Debug,
        "LibreOffice conversion completed: '{InputPath}'")]
    private static partial void LogLibreOfficeCompleted(ILogger logger, string inputPath);

    [LoggerMessage(3013, LogLevel.Error,
        "LibreOffice exited with code {ExitCode} for '{InputPath}': {Error}")]
    private static partial void LogLibreOfficeFailed(ILogger logger, int exitCode, string inputPath, string error);

    [LoggerMessage(3014, LogLevel.Warning,
        "Spreadsheet layout failed for '{InputPath}', exporting with the sheet's own layout: {Error}")]
    private static partial void LogSpreadsheetLayoutFailed(ILogger logger, string inputPath, string error);

    // Ghostscript

    [LoggerMessage(3020, LogLevel.Debug,
        "Starting Ghostscript trim: '{InputPath}' -> max {MaxPages} pages")]
    private static partial void LogGhostscriptStarting(ILogger logger, string inputPath, int maxPages);

    [LoggerMessage(3021, LogLevel.Debug,
        "Ghostscript trim completed: '{OutputPath}'")]
    private static partial void LogGhostscriptCompleted(ILogger logger, string outputPath);

    [LoggerMessage(3023, LogLevel.Error,
        "Ghostscript exited with code {ExitCode} for '{InputPath}': {Error}")]
    private static partial void LogGhostscriptFailed(ILogger logger, int exitCode, string inputPath, string error);

    // Thumbnail
    [LoggerMessage(3040, LogLevel.Debug,
        "Starting thumbnail generation: '{InputPath}' -> max {MaxDimensionPx}px")]
    private static partial void LogThumbnailStarting(ILogger logger, string inputPath, int maxDimensionPx);

    [LoggerMessage(3041, LogLevel.Debug,
        "Thumbnail generated successfully: '{OutputPath}'")]
    private static partial void LogThumbnailCompleted(ILogger logger, string outputPath);

    [LoggerMessage(3042, LogLevel.Warning,
        "pdftocairo failed generating thumbnail for '{InputPath}', falling back to Ghostscript")]
    private static partial void LogThumbnailFallback(ILogger logger, Exception ex, string inputPath);
}