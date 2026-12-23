using System.Text.Json;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Authorizes wallet receipt access against persisted deposit ownership before retrieving the asset.</summary>
public sealed class WalletReceiptAccessService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly CloudinaryService _cloudinary;

    public WalletReceiptAccessService(
        IDbContextFactory<AppDbContext> dbFactory,
        CloudinaryService cloudinary)
    {
        _dbFactory = dbFactory;
        _cloudinary = cloudinary;
    }

    /// <summary>Retrieves a deposit receipt for an administrator scoped to its owning building.</summary>
    public async Task<CloudinaryReceiptContent?> GetForAdminAsync(
        string buildingId, Guid depositId, CancellationToken cancellationToken = default)
    {
        var metadata = await GetReceiptMetadataForAdminAsync(buildingId, depositId, cancellationToken);
        return metadata is null ? null : await _cloudinary.DownloadReceiptAsync(metadata, cancellationToken);
    }

    /// <summary>Retrieves a deposit receipt for the resident who owns the deposit apartment.</summary>
    public async Task<CloudinaryReceiptContent?> GetForResidentAsync(
        string buildingId, string apartmentId, Guid depositId,
        CancellationToken cancellationToken = default)
    {
        var metadata = await GetReceiptMetadataForResidentAsync(
            buildingId, apartmentId, depositId, cancellationToken);
        return metadata is null ? null : await _cloudinary.DownloadReceiptAsync(metadata, cancellationToken);
    }

    /// <summary>Loads receipt metadata only when the deposit belongs to the administrator building.</summary>
    public Task<ReceiptData?> GetReceiptMetadataForAdminAsync(
        string buildingId, Guid depositId, CancellationToken cancellationToken = default) =>
        GetAuthorizedMetadataAsync(buildingId, apartmentId: null, depositId, cancellationToken);

    /// <summary>Loads receipt metadata only when the deposit belongs to the resident apartment.</summary>
    public Task<ReceiptData?> GetReceiptMetadataForResidentAsync(
        string buildingId, string apartmentId, Guid depositId,
        CancellationToken cancellationToken = default) =>
        GetAuthorizedMetadataAsync(buildingId, apartmentId, depositId, cancellationToken);

    private async Task<ReceiptData?> GetAuthorizedMetadataAsync(
        string buildingId, string? apartmentId, Guid depositId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || depositId == Guid.Empty ||
            apartmentId is not null && string.IsNullOrWhiteSpace(apartmentId))
            return null;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var receiptJson = await db.PaymentDeposits.AsNoTracking()
            .Where(deposit => deposit.PaymentDepositId == depositId &&
                deposit.BuildingId == buildingId &&
                (apartmentId == null || deposit.ApartmentId == apartmentId))
            .Select(deposit => deposit.ReceiptMetadataJson)
            .SingleOrDefaultAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(receiptJson))
            return null;

        ReceiptData? receipt;
        try
        {
            receipt = JsonSerializer.Deserialize<ReceiptData>(receiptJson);
        }
        catch (JsonException)
        {
            return null;
        }

        // The asset must belong to this building's receipt folder. No browser-supplied
        // URL or public ID is ever accepted by this service.
        var expectedPrefix = $"buildings/{buildingId}/receipts/";
        if (receipt is null || !receipt.Success ||
            string.IsNullOrWhiteSpace(receipt.Path) ||
            !receipt.Path.StartsWith(expectedPrefix, StringComparison.Ordinal) ||
            receipt.Path.Contains("..", StringComparison.Ordinal))
            return null;

        return receipt;
    }
}
