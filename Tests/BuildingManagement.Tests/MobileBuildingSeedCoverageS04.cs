using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>Builds in-memory building aggregates for the S04 mobile building-management tests.</summary>
internal static class MobileBuildingSeedCoverageS04
{
    internal static Building CreateDefault() => new()
    {
        Id = MobileBuildingManagementHarnessCoverageS04.BuildingId,
        Name = "S04 Building",
        BuildingNumber = "S04-1",
        Floors =
        [
            new Floor { Id = MobileBuildingManagementHarnessCoverageS04.FloorId, Label = "Ground", Order = 0 }
        ],
        Apartments =
        [
            new Apartment
            {
                Id = MobileBuildingManagementHarnessCoverageS04.ApartmentId,
                FloorId = MobileBuildingManagementHarnessCoverageS04.FloorId,
                Number = 1,
                Owner = "Owner",
                Phone = "01000000001",
                MonthlyFee = 500m,
                OpenDate = DateTime.UtcNow.ToString("o")
            },
            new Apartment
            {
                Id = MobileBuildingManagementHarnessCoverageS04.TargetApartmentId,
                FloorId = MobileBuildingManagementHarnessCoverageS04.FloorId,
                Number = 2,
                Owner = "Owner 2",
                Phone = "01000000002",
                MonthlyFee = 700m,
                OpenDate = DateTime.UtcNow.ToString("o")
            }
        ]
    };
}
