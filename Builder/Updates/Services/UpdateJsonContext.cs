using System.Text.Json.Serialization;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

[JsonSerializable(typeof(UpdateRecord))]
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
internal sealed partial class UpdateJsonContext : JsonSerializerContext;
