using BuildingManagementMvc.Services;
using ClosedXML.Excel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class ExcelImportServiceTests
{
    [Fact]
    public async Task ValidateFile_PreservesSixDigitPinsAndLeadingZeroPhonesForSixFloorImport()
    {
        await using var context = new ResidentsServiceTestContext();
        var templateService = CreateTemplateService();
        var bytes = CreateSixFloorWorkbook(templateService, new string('1', 6));
        var service = new ExcelImportService(
            templateService,
            context.Factory,
            NullLogger<ExcelImportService>.Instance);

        using var stream = new MemoryStream(bytes);
        var result = service.ValidateFile(stream);

        Assert.True(result.IsSuccess, result.Error);
        Assert.NotNull(result.Data);
        Assert.Equal(24, result.Data!.Apartments.Count);
        Assert.Equal("01119221000", result.Data.AdminWhatsapp);
        Assert.Equal(new string('1', 6), result.Data.AdminPin);
        Assert.Equal(6, result.Data.Apartments.Select(item => item.Pin).Distinct().Count());
        Assert.All(result.Data.Apartments, item => Assert.Equal("01119221000", item.WhatsApp));
        Assert.Equal(new string('6', 6), result.Data.Apartments[^1].Pin);
    }

    [Fact]
    public async Task ValidateFile_RejectsPinsLongerThanTwelveDigitsWithoutTruncatingThem()
    {
        await using var context = new ResidentsServiceTestContext();
        var templateService = CreateTemplateService();
        var bytes = CreateSixFloorWorkbook(templateService, new string('1', 6), new string('9', 13));
        var service = new ExcelImportService(
            templateService,
            context.Factory,
            NullLogger<ExcelImportService>.Instance);

        using var stream = new MemoryStream(bytes);
        var result = service.ValidateFile(stream);

        Assert.False(result.IsSuccess);
        Assert.Contains("PIN", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    private static ExcelTemplateService CreateTemplateService()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Excel:SecretKey"] = "unit-test-excel-template-signing-key"
            })
            .Build();

        return new ExcelTemplateService(configuration, NullLogger<ExcelTemplateService>.Instance);
    }

    private static byte[] CreateSixFloorWorkbook(
        ExcelTemplateService templateService,
        string adminPin,
        string? firstFloorPin = null)
    {
        using var templateStream = new MemoryStream(templateService.GenerateTemplate());
        using var workbook = new XLWorkbook(templateStream);

        var info = workbook.Worksheet("Building Info");
        info.Cell(2, 2).Value = "Six Floor Import Test";
        info.Cell(4, 2).Value = adminPin;
        info.Cell(5, 2).Value = "01119221000";

        var floorsSheet = workbook.Worksheet("Floors & Apartments");
        var floorLabels = new[]
        {
            "الدور الأول", "الدور الثاني", "الدور الثالث",
            "الدور الرابع", "الدور الخامس", "الدور السادس"
        };

        var row = 6;
        for (var floor = 0; floor < floorLabels.Length; floor++)
        {
            var pin = floor == 0 ? (firstFloorPin ?? adminPin) : new string((char)('1' + floor), 6);
            for (var apartment = 1; apartment <= 4; apartment++)
            {
                floorsSheet.Cell(row, 1).Value = floorLabels[floor];
                floorsSheet.Cell(row, 4).Value = $"Floor {floor + 1} resident";
                floorsSheet.Cell(row, 5).Value = "01119221000";
                floorsSheet.Cell(row, 6).Value = pin;
                floorsSheet.Cell(row, 7).Value = 0;
                floorsSheet.Cell(row, 8).Value = $"Apartment {apartment}";
                floorsSheet.Cell(row, 9).Value = "open";
                floorsSheet.Cell(row, 10).Value = "لا";
                row++;
            }
        }

        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }
}
