namespace BuildingManagementMvc.Services;

/// <summary>Outcome of a resident recovery-QR operation.</summary>
public enum ApartmentRecoveryOutcome
{
    /// <summary>The apartment was not found.</summary>
    NotFound,
    /// <summary>The apartment has no registered phone number.</summary>
    MissingPhone,
    /// <summary>The phone number is shared with another apartment.</summary>
    DuplicatePhone,
    /// <summary>The apartment phone does not match the primary resident account.</summary>
    PhoneMismatch,
    /// <summary>A recovery QR was issued.</summary>
    Issued,
    /// <summary>The active recovery token was revoked.</summary>
    Revoked,
    /// <summary>There was no active recovery token.</summary>
    NoActiveToken
}

/// <summary>Data required to render the recovery QR page.</summary>
/// <param name="BuildingName">Building name.</param>
/// <param name="ApartmentId">Apartment identifier.</param>
/// <param name="ApartmentNumber">Apartment number.</param>
/// <param name="ApartmentPhone">Registered apartment phone.</param>
/// <param name="QuickUrl">The one-time sign-in URL.</param>
/// <param name="WhatsAppLink">WhatsApp share link with the prepared message.</param>
/// <param name="QrBase64">Base64 PNG of the sign-in QR.</param>
/// <param name="ExpiresInMinutes">Token lifetime in minutes.</param>
public sealed record ApartmentRecoveryViewData(
    string BuildingName,
    string ApartmentId,
    int ApartmentNumber,
    string ApartmentPhone,
    string QuickUrl,
    string WhatsAppLink,
    string QrBase64,
    int ExpiresInMinutes);

/// <summary>Result of a resident recovery-QR operation.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="ErrorMessage">A user-facing message when the operation was rejected.</param>
/// <param name="View">The data to render when a QR was issued.</param>
public sealed record ApartmentRecoveryResult(
    ApartmentRecoveryOutcome Outcome,
    string? ErrorMessage = null,
    ApartmentRecoveryViewData? View = null);

/// <summary>
/// Issues and revokes the short-lived resident recovery QR that lets a resident
/// sign in again after a forgotten PIN. Phone data is validated against the
/// building page and the canonical identity account before a token is issued.
/// </summary>
public sealed class ApartmentRecoveryService
{
    private readonly TargetQrService _targetQr;
    private readonly IdentityAccountAuthenticationService _identityAuth;
    private readonly QrSecurityService _qrSecurity;
    private readonly QrGeneratorService _qrGen;
    private readonly IAuditLogger _audit;

    /// <summary>Initializes a new instance of the <see cref="ApartmentRecoveryService"/> class.</summary>
    public ApartmentRecoveryService(
        TargetQrService targetQr,
        IdentityAccountAuthenticationService identityAuth,
        QrSecurityService qrSecurity,
        QrGeneratorService qrGen,
        IAuditLogger audit)
    {
        _targetQr = targetQr;
        _identityAuth = identityAuth;
        _qrSecurity = qrSecurity;
        _qrGen = qrGen;
        _audit = audit;
    }

    /// <summary>
    /// Issues a five-minute, single-use recovery QR after validating the apartment phone.
    /// </summary>
    public async Task<ApartmentRecoveryResult> IssueAsync(
        string buildingId, string apartmentId, string baseUrl, string actorUserId,
        CancellationToken cancellationToken = default)
    {
        var apt = await _targetQr.GetApartmentAsync(
            buildingId, apartmentId, requireActive: true, cancellationToken);
        if (apt is null) return new(ApartmentRecoveryOutcome.NotFound);

        var phone = AuthHelpers.NormalizePhone(apt.Phone);
        if (string.IsNullOrWhiteSpace(phone))
            return new(ApartmentRecoveryOutcome.MissingPhone, "لا يوجد رقم هاتف مسجل للشقة.");

        // Never send a recovery credential to a phone shared by another active apartment.
        var buildingPage = await _targetQr.GetBuildingPageAsync(buildingId, cancellationToken);
        var duplicatePhone = buildingPage?.Apartments.Any(x =>
            x.ApartmentId != apt.ApartmentId &&
            string.Equals(AuthHelpers.NormalizePhone(x.Phone), phone, StringComparison.Ordinal)) == true;
        if (duplicatePhone)
            return new(ApartmentRecoveryOutcome.DuplicatePhone,
                "رقم الهاتف مكرر في شقة أخرى؛ راجع بيانات الهاتف قبل إصدار رمز الدخول.");

        if (!await _identityAuth.IsPrimaryResidentPhoneMatchAsync(
            apt.BuildingId, apt.ApartmentId, phone, cancellationToken))
            return new(ApartmentRecoveryOutcome.PhoneMismatch,
                "رقم هاتف الشقة لا يطابق الهاتف الأساسي لحساب الساكن الرئيسي في قاعدة الهوية؛ راجع البيانات قبل إصدار QR.");

        var token = _qrSecurity.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = apt.BuildingId,
            AptId = apt.ApartmentId,
            AptNumber = apt.ApartmentNumber,
            FloorOrder = apt.FloorOrder,
            Validity = TimeSpan.FromMinutes(5),
            OneTime = true,
            MaxUses = 1,
            Purpose = "recovery"
        });

        var quickUrl = $"{baseUrl}/Account/QuickLogin?token={Uri.EscapeDataString(token)}";
        var message =
            $"مرحباً، هذا رابط دخول مؤقت لحساب شقتك رقم {apt.ApartmentNumber} في {apt.BuildingName}.\n" +
            "صالح لمدة 5 دقائق ويُستخدم مرة واحدة فقط. افتح الرابط ثم أكد الدخول.\n" +
            "إذا لم تطلب هذا الرابط، تجاهل الرسالة ولا تشاركها مع أي شخص.\n" +
            quickUrl;
        var waLink = WhatsAppTemplateService.BuildWaLink(phone, message);
        var qrBase64 = Convert.ToBase64String(_qrGen.GeneratePng(quickUrl, 12));
        await _qrSecurity.RegisterRecoveryTokenAsync(token, apt.BuildingId, apt.ApartmentId, cancellationToken);

        await _audit.LogAsync(
            action: "resident.recovery_qr_issued",
            buildingId: apt.BuildingId,
            apartmentId: apt.ApartmentId,
            userId: actorUserId,
            userRole: "admin",
            metadata: new { aptNumber = apt.ApartmentNumber, phoneSuffix = phone.Length > 4 ? phone[^4..] : phone, expiresInMinutes = 5, oneTime = true },
            severity: "warning");

        return new(ApartmentRecoveryOutcome.Issued, View: new ApartmentRecoveryViewData(
            apt.BuildingName, apt.ApartmentId, apt.ApartmentNumber, apt.Phone,
            quickUrl, waLink, qrBase64, 5));
    }

    /// <summary>Revokes the active recovery token of an apartment.</summary>
    public async Task<ApartmentRecoveryResult> CancelAsync(
        string buildingId, string apartmentId, string actorUserId,
        CancellationToken cancellationToken = default)
    {
        var apt = await _targetQr.GetApartmentAsync(
            buildingId, apartmentId, requireActive: true, cancellationToken);
        if (apt is null) return new(ApartmentRecoveryOutcome.NotFound);

        var revoked = await _qrSecurity.RevokeRecoveryTokenAsync(
            apt.BuildingId, apt.ApartmentId, cancellationToken);
        await _audit.LogAsync(
            action: "resident.recovery_qr_revoked",
            buildingId: apt.BuildingId,
            apartmentId: apt.ApartmentId,
            userId: actorUserId,
            userRole: "admin",
            metadata: new { aptNumber = apt.ApartmentNumber, revoked },
            severity: "warning");

        return new(revoked ? ApartmentRecoveryOutcome.Revoked : ApartmentRecoveryOutcome.NoActiveToken);
    }
}
