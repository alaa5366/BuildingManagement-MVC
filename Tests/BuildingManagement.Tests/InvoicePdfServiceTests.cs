using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;

namespace BuildingManagement.Tests;

public class InvoicePdfServiceTests
{
    private static readonly Lazy<bool> FontsRegistered = new(() =>
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var root = FindRepositoryRoot();
        var fonts = Path.Combine(root!, "src", "BuildingManagement.Web", "wwwroot", "fonts");
        foreach (var file in Directory.GetFiles(fonts, "*.ttf"))
        {
            using var stream = File.OpenRead(file);
            FontManager.RegisterFont(stream);
        }
        return true;
    });

    [Fact]
    public void Generate_ProducesAPdf()
    {
        _ = FontsRegistered.Value;

        var data = new InvoiceData
        {
            InvoiceNo = "INV-2026-0001",
            IssueDate = "2026-12-01",
            Building = new Building { Id = "B1", Name = "Tower", BuildingNumber = "BLD-001" },
            Apt = new Apartment { Id = "A1", Number = 3, Owner = "Resident", Phone = "+201000000001" },
            Floor = new Floor { Id = "F1", Label = "Ground" },
            CurrencyCode = "EGP",
            Balance = 120.5m,
            PreviousBalance = 80m,
            MonthDeposits = 100m,
            MonthExpensesShare = 40m,
            MonthRevenuesShare = 10m,
            MonthFee = 30m,
            CategoryShares =
            {
                new CategoryShare
                {
                    Name = "Water", ColorHex = "#336699", Total = 100m, AptCount = 2, Share = 50m
                }
            },
            Payment = new PaymentInfo
            {
                Label = "Bank transfer", AccountNumber = "123", Phone = "+201000000002", Notes = "Pay monthly"
            },
            MonthKey = "2026-12",
            MonthLabelText = "December",
            QrPayload = "https://example.invalid/Invoice/Verify?token=abc"
        };

        var bytes = new InvoicePdfService().Generate(data);

        Assert.True(bytes.Length > 1000, "PDF is suspiciously small.");
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }

    private static string? FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "BuildingManagementMvc.slnx")))
            directory = directory.Parent;
        return directory?.FullName;
    }
}
