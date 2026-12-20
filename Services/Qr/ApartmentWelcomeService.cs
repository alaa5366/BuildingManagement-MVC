using BuildingManagementMvc.Models;

namespace BuildingManagementMvc.Services;

/// <summary>Outcome of a welcome-message generation.</summary>
public enum ApartmentWelcomeOutcome
{
    /// <summary>The apartment was not found.</summary>
    NotFound,
    /// <summary>The requested validity exceeds the maximum.</summary>
    ValidityTooLong,
    /// <summary>The WhatsApp draft could not be generated.</summary>
    GenerationFailed,
    /// <summary>The welcome draft was generated.</summary>
    Generated
}

/// <summary>Data required to render the welcome-message page.</summary>
/// <param name="BuildingName">Building name.</param>
/// <param name="BuildingNumber">Building number.</param>
/// <param name="ApartmentNumber">Apartment number.</param>
/// <param name="ApartmentPhone">Apartment phone.</param>
/// <param name="FloorLabel">Floor label.</param>
/// <param name="QuickUrl">Sign-in URL.</param>
/// <param name="MessageText">Rendered WhatsApp message.</param>
/// <param name="WhatsAppLink">WhatsApp share link.</param>
/// <param name="QrBase64">Base64 PNG of the sign-in QR.</param>
/// <param name="ValidityHours">Requested validity in hours.</param>
public sealed record ApartmentWelcomeViewData(
    string BuildingName,
    string BuildingNumber,
    int ApartmentNumber,
    string ApartmentPhone,
    string FloorLabel,
    string QuickUrl,
    string MessageText,
    string WhatsAppLink,
    string QrBase64,
    int ValidityHours);

/// <summary>Result of a welcome-message generation.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="ErrorMessage">A user-facing message when generation was rejected.</param>
/// <param name="View">The data to render when a draft was generated.</param>
public sealed record ApartmentWelcomeResult(
    ApartmentWelcomeOutcome Outcome,
    string? ErrorMessage = null,
    ApartmentWelcomeViewData? View = null);

/// <summary>
/// Builds the welcome-message draft for an apartment: a multi-use sign-in link,
/// a one-time set-PIN link, the WhatsApp message and the QR image.
/// </summary>
public sealed class ApartmentWelcomeService
{
    private const int DefaultValidityHours = 24;
    private const int MaxValidityHours = 72;

    private readonly TargetQrService _targetQr;
    private readonly QrSecurityService _qrSecurity;
    private readonly QrGeneratorService _qrGen;
    private readonly TargetWhatsAppService _targetWhatsApp;

    /// <summary>Initializes a new instance of the <see cref="ApartmentWelcomeService"/> class.</summary>
    public ApartmentWelcomeService(
        TargetQrService targetQr,
        QrSecurityService qrSecurity,
        QrGeneratorService qrGen,
        TargetWhatsAppService targetWhatsApp)
    {
        _targetQr = targetQr;
        _qrSecurity = qrSecurity;
        _qrGen = qrGen;
        _targetWhatsApp = targetWhatsApp;
    }

    /// <summary>
    /// Generates the welcome draft for an active apartment.
    /// </summary>
    public async Task<ApartmentWelcomeResult> GenerateAsync(
        string buildingId, string apartmentId, int validityHours, string baseUrl,
        CancellationToken cancellationToken = default)
    {
        var apt = await _targetQr.GetApartmentAsync(
            buildingId, apartmentId, requireActive: true, cancellationToken);
        if (apt is null) return new(ApartmentWelcomeOutcome.NotFound);

        var hours = validityHours <= 0 ? DefaultValidityHours : validityHours;
        if (hours > MaxValidityHours)
            return new(ApartmentWelcomeOutcome.ValidityTooLong,
                "مدة رابط الترحيب يجب ألا تتجاوز 72 ساعة.");

        var options = new QuickQrOptions
        {
            BuildingId = apt.BuildingId,
            AptId = apt.ApartmentId,
            AptNumber = apt.ApartmentNumber,
            FloorOrder = apt.FloorOrder,
            Validity = TimeSpan.FromHours(hours),
            OneTime = false,
            MaxUses = 5
        };

        var token = _qrSecurity.GenerateQuickToken(options);
        var quickUrl = $"{baseUrl}/Account/QuickLogin?token={token}";

        // One-time set-PIN link instead of sending the PIN itself.
        var setPinToken = _qrSecurity.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = apt.BuildingId,
            AptId = apt.ApartmentId,
            AptNumber = apt.ApartmentNumber,
            FloorOrder = apt.FloorOrder,
            Validity = TimeSpan.FromHours(hours),
            OneTime = true,
            MaxUses = 1,
            Purpose = "setpin"
        });
        var setPinUrl = $"{baseUrl}/Account/SetPin?token={setPinToken}";

        var extra = new Dictionary<string, string>
        {
            ["setpin_link"] = setPinUrl,
            ["quick_link"] = quickUrl,
            ["login_url"] = WhatsAppTemplateService.BuildLoginUrl(baseUrl)
        };

        WhatsAppResultViewModel welcomeDraft;
        try
        {
            welcomeDraft = await _targetWhatsApp.GenerateAsync(
                buildingId, apt.ApartmentId, "welcome", extra, baseUrl, cancellationToken)
                ?? throw new InvalidOperationException("تعذر العثور على بيانات الشقة في النظام المستهدف.");
        }
        catch (InvalidOperationException ex)
        {
            return new(ApartmentWelcomeOutcome.GenerationFailed, ex.Message);
        }

        var qrBase64 = Convert.ToBase64String(_qrGen.GeneratePng(quickUrl, 10));

        return new(ApartmentWelcomeOutcome.Generated, View: new ApartmentWelcomeViewData(
            apt.BuildingName, apt.BuildingNumber, apt.ApartmentNumber, apt.Phone, apt.FloorLabel,
            quickUrl, welcomeDraft.Message, welcomeDraft.Link, qrBase64, hours));
    }
}
