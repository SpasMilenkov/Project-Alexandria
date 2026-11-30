using Alexandria.Data.Models;

namespace Alexandria.Dto.Policies;

public sealed record BackupParameters(
    string DestinationPath,
    BackupFrequency Frequency
) : IPolicyRuleParameters;