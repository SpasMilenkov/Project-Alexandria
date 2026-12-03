namespace Alexandria.Data.Models.Enumerators;

/// <summary>
/// What an upload does when its folder already holds a file with the same name.
/// </summary>
public enum NameTakenAction
{
    /// <summary>The upload becomes that file's next version.</summary>
    NewVersion = 0,

    /// <summary>The upload becomes a new file, named "photo 2.jpg" and up.</summary>
    KeepBoth = 1,
}
