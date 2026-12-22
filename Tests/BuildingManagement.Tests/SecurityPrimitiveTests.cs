using BuildingManagementMvc;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.Configuration;

namespace BuildingManagement.Tests;

public class SecurityPrimitiveTests
{
    // ---------------------------------------------------------------
    // ConfigSecrets
    // ---------------------------------------------------------------
    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(pair => pair.Key, pair => pair.Value))
            .Build();

    [Fact]
    public void ConfigSecrets_ReturnsTheConfiguredValue()
    {
        var configuration = Config(("Encryption:SecretKey", "real-secret"));

        Assert.Equal("real-secret", ConfigSecrets.Require(configuration, "Encryption:SecretKey"));
    }

    [Fact]
    public void ConfigSecrets_UsesTheFirstFallbackKey()
    {
        var configuration = Config(("Qr:SecretKey", "qr-secret"));

        Assert.Equal("qr-secret", ConfigSecrets.Require(configuration, "Qr:TokenSecretKey", "Qr:SecretKey"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("CHANGE_ME")]
    [InlineData("change_me-please")]
    public void ConfigSecrets_RejectsMissingOrPlaceholderValues(string? value)
    {
        var configuration = Config(("Encryption:SecretKey", value));

        Assert.Throws<InvalidOperationException>(() => ConfigSecrets.Require(configuration, "Encryption:SecretKey"));
    }

    // ---------------------------------------------------------------
    // JsString
    // ---------------------------------------------------------------
    [Theory]
    [InlineData("abc", "\"abc\"")]
    [InlineData("a\"b", "\"a\\u0022b\"")]
    [InlineData("a\\b", "\"a\\\\b\"")]
    [InlineData("line\nbreak", "\"line\\nbreak\"")]
    [InlineData("tab\there", "\"tab\\there\"")]
    public void JsString_LiteralEscapesJavaScriptStrings(string value, string expected)
    {
        Assert.Equal(expected, JsString.Literal(value));
    }

    [Fact]
    public void JsString_LiteralHandlesNullAndNonStrings()
    {
        Assert.Equal("\"\"", JsString.Literal(null));
        Assert.Equal("\"123\"", JsString.Literal(123));
    }

    [Fact]
    public void JsString_ArgsSerializesAJsonArray()
    {
        Assert.Equal("[\"b1\",3]", JsString.Args("b1", 3));
        Assert.Equal("[null]", JsString.Args(new object?[] { null }));
        Assert.Equal("[]", JsString.Args());
    }

    [Fact]
    public void JsString_ArgsEscapesQuotesInsideValues()
    {
        Assert.Equal("[\"a\\u0022b\"]", JsString.Args("a\"b"));
    }
}
