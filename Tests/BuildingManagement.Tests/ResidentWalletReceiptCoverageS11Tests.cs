using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="BuildingManagementMvc.Controllers.ResidentWalletController.ParseReceiptImage"/>
/// input guards and the receipt endpoint's authorization miss.
/// </summary>
public sealed class ResidentWalletReceiptCoverageS11Tests : WalletControllersCoverageS11
{
    private static OcrService CreateOcr() => new(
        new FakeWebHostEnvironment
        {
            ContentRootPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
        },
        NullLogger<OcrService>.Instance);

    [Fact]
    public async Task ParseReceiptImage_WithNoImage_ReturnsAnErrorJson()
    {
        var result = await CreateResidentController()
            .ParseReceiptImage(null!, CreateOcr(), new TransactionParser());

        Assert.False(ReadBool(result, "success"));
    }

    [Fact]
    public async Task ParseReceiptImage_WithAnEmptyImage_ReturnsAnErrorJson()
    {
        var result = await CreateResidentController()
            .ParseReceiptImage(new FakeFormFile([]), CreateOcr(), new TransactionParser());

        Assert.False(ReadBool(result, "success"));
    }

    [Fact]
    public async Task ParseReceiptImage_WithAnOversizedImage_ReturnsAnErrorJson()
    {
        var result = await CreateResidentController()
            .ParseReceiptImage(
                new FakeFormFile(new byte[4], length: 11L * 1024 * 1024), CreateOcr(), new TransactionParser());

        Assert.False(ReadBool(result, "success"));
    }

    [Fact]
    public async Task ParseReceiptImage_WithANonImageFile_ReturnsAnErrorJson()
    {
        var result = await CreateResidentController()
            .ParseReceiptImage(new FakeFormFile("plain text"u8.ToArray()), CreateOcr(), new TransactionParser());

        Assert.False(ReadBool(result, "success"));
    }

    [Fact]
    public async Task ParseReceiptImage_WhenOcrFindsNoText_ReturnsTheUnreadableJson()
    {
        var result = await CreateResidentController()
            .ParseReceiptImage(new FakeFormFile(ValidPng()), CreateOcr(), new TransactionParser());

        Assert.False(ReadBool(result, "success"));
        Assert.Equal("", ReadString(result, "rawText"));
    }

    [Fact]
    public async Task ParseReceiptImage_WhenTheStreamCannotBeOpened_ReturnsAnErrorJson()
    {
        var result = await CreateResidentController()
            .ParseReceiptImage(new FakeFormFile(ValidPng(), throwOnOpen: true), CreateOcr(), new TransactionParser());

        Assert.False(ReadBool(result, "success"));
    }

    [Fact]
    public async Task Receipt_WhenTheDepositHasNoStoredReceipt_ReturnsNotFound()
    {
        await SeedBuildingAsync();
        var periodId = await SeedPeriodAsync(CurrentMonth);
        var depositId = await SeedDepositAsync(periodId);
        var receiptAccess = new WalletReceiptAccessService(
            Factory, new CloudinaryService(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(),
                NullLogger<CloudinaryService>.Instance));

        var result = await CreateResidentController().Receipt(depositId, receiptAccess);

        Assert.IsType<NotFoundResult>(result);
    }

    private static object JsonValue(IActionResult result) =>
        Assert.IsType<JsonResult>(result).Value!;

    private static bool ReadBool(IActionResult result, string property) =>
        Assert.IsType<bool>(JsonValue(result).GetType().GetProperty(property)!.GetValue(JsonValue(result)));

    private static string? ReadString(IActionResult result, string property) =>
        Assert.IsType<string>(JsonValue(result).GetType().GetProperty(property)!.GetValue(JsonValue(result)));
}
