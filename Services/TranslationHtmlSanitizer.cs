using System.Text.RegularExpressions;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Sanitizes translation values before they are stored: translations are rendered
/// as raw HTML in some views, so only a small whitelist of formatting markup is
/// kept and scripts, event handlers and links are stripped.
/// </summary>
public static class TranslationHtmlSanitizer
{
    private static readonly HashSet<string> AllowedTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "b", "strong", "i", "em", "u", "small", "span", "br"
    };

    private static readonly HashSet<string> VoidTags = new(StringComparer.OrdinalIgnoreCase) { "br" };

    private static readonly Regex DangerousElement = new(
        @"<\s*(script|style|iframe|object|embed|svg|math|template|noscript)[^>]*>.*?<\s*/\s*\1\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex DangerousVoid = new(
        @"<\s*(script|style|iframe|object|embed|svg|math|link|meta|base|form|input|button)[^>]*?/?>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex AnyTag = new(
        @"<\s*(/?)\s*([a-zA-Z][a-zA-Z0-9]*)((?:[^>""']|""[^""]*""|'[^']*')*)>",
        RegexOptions.Compiled);

    private static readonly Regex SafeClass = new(
        @"class\s*=\s*[""']([a-zA-Z0-9 _-]+)[""']",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Strips everything except a safe subset of formatting markup.</summary>
    public static string Sanitize(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var result = DangerousElement.Replace(value, "");
        result = DangerousVoid.Replace(result, "");
        result = AnyTag.Replace(result, match =>
        {
            var closing = match.Groups[1].Value.Length > 0;
            var tag = match.Groups[2].Value.ToLowerInvariant();
            if (!AllowedTags.Contains(tag)) return "";
            if (closing) return "</" + tag + ">";
            if (VoidTags.Contains(tag)) return "<" + tag + " />";
            var classMatch = SafeClass.Match(match.Groups[3].Value);
            return classMatch.Success ? $"<{tag} class=\"{classMatch.Groups[1].Value}\">" : $"<{tag}>";
        });
        return result.Trim();
    }
}
