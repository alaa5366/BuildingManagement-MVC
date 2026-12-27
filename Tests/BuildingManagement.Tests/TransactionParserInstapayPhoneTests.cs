using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

public class TransactionParserInstapayPhoneTests
{
    [Fact]
    public void Parse_InstapayToMobile_ReadsAmountAndSkipsPhoneNumber()
    {
        var data = new TransactionParser().Parse(
            "Transaction Details\n200 Ecp\nInstapay\n01143467905\n497199410017\n24 Dec 2026 04:58 PM");

        Assert.NotNull(data);
        Assert.Equal(200m, data!.Amount);
        Assert.Equal("497199410017", data.Reference);
    }
}