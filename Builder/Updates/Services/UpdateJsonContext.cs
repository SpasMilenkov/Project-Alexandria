using System.Text.Json.Serialization;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

[JsonSerializable(typeof(UpdateRecord))]
[JsonSerializable(typeof(ReleaseManifest))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal sealed partial class UpdateJsonContext : JsonSerializerContext;
