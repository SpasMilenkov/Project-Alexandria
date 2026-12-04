using Alexandria.Common.Exceptions.Content;
using Alexandria.Common.Exceptions.Transpilation;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;

namespace Alexandria.Common.Services;

public interface ITranspilationJobService
{
    /// <summary>
    /// Creates a new transpilation job for the specified content object.
    /// </summary>
    /// <param name="versionId">The id of the file version.</param>
    /// <param name="audioRungs">How many variants of differing quality will be generated
    /// from the same source when transpiling audio</param>
    /// <param name="videoRungs">How many variants of differing quality will be generated
    /// from the same source when transpiling video</param>
    /// <param name="userId">The id the user that owns the file version.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The created transpilation job.</returns>
    /// <exception cref="ContentObjectNotFoundException">
    /// Thrown when no content object exists that is linked to the passed version and user Id/>.
    /// </exception>
    /// <exception cref="TranspilationJobConflictException">
    /// Thrown when a job with status <see cref="JobStatus.Queued"/> or
    /// <see cref="JobStatus.Processing"/> already exists for the content object.
    /// </exception>
    Task<TranspilationJobDto> CreateJobAsync(
        Guid versionId,
        Guid userId,
        AudioRung[] audioRungs,
        VideoRung[] videoRungs,
        CancellationToken ct = default);

    /// <summary>
    /// Returns the transpilation job DTO with the file name and the version number
    /// </summary>
    /// <param name="ct">Cancellation token</param>
    /// <returns>The job with file name and version number</returns>
    Task<PaginatedResult<TranspilationJobWithDetailsDto>> GetWithDetailsAsync(TranspilationJobQuery query,
        CancellationToken ct = default);

    /// <summary>
    ///  Handles status change with requing and cleaning of the old files
    /// </summary>
    /// <param name="jobId">The job Id</param>
    /// <param name="userId">The user Id</param>
    /// <param name="targetStatus">The statues we are trying to change to</param>
    /// <param name="audioRungs">Audio rungs</param>
    /// <param name="videoRungs">Video rungs</param>
    /// <param name="ct">Cancellation token</param>
    /// <returns></returns>
    Task UpdateStatusAsync(
        Guid jobId,
        Guid userId,
        JobStatus targetStatus,
        AudioRung[]? audioRungs = null,
        VideoRung[]? videoRungs = null,
        CancellationToken ct = default);
}
