using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Normalizes, validates and stores the anonymous demonstration requests submitted
/// from the public form.
/// </summary>
public sealed class DemoRequestService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<DemoRequestService> _logger;

    /// <summary>Initializes a new instance of the <see cref="DemoRequestService"/> class.</summary>
    public DemoRequestService(IDbContextFactory<AppDbContext> dbFactory, ILogger<DemoRequestService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    /// <summary>
    /// Trims and normalizes the submitted values and folds campaign attribution into
    /// the message field when there is room. Returns the same model for chaining.
    /// </summary>
    public DemoRequestCreateVm Normalize(DemoRequestCreateVm model)
    {
        model.Name = (model.Name ?? "").Trim();
        model.Organization = string.IsNullOrWhiteSpace(model.Organization)
            ? (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar"
                ? "فرد / غير محدد"
                : "Individual / not specified")
            : model.Organization.Trim();
        model.Email = (model.Email ?? "").Trim().ToLowerInvariant();
        model.Phone = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim();
        model.BuildingCountRange = string.IsNullOrWhiteSpace(model.BuildingCountRange) ? null : model.BuildingCountRange.Trim();
        model.Message = string.IsNullOrWhiteSpace(model.Message) ? null : model.Message.Trim();
        model.UtmSource = NormalizeTrackingValue(model.UtmSource);
        model.UtmMedium = NormalizeTrackingValue(model.UtmMedium);
        model.UtmCampaign = NormalizeTrackingValue(model.UtmCampaign);

        // Campaign tags are captured in the existing request message field to avoid
        // a database migration or third-party tracking scripts. Only safe URL tokens
        // are accepted, and customer text is preserved when there is not enough room.
        var attributionNote = BuildCampaignAttributionNote(model);
        if (attributionNote is not null)
        {
            var separator = string.IsNullOrWhiteSpace(model.Message) ? "" : Environment.NewLine;
            var availableMessageLength = 1000 - separator.Length - attributionNote.Length;
            if (availableMessageLength >= 0 &&
                (model.Message?.Length ?? 0) <= availableMessageLength)
            {
                model.Message = (model.Message ?? "") + separator + attributionNote;
            }
        }

        return model;
    }

    /// <summary>Returns the field-level validation errors for a normalized model.</summary>
    public IReadOnlyList<(string Field, string Error)> Validate(DemoRequestCreateVm model)
    {
        var errors = new List<(string Field, string Error)>();
        if (!model.PrivacyConsent)
            errors.Add((nameof(model.PrivacyConsent), "Please confirm the privacy notice before submitting."));
        if (!string.IsNullOrEmpty(model.BuildingCountRange) &&
            model.BuildingCountRange is not ("1" or "2-5" or "6-20" or "21+"))
            errors.Add((nameof(model.BuildingCountRange), "Choose one of the listed building-count ranges."));
        return errors;
    }

    /// <summary>Stores the request. Returns false when the database write failed.</summary>
    public async Task<bool> SaveAsync(DemoRequestCreateVm model, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var request = new DemoRequestEntity
        {
            DemoRequestId = Guid.NewGuid(),
            Name = model.Name,
            Organization = model.Organization,
            Email = model.Email,
            Phone = model.Phone,
            BuildingCountRange = model.BuildingCountRange,
            Message = model.Message,
            Status = DemoRequestStatus.New,
            SubmittedAtUtc = now,
            PrivacyConsentAtUtc = now
        };

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            db.DemoRequests.Add(request);
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception)
        {
            _logger.LogError(exception, "Could not save a public demo request.");
            return false;
        }
    }

    /// <summary>Normalizes a campaign tracking value, or returns null when it is not a safe token.</summary>
    public static string? NormalizeTrackingValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        value = value.Trim().ToLowerInvariant();
        if (value.Length is < 1 or > 48 ||
            value.Any(character =>
                !((character >= 'a' && character <= 'z') ||
                  (character >= '0' && character <= '9') ||
                  character is '-' or '_')))
            return null;

        return value;
    }

    private static string? BuildCampaignAttributionNote(DemoRequestCreateVm model)
    {
        var values = new List<string>();
        if (model.UtmSource is not null)
            values.Add($"source={model.UtmSource}");
        if (model.UtmMedium is not null)
            values.Add($"medium={model.UtmMedium}");
        if (model.UtmCampaign is not null)
            values.Add($"campaign={model.UtmCampaign}");

        return values.Count == 0
            ? null
            : $"Campaign attribution: {string.Join(" | ", values)}";
    }
}
