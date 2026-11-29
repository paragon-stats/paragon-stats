using System.Text.Json.Serialization;

namespace ParagonStats.Core.Config;

/// <summary>
/// Source-generated JSON - the PRD AOT-safe serialization decision. A member the
/// types do not have fails the read, as malformed JSON does (security rule 2).
/// </summary>
[JsonSourceGenerationOptions(UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(AppConfig))]
internal sealed partial class AppConfigContext : JsonSerializerContext;
