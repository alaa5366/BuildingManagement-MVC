using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// The integer fallback of the OCR amount parser must only accept a number that sits next to an
/// amount keyword or a currency, so dates and random numbers are not mistaken for the amount.
/// </summary>
public class TransactionParserFallbackTests
{
    private readonly TransactionParser _parser = new();

    [Theory]
    [InlineData("Transfer 250 EGP to account", 250)]
    [InlineData("المبلغ 3500 جنيه", 3500)]
    [InlineData("Amount: 1200", 1200)]
    public void Integer_amount_next_to_a_keyword_or_currency_is_extracted(string text, int expected)
    {
        var result = _parser.Parse(text);

        Assert.NotNull(result);
        Assert.Equal((decimal)expected, result!.Amount);
    }

    [Theory]
    [InlineData("Date 14 Nov 2026 Transaction Successful")]
    [InlineData("Title 1234 Reference")]
    [InlineData("Ref 123456789012")]
    [InlineData("1,/02 ?????\n?Transfer Amount")]
    public void Numbers_without_a_keyword_are_not_taken_as_the_amount(string text)
    {
        var result = _parser.Parse(text);

        Assert.NotNull(result);
        Assert.Equal(0m, result!.Amount);
    }

    [Theory]
    [InlineData("1,678 ?????\n?Transfer Amount\nReference 602478885511", 1678)]
    [InlineData("?1,678 ?????\n?Transfer Amount", 1678)]
    [InlineData("1 1678 EGP\n433821860115", 1678)]
    [InlineData("1,702 EcP", 1702)]
    [InlineData("EGP\u200F2,750", 2750)]
    [InlineData("30,000 5\nالمبلغ الإجماليالمدحن", 30000)]
    [InlineData("معع5,000", 5000)]
    [InlineData("مج20,000", 20000)]
    [InlineData("مجع500", 500)]
    public void Bilingual_receipt_amount_layouts_are_extracted(string text, int expected)
    {
        var result = _parser.Parse(text);

        Assert.NotNull(result);
        Assert.Equal((decimal)expected, result!.Amount);
    }

    [Theory]
    [InlineData("لم ينم تنفيذ طلبك, يرجى المحاولة مرةأخرى", "FAILED")]
    [InlineData("تمت العمليةalas", "SUCCESS")]
    [InlineData("المعاملة حالياً قيد التنفيذ", "PENDING")]
    [InlineData("التحويل قيدالإنتظار", "PENDING")]
    public void Arabic_wallet_status_phrases_are_recognized(string text, string expectedStatus)
    {
        var result = _parser.Parse(text);

        Assert.NotNull(result);
        Assert.Equal(expectedStatus, result!.Status);
    }

    [Fact]
    public void Rejected_transfer_with_an_amount_is_reported_as_failed()
    {
        var result = _parser.Parse("لم يتم تنفيذ طلبك, يرجى المحاولة مرةأخرى\n30,000 5");

        Assert.NotNull(result);
        Assert.Equal(30000m, result!.Amount);
        Assert.Equal("FAILED", result.Status);
        Assert.False(result.IsSuccessful);
    }
}
