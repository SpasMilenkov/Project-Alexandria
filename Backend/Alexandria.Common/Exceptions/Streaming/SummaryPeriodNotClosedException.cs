using Alexandria.Common.Summaries;
using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Common.Exceptions.Streaming;

public sealed class SummaryPeriodNotClosedException(SummaryKind kind, SummaryPeriod period)
    : RuleViolationException(
        $"Cannot finalize {kind} summary: the period ending {period.End:yyyy-MM-dd} can be finalized from {period.FinalizableFrom:yyyy-MM-dd}.",
        "To");