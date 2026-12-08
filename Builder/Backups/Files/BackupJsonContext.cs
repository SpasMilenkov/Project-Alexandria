using System.Text.Json.Serialization;
using Builder.Backups.Models;

namespace Builder.Backups.Files;

[JsonSerializable(typeof(BackupManifest))]
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
public partial class BackupJsonContext : JsonSerializerContext;
