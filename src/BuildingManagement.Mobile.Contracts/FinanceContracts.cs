namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileFinanceRecordCreateRequest(
    string Month, string CategoryId, string Note, decimal Amount, string Date, string CommandId);

public sealed record MobileFinanceRecordReverseRequest(string Reason, string CommandId);
public sealed record MobileFinanceRecordMutationResponse(string RecordId, string Kind, string Status, string Month);
public sealed record MobileFinanceItemDto(string Id, string CategoryId, string Note, decimal Amount, string Date);
public sealed record MobileFinanceCategoryDto(string Id, string Name, string Color, bool Active, int Order);
public sealed record MobileFinancePageResponse(string Month, IReadOnlyList<MobileFinanceItemDto> Items,
    IReadOnlyList<MobileFinanceCategoryDto> Categories, decimal Total);

// ---------- Invoice contracts ----------

public sealed record MobileInvoiceDto(string InvoiceNo, string BuildingName, string BuildingNumber,
    string ApartmentNumber, string MonthLabel, string IssueDate, decimal Amount, string Status, string PdfUrl);

public sealed record MobileInvoicesPageResponse(IReadOnlyList<MobileInvoiceDto> Invoices, decimal Total);

// ---------- Financial period contracts ----------

public sealed record MobileFinancialPeriodDto(string PeriodId, string Month, string Status, DateTime OpenedAt,
    DateTime? ClosedAt, decimal TotalDeposits, decimal TotalLedger);

public sealed record MobileFinancialPeriodsPageResponse(IReadOnlyList<MobileFinancialPeriodDto> Periods);

// ---------- Admin management contracts ----------

public sealed record MobileAdminDto(string AdminId, string Name, string Phone, IReadOnlyList<string> BuildingIds,
    bool IsActive, int PermissionCount, string Role, string? Email);

public sealed record MobileAdminsPageResponse(IReadOnlyList<MobileAdminDto> Admins);

// ---------- Permission contracts ----------

public sealed record MobilePermissionDto(string Permission, bool Granted);

public sealed record MobilePermissionsPageResponse(string AdminId, string AdminName,
    IReadOnlyList<MobilePermissionDto> Permissions);

// ---------- Identity governance contracts ----------

public sealed record MobileIdentityPersonDto(string PersonId, string DisplayName, string? LegalName, string? Phone,
    string? Email, bool IsArchived);

public sealed record MobileIdentityAccountDto(string AccountId, string PersonId, string PersonName, byte Status,
    bool MustChangePin, DateTime? LastLoginAtUtc, int ActiveCredentials, bool TwoFactorEnabled,
    int UnusedRecoveryCodes, int PreferenceCount);

public sealed record MobileIdentityOccupancyDto(string OccupancyId, string PersonId, string PersonName,
    string BuildingId, string BuildingName, string ApartmentId, string ApartmentNumber, byte OccupancyType,
    bool IsPrimary, DateTime ValidFromUtc, DateTime? ValidToUtc, bool IsCurrent);

public sealed record MobileIdentityRoleDto(string AssignmentId, string AccountId, string PersonName, string RoleKey,
    byte ScopeType, string? BuildingId, string? BuildingName, string? ApartmentId, string? ApartmentNumber,
    DateTime ValidFromUtc, DateTime? ValidToUtc, DateTime? RevokedAtUtc, string? GrantReason);

public sealed record MobileIdentityCatalogOptionDto(string Id, string Name, string? ParentId);

public sealed record MobileIdentityPageResponse(IReadOnlyList<MobileIdentityPersonDto> People,
    IReadOnlyList<MobileIdentityAccountDto> Accounts, IReadOnlyList<MobileIdentityOccupancyDto> Occupancies,
    IReadOnlyList<MobileIdentityRoleDto> Roles, IReadOnlyList<MobileIdentityCatalogOptionDto> Buildings,
    IReadOnlyList<MobileIdentityCatalogOptionDto> Apartments,
    IReadOnlyList<MobileIdentityCatalogOptionDto> RoleOptions);

/// <summary>Creates or updates a canonical person identity through the mobile governance API.</summary>
public sealed record MobileIdentityPersonMutationRequest(string DisplayName, string? LegalName, string? Phone, string? Email);

/// <summary>Archives or restores a person identity without deleting its history.</summary>
public sealed record MobileIdentityArchiveRequest(bool Archived);
/// <summary>Creates an apartment occupancy for an existing canonical person.</summary>
public sealed record MobileIdentityOccupancyMutationRequest(Guid PersonId, string BuildingId, string ApartmentId, byte OccupancyType,
    bool IsPrimary, DateTime ValidFromUtc, string? Notes);

/// <summary>Ends an existing occupancy while retaining its history.</summary>
public sealed record MobileIdentityEndOccupancyRequest(DateTime ValidToUtc);

/// <summary>Creates a scoped role assignment for an existing account.</summary>
public sealed record MobileIdentityRoleMutationRequest(Guid AccountId, string RoleKey, byte ScopeType,
    string? BuildingId, string? ApartmentId, DateTime ValidFromUtc, DateTime? ValidToUtc, string Reason);

/// <summary>Revokes a role assignment with an audit reason.</summary>
public sealed record MobileIdentityRevokeRoleRequest(string Reason);


// ---------- Resident provisioning contracts ----------

public sealed record MobileProvisioningReportDto(int Eligible, int Provisionable, int TotalPersons, int TotalAccounts,
    int ActiveAccounts, int NonActiveAccounts, int AccountsRequiringPinChange, string Message);

public sealed record MobileProvisioningResultDto(bool Success, int Created, int Skipped, int Remaining, string Message);

public sealed record MobileProvisioningBatchRequest(int BatchSize = 25);

// ---------- System health contracts ----------

public sealed record MobileHealthDto(string Status, string Version, string Uptime, string Database, string LastCheck);

public sealed record MobileHealthPageResponse(MobileHealthDto Health);

// ---------- Application logs contracts ----------

public sealed record MobileLogEntryDto(string Id, string Level, string Message, string Source, DateTime Timestamp);

public sealed record MobileLogsPageResponse(IReadOnlyList<MobileLogEntryDto> Logs, int Total = 0, int Page = 1, int PageSize = 50);

// ---------- Presence contracts ----------

public sealed record MobilePresenceDto(string ApartmentId, string ResidentName, bool IsPresent, string LastSeen);

public sealed record MobilePresencePageResponse(IReadOnlyList<MobilePresenceDto> Presences);

// ---------- DVR contracts ----------

public sealed record MobileDvrDto(string DvrId, string Name, string IpAddress, string Status, bool IsOnline);

public sealed record MobileDvrsPageResponse(IReadOnlyList<MobileDvrDto> Dvrs);

// ---------- Help contracts ----------

public sealed record MobileHelpTopicDto(string Id, string Title, string Category, string Content, string? Url);

public sealed record MobileHelpPageResponse(IReadOnlyList<MobileHelpTopicDto> Topics);

// ---------- WhatsApp contracts ----------

public sealed record MobileWhatsAppTemplateDto(string Id, string Name, string Message, bool Active);

public sealed record MobileWhatsAppApartmentDto(string Id, int Number, string Owner);
public sealed record MobileWhatsAppPageResponse(IReadOnlyList<MobileWhatsAppTemplateDto> Templates, IReadOnlyList<MobileWhatsAppApartmentDto>? Apartments = null);

// ---------- QR Access contracts ----------

public sealed record MobileQrAccessDto(string LinkId, string ApartmentNumber, string ResidentName, string ExpiresAt, bool IsActive);

public sealed record MobileQrAccessPageResponse(IReadOnlyList<MobileQrAccessDto> Links);
