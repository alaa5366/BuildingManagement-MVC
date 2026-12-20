using System.Text.Json;

namespace BuildingManagementMvc;

/// <summary>
/// Encodes server values as safe JavaScript string literals for inline HTML attributes.
/// Razor HTML-encodes attribute values and the browser decodes them again before the
/// handler runs, so a quote inside a name could break out of the string literal.
/// A JSON literal is already quoted and escapes quotes, backslashes and line breaks.
/// </summary>
public static class JsString
{
    /// <summary>Returns a quoted, escaped JavaScript string literal for the value.</summary>
    public static string Literal(object? value) => JsonSerializer.Serialize(value?.ToString() ?? "");

    /// <summary>
    /// Returns a JSON argument array for <c>data-args</c> attributes. Razor
    /// HTML-encodes the JSON, and the browser decodes it back before JSON.parse,
    /// so quotes inside values can never break out of the attribute.
    /// </summary>
    public static string Args(params object?[] values) => JsonSerializer.Serialize(values);
}
