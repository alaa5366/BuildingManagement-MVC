using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="QrCodePdfService"/>: renders QR sheets for an empty building and for a
/// building whose floors are unordered, include an empty floor, and hold more than three apartments
/// so the three-per-row batching, padding, owner label and closed label are all exercised.
/// </summary>
public class QrCodePdfCoverageS15Tests
{
    private static readonly Lazy<bool> FontsRegistered = new(() =>
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var root = FindRepositoryRoot();
        var fonts = Path.Combine(root!, "wwwroot", "fonts");
        foreach (var file in Directory.GetFiles(fonts, "*.ttf"))
        {
            using var stream = File.OpenRead(file);
            FontManager.RegisterFont(stream);
        }
        return true;
    });

    [Fact]
    public void GenerateQrCodesPdf_ForEmptyBuilding_ProducesPdf()
    {
        _ = FontsRegistered.Value;
        var building = new Building { Id = "b-empty", Name = "Empty Tower", BuildingNumber = "BLD-0" };

        var bytes = new QrCodePdfService().GenerateQrCodesPdf(building, "https://example.test");

        AssertPdf(bytes);
    }

    [Fact]
    public void GenerateQrCodesPdf_ForFloorsAndApartments_ProducesPdf()
    {
        _ = FontsRegistered.Value;
        var building = new Building
        {
            Id = "b-full",
            Name = "Mixed Tower",
            BuildingNumber = "BLD-9",
            Floors =
            {
                // Deliberately out of order: the service must sort by Floor.Order.
                new Floor { Id = "f-first", Label = "First", Order = 1 },
                new Floor { Id = "f-empty", Label = "Empty floor", Order = 2 },
                new Floor { Id = "f-ground", Label = "Ground", Order = 0 }
            },
            Apartments =
            {
                // Four apartments on the ground floor -> one full row and one padded row.
                new Apartment { Id = "a-4", FloorId = "f-ground", Number = 4, Owner = "Owner Four", Closed = true },
                new Apartment { Id = "a-1", FloorId = "f-ground", Number = 1, Owner = "Owner One" },
                new Apartment { Id = "a-3", FloorId = "f-ground", Number = 3, Owner = "" },
                new Apartment { Id = "a-2", FloorId = "f-ground", Number = 2, Owner = "Owner Two" },
                // One apartment on the first floor -> exactly one row with two padding cells.
                new Apartment { Id = "a-9", FloorId = "f-first", Number = 9, Owner = "Owner Nine", Closed = true }
            }
        };

        var bytes = new QrCodePdfService().GenerateQrCodesPdf(building, "https://example.test");

        AssertPdf(bytes);
    }

    private static void AssertPdf(byte[] bytes)
    {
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
