using BuildingManagementMvc.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace BuildingManagement.Tests;

public class StyleNonceTagHelperTests
{
    private static (StyleNonceTagHelper Helper, TagHelperOutput Output) Create(
        string? nonce, TagHelperAttributeList? attributes = null)
    {
        var httpContext = new DefaultHttpContext();
        if (nonce != null)
            httpContext.Items[ScriptNonceTagHelper.NonceItemKey] = nonce;

        var helper = new StyleNonceTagHelper
        {
            ViewContext = new ViewContext { HttpContext = httpContext }
        };

        var output = new TagHelperOutput(
            "style",
            attributes ?? new TagHelperAttributeList(),
            (useCachedResult, encoder) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        return (helper, output);
    }

    private static void Process(StyleNonceTagHelper helper, TagHelperOutput output)
    {
        helper.Process(
            new TagHelperContext(new TagHelperAttributeList(), new Dictionary<object, object>(), "test-unique-id"),
            output);
    }

    [Fact]
    public void Process_AddsNonce_ToStyleElement()
    {
        var (helper, output) = Create("nonce-value");

        Process(helper, output);

        Assert.Equal("nonce-value", output.Attributes["nonce"].Value);
    }

    [Fact]
    public void Process_KeepsExistingNonce()
    {
        var attributes = new TagHelperAttributeList { { "nonce", "already-set" } };
        var (helper, output) = Create("nonce-value", attributes);

        Process(helper, output);

        Assert.Equal("already-set", output.Attributes["nonce"].Value);
    }

    [Fact]
    public void Process_AddsNothing_WhenRequestHasNoNonce()
    {
        var (helper, output) = Create(null);

        Process(helper, output);

        Assert.False(output.Attributes.ContainsName("nonce"));
    }
}
