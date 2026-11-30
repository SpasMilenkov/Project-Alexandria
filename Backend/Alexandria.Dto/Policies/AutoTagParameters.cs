using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Dto.Policies;

// Source is reserved for a future "apply already-computed enrichments" policy mode and is
// currently ignored by the trigger (a policy dispatch always publishes a fresh enrichment).
public sealed record AutoTagParameters(
    TagSource Source
) : IPolicyRuleParameters;