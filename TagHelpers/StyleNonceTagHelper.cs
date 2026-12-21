using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace BuildingManagementMvc.TagHelpers;

/// <summary>
/// Adds the per-request Content-Security-Policy nonce to style elements authored in
/// Razor views, so <c>style-src-elem</c> can stay strict. Inline style attributes are
/// allowed separately by <c>style-src-attr</c>.
/// </summary>
[HtmlTargetElement("style")]
public sealed class StyleNonceTagHelper : TagHelper
{
    /// <summary>Razor view context, used to reach the current HTTP request.</summary>
    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    /// <inheritdoc />
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (output.Attributes.ContainsName("nonce"))
            return;

        if (ViewContext?.HttpContext?.Items[ScriptNonceTagHelper.NonceItemKey] is string nonce && nonce.Length > 0)
            output.Attributes.SetAttribute("nonce", nonce);
    }
}
