using Alexandria.Dto.Directories;
using Alexandria.Dto.Files;
using Alexandria.Dto.Notes;

namespace Alexandria.Common.Services;

/// <summary>
/// Notes are markdown files anywhere under the owner's Notes folder, a root folder marked as a
/// system folder so it is found by identity rather than by name.
/// </summary>
public interface INoteService
{
    /// <summary>The owner's Notes folder, or null when no note has been created yet.</summary>
    Task<DirectorySummaryDto?> GetNotesFolderAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Returns the owner's Notes folder, creating it at the root on first use. A root folder
    /// already named "Notes" is adopted instead of getting a "Notes 2" next to it.
    /// </summary>
    Task<DirectorySummaryDto> EnsureNotesFolderAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Returns the folder files uploaded from the note editor go to: the one in the notes
    /// settings while it is the owner's and not in the trash. Otherwise a live "Attachments"
    /// folder inside Notes is adopted, or one is created, and the settings are pointed at it so a
    /// rename or move keeps it in use.
    /// </summary>
    Task<DirectorySummaryDto> EnsureAttachmentsFolderAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Creates a note named after <paramref name="title"/> ("Untitled" when blank), in
    /// <paramref name="directoryId"/> or the Notes folder itself. Taken names get a number. The
    /// note starts with <paramref name="content"/>, or empty.
    /// </summary>
    /// <exception cref="Exceptions.Notes.NotesFolderRequiredException">The folder is outside Notes.</exception>
    /// <exception cref="Exceptions.Directories.DirectoryNotFoundException">Missing, trashed or not owned.</exception>
    /// <exception cref="Exceptions.Files.FileContentNotEditableException">The content is over the text limit.</exception>
    Task<FileContentSaveResult> CreateNoteAsync(Guid userId, Guid? directoryId, string? title, string? content,
        CancellationToken ct = default);

    /// <summary>
    /// For a note still called "Untitled", renames it after the first heading or line of
    /// <paramref name="text"/> once that line is finished, numbered when the folder already has
    /// that name. After that it is an ordinary name. Returns the note's name afterwards, or null
    /// when there was nothing to do. Never throws: the version is saved either way, and the next
    /// save tries again.
    /// </summary>
    Task<string?> NameUntitledNoteAsync(Guid fileId, string text, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The excerpt and mention count of each note in <paramref name="fileIds"/>, in request order.
    /// An excerpt is only read from the owner's own files; anything else gets none, so asking
    /// about another account's ids returns nothing about them.
    /// </summary>
    Task<IReadOnlyList<NoteSummaryDto>> GetSummariesAsync(IReadOnlyCollection<Guid> fileIds, Guid userId,
        CancellationToken ct = default);

    /// <summary>Names the file after <paramref name="title"/>, keeping its extension.</summary>
    /// <exception cref="Exceptions.Files.FileRecordNotFoundException">Missing, trashed or not owned.</exception>
    /// <exception cref="Exceptions.Files.FileNameTakenException">Another file in the folder has that name.</exception>
    Task<NoteRenameResult> RenameAsync(Guid fileId, string title, Guid userId, CancellationToken ct = default);
}
