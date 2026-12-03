using Alexandria.Common.Settings;
using Alexandria.Common.Settings.Values;

namespace Alexandria.Common.Services;

public interface IUserSettingsService
{
    Task<AppearanceSettingsValue> GetAppearanceAsync(Guid userId, CancellationToken ct = default);
    Task<BehaviorSettingsValue> GetBehaviorAsync(Guid userId, CancellationToken ct = default);
    Task<NotesSettingsValue> GetNotesAsync(Guid userId, CancellationToken ct = default);

    Task SetAppearanceAsync(Guid userId, AppearanceSettingsValue value, Guid updatedBy, CancellationToken ct = default);
    Task SetBehaviorAsync(Guid userId, BehaviorSettingsValue value, Guid updatedBy, CancellationToken ct = default);

    /// <summary>
    /// Saves the notes settings. A chosen attachments folder must be the user's own and not in the
    /// trash.
    /// </summary>
    Task SetNotesAsync(Guid userId, NotesSettingsValue value, Guid updatedBy, CancellationToken ct = default);

    Task<UserSettingsSnapshot> GetAllAsync(Guid userId, CancellationToken ct = default);
    Task ResetAsync(Guid userId, Guid updatedBy, CancellationToken ct = default);
}
