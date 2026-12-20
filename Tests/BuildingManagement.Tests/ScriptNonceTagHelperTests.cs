using BuildingManagementMvc.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace BuildingManagement.Tests;

public class ScriptNonceTagHelperTests
{
    private static (ScriptNonceTagHelper Helper, TagHelperOutput Output) Create(string nonce, TagHelperAttributeList? attributes = null)
    {
        var httpContext = new DefaultHttpContext();
        if (nonce != null)
            httpContext.Items[ScriptNonceTagHelper.NonceItemKey] = nonce;

        var helper = new ScriptNonceTagHelper
        {
            ViewContext = new ViewContext { HttpContext = httpContext }
        };

        var output = new TagHelperOutput(
            "script",
            attributes ?? new TagHelperAttributeList(),
            (useCachedResult, encoder) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));

        return (helper, output);
    }

    private static void Process(ScriptNonceTagHelper helper, TagHelperOutput output)
    {
        var context = new TagHelperContext(
            new TagHelperAttributeList(),
            new Dictionary<object, object>(),
            "test-unique-id");
        helper.Process(context, output);
    }

    [Fact]
    public void Process_AddsNonce_ToInlineScript()
    {
        var (helper, output) = Create("nonce-value");

        Process(helper, output);

        Assert.Equal("nonce-value", output.Attributes["nonce"].Value);
    }

    [Fact]
    public void Process_LeavesExternalScript_WithoutNonce()
    {
        var attributes = new TagHelperAttributeList { { "src", "/js/site.js" } };
        var (helper, output) = Create("nonce-value", attributes);

        Process(helper, output);

        Assert.False(output.Attributes.ContainsName("nonce"));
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
        var (helper, output) = Create(null!);

        Process(helper, output);

        Assert.False(output.Attributes.ContainsName("nonce"));
    }
}
