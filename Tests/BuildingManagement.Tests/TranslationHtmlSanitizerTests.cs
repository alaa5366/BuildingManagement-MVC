using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TranslationHtmlSanitizerTests
{
    [Theory]
    [InlineData("<script>alert(1)</script>", "")]
    [InlineData("<SCRIPT type=\"text/javascript\">x()</SCRIPT>", "")]
    [InlineData("<iframe src=\"https://evil.test\"></iframe>", "")]
    [InlineData("<img src=x onerror=alert(1)>", "")]
    [InlineData("<b onclick=\"alert(1)\">x</b>", "<b>x</b>")]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>", "x")]
    [InlineData("<span style=\"color:red\">x</span>", "<span>x</span>")]
    public void Dangerous_markup_is_removed(string input, string expected) =>
        Assert.Equal(expected, TranslationHtmlSanitizer.Sanitize(input));

    [Theory]
    [InlineData("<b>bold</b><br>", "<b>bold</b><br />")]
    [InlineData("<span class=\"badge-step\">2</span>", "<span class=\"badge-step\">2</span>")]
    [InlineData("<strong>ok</strong> <small>note</small>", "<strong>ok</strong> <small>note</small>")]
    [InlineData("مرحباً بكم", "مرحباً بكم")]
    [InlineData("", "")]
    public void Safe_markup_and_plain_text_are_kept(string input, string expected) =>
        Assert.Equal(expected, TranslationHtmlSanitizer.Sanitize(input));

    [Fact]
    public void Nested_script_content_is_removed_but_surrounding_text_stays() =>
        Assert.Equal("قبل  بعد", TranslationHtmlSanitizer.Sanitize("قبل <script>evil()</script> بعد"));
}
