using System.Text.Json.Serialization;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest.Services;

[JsonSerializable(typeof(BackupSettings))]
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class PgBackRestJsonContext : JsonSerializerContext;
