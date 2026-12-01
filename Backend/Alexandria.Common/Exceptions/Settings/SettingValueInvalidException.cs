namespace Alexandria.Common.Exceptions.Settings;

public sealed class SettingValueInvalidException(string message)
    : InvalidInputException(message);