using BuildingManagementMvc.Controllers;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class LanguageManagementCsvImportTests
{
    [Fact]
    public void ParseCsv_PreservesQuotedCommasQuotesAndEmbeddedNewlines()
    {
        const string csv = "Key,Category,SourceGroup,Description,Culture,Value\r\n"
            + "\"Welcome_Key\",\"Views\",\"Home/Index.cshtml\",\"First line\r\nSecond line\",\"fr\",\"Bonjour, \"\"monde\"\"\"\r\n";

        var rows = LanguageManagementController.ParseCsv(csv);

        Assert.Equal(2, rows.Count);
        Assert.Equal("Welcome_Key", rows[1][0]);
        Assert.Equal("First line\r\nSecond line", rows[1][3]);
        Assert.Equal("Bonjour, \"monde\"", rows[1][5]);
    }

    [Theory]
    [InlineData("'=1+1", "=1+1")]
    [InlineData("'  @SUM(A1:A2)", "  @SUM(A1:A2)")]
    [InlineData("ordinary text", "ordinary text")]
    public void RestoreCsvCell_ReversesOnlyTheFormulaSafetyPrefix(string exported, string expected)
    {
        Assert.Equal(expected, LanguageManagementController.RestoreCsvCell(exported));
    }
}
