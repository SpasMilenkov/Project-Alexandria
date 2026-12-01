namespace Alexandria.Common.Exceptions;

/// <summary>
/// A failure the caller can act on, such as a missing record or a conflicting change. The API turns
/// each category into its status code in one place, so services throw these instead of endpoints
/// catching them one by one. Anything that is not a domain exception is a server fault.
/// </summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message, string? field = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Field = field;
    }

    /// <summary>The request field the failure is about, when one fits.</summary>
    public string? Field { get; }

    /// <summary>Every message the caller should see. Most exceptions carry one.</summary>
    public virtual IReadOnlyList<DomainError> Errors => [new DomainError(Field, Message)];
}