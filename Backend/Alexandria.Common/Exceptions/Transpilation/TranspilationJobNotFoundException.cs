namespace Alexandria.Common.Exceptions.Transpilation;

public class TranspilationJobNotFoundException(Guid id)
    : NotFoundException($"Transpilation job '{id}' was not found.");