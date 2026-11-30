using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Dto.Policies;

public sealed record TranscodeParameters(
    AudioRung[] AudioRungs,
    VideoRung[] VideoRungs,
    bool GenerateThumbnail
) : IPolicyRuleParameters;