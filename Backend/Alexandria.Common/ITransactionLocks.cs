namespace Alexandria.Common;

/// <summary>
/// Locks that last until the surrounding transaction ends, so two requests can't pick the same
/// free name, or move into a folder while it is being deleted. Call them inside a transaction, and
/// read what the change depends on afterwards. The tree lock comes first, then the names of
/// folders, then the names of files, so two requests never wait for each other.
/// </summary>
public interface ITransactionLocks
{
    /// <summary>
    /// Makes the user's moves, renames, restores, folder deletes and folder uploads go one at a time.
    /// </summary>
    Task LockTreeAsync(Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Keeps the user's folders where they are while something is saved or copied into one. Those run
    /// side by side, but they and anything that takes <see cref="LockTreeAsync"/> wait for each other.
    /// Don't take that one later in the same transaction: two requests doing so would block each other.
    /// </summary>
    Task LockTreeSharedAsync(Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Makes requests that choose a name for a folder inside <paramref name="parentId"/>, or in Home
    /// when it's <c>null</c>, go one at a time.
    /// </summary>
    Task LockDirectoryNamesAsync(Guid? parentId, Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Makes requests that choose a name for a file inside <paramref name="directoryId"/>, or in Home
    /// when it's <c>null</c>, go one at a time.
    /// </summary>
    Task LockFileNamesAsync(Guid? directoryId, Guid ownerId, CancellationToken ct = default);
}
