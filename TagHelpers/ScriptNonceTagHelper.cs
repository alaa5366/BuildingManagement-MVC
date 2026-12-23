using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace BuildingManagementMvc.TagHelpers;

/// <summary>
/// Adds the per-request Content-Security-Policy nonce to inline script elements
/// authored in Razor views. External scripts (<c>src</c>) and scripts that already
/// declare a nonce are left untouched. Because the helper runs while Razor renders
/// trusted markup, HTML injected into a response at runtime never receives the nonce.
/// </summary>
[HtmlTargetElement("script")]
public sealed class ScriptNonceTagHelper : TagHelper
{
    /// <summary>Key used in <c>HttpContext.Items</c> to carry the request nonce.</summary>
    public const string NonceItemKey = "CspNonce";

    /// <summary>Razor view context, used to reach the current HTTP request.</summary>
    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    /// <inheritdoc />
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (output.Attributes.ContainsName("src") || output.Attributes.ContainsName("nonce"))
            return;

        if (ViewContext?.HttpContext?.Items[NonceItemKey] is string nonce && nonce.Length > 0)
            output.Attributes.SetAttribute("nonce", nonce);
    }
}
