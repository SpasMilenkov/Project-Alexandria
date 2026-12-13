using System.Text.Json.Serialization;

namespace Builder.Backups.Status;

// Enums as names, so the server does not depend on their order.
[JsonSerializable(typeof(BackupStatus))]
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
internal partial class BackupStatusJsonContext : JsonSerializerContext;
