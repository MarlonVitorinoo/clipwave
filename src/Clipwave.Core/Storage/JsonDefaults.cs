using System.Text.Json;
using System.Text.Json.Serialization;

namespace Clipwave.Core.Storage;

/// <summary>One JSON dialect for settings and the clip index: camelCase, kebab-case enums.</summary>
public static class JsonDefaults
{
    public static JsonSerializerOptions Options { get; } = Create();

    public static JsonSerializerOptions Create() => new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower) }
    };
}
