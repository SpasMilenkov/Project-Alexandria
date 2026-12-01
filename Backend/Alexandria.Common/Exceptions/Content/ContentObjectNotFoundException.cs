namespace Alexandria.Common.Exceptions.Content;

public class ContentObjectNotFoundException(Guid id)
    : NotFoundException($"Content object for file version with Id '{id}' was not found.");