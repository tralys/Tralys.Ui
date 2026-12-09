using System.Text.Json;
using System.Text.Json.Serialization;
using ModelContextProtocol;

namespace Tralys.Ui.Mcp;

/// <summary>Checks a tool's arguments, throwing a hint the caller can act on, and writes its answers as JSON.</summary>
public static class McpArgs
{
    /// <summary>Rejects a count below 1 before it reaches a loop.</summary>
    public static int RequirePositive(int value, string name) =>
        value > 0 ? value : throw new McpException($"{name} must be greater than 0 (got {value})");

    /// <summary>Rejects NaN and infinity before they reach state they would corrupt.</summary>
    public static float RequireFinite(float value, string name) =>
        float.IsFinite(value)
            ? value
            : throw new McpException($"{name} must be a finite number (got {value})");

    public static string RequireNonEmpty(string? value, string name) =>
        string.IsNullOrWhiteSpace(value)
            ? throw new McpException($"{name} must not be empty")
            : value;

    /// <summary>Parses <paramref name="value"/> as a named member of <typeparamref name="TEnum"/>, ignoring case; a
    /// flags enum takes several, comma-separated.</summary>
    public static TEnum RequireEnum<TEnum>(string value, string name)
        where TEnum : struct, Enum
    {
        if (Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) && IsNamed(parsed))
            return parsed;
        throw new McpException(
            $"unknown {name} '{value}' — one of: {string.Join(", ", Enum.GetNames<TEnum>())}"
        );
    }

    /// <summary>The modifiers a tool's argument names, such as "Shift,Control"; null or empty holds none.</summary>
    public static ModifierKeys Modifiers(string? modifiers) =>
        string.IsNullOrWhiteSpace(modifiers)
            ? ModifierKeys.None
            : RequireEnum<ModifierKeys>(modifiers, nameof(modifiers));

    // A parse takes any number; a flags value is named when ToString can spell every set bit by name.
    static bool IsNamed<TEnum>(TEnum value)
        where TEnum : struct, Enum =>
        typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false)
            ? value.ToString() is var text && !char.IsAsciiDigit(text[0]) && text[0] != '-'
            : Enum.IsDefined(value);

    /// <summary>Writes <paramref name="value"/> as JSON, for the dictionaries, lists and boxed numbers and flags a tool
    /// answers with.</summary>
    /// <exception cref="InvalidOperationException">The type is not one a tool answers with.</exception>
    public static string Json<T>(T value) =>
        JsonSerializer.Serialize(
            value,
            McpJsonContext.Default.GetTypeInfo(typeof(T))
                ?? throw new InvalidOperationException(
                    $"MCP JSON type '{typeof(T).FullName}' is not registered."
                )
        );

    /// <summary>An answer that only says the call worked.</summary>
    public static string Ok(string message) =>
        Json(new Dictionary<string, object?> { ["ok"] = true, ["message"] = message });
}

[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(Dictionary<string, object?>))]
[JsonSerializable(typeof(List<Dictionary<string, object?>>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(List<int>))]
[JsonSerializable(typeof(List<long>))]
[JsonSerializable(typeof(int[]))]
[JsonSerializable(typeof(long[]))]
[JsonSerializable(typeof(string[]))]
// A boxed value in a dictionary is written by its runtime type, which the context must know.
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
partial class McpJsonContext : JsonSerializerContext;
