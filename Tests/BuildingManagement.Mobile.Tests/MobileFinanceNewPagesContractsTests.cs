using BuildingManagement.Mobile.Contracts;
using Xunit;

namespace BuildingManagement.Mobile.Tests;

public class MobileFinanceNewPagesContractsTests
{
    [Fact]
    public void MobileInvoiceDto_HasExpectedFields()
    {
        var dto = new MobileInvoiceDto(
            "INV-1-101-20261227-000001", "عمارة الشروق", "1", "101", "ديسمبر 2026",
            "27/12/2026 04:58 PM", 1250.50m, "issued", "");

        Assert.Equal("INV-1-101-20261227-000001", dto.InvoiceNo);
        Assert.Equal("عمارة الشروق", dto.BuildingName);
        Assert.Equal("101", dto.ApartmentNumber);
        Assert.Equal(1250.50m, dto.Amount);
        Assert.Equal("issued", dto.Status);
    }

    [Fact]
    public void MobileFinancialPeriodDto_HasExpectedFields()
    {
        var dto = new MobileFinancialPeriodDto(
            "period-1", "2026-12", "open", DateTime.UtcNow, null, 50000m, 48000m);

        Assert.Equal("period-1", dto.PeriodId);
        Assert.Equal("2026-12", dto.Month);
        Assert.Equal("open", dto.Status);
        Assert.Equal(50000m, dto.TotalDeposits);
        Assert.Equal(48000m, dto.TotalLedger);
    }

    [Fact]
    public void MobileInvoicesPageResponse_CanBeEmpty()
    {
        var response = new MobileInvoicesPageResponse(Array.Empty<MobileInvoiceDto>(), 0m);
        Assert.Empty(response.Invoices);
        Assert.Equal(0m, response.Total);
    }

    [Fact]
    public void MobileFinancialPeriodsPageResponse_CanBeEmpty()
    {
        var response = new MobileFinancialPeriodsPageResponse(Array.Empty<MobileFinancialPeriodDto>());
        Assert.Empty(response.Periods);
    }

    // ---------- Admin management contract tests ----------

    [Fact]
    public void MobileAdminDto_HasExpectedFields()
    {
        var dto = new MobileAdminDto("admin-1", "أحمد محمد", "01234567890", ["bld-1"],
            true, 5, "admin", "ahmed@example.com");

        Assert.Equal("admin-1", dto.AdminId);
        Assert.Equal("أحمد محمد", dto.Name);
        Assert.Equal("01234567890", dto.Phone);
        Assert.True(dto.IsActive);
        Assert.Equal(5, dto.PermissionCount);
        Assert.Equal("admin", dto.Role);
    }

    [Fact]
    public void MobileAdminsPageResponse_CanBeEmpty()
    {
        var response = new MobileAdminsPageResponse(Array.Empty<MobileAdminDto>());
        Assert.Empty(response.Admins);
    }

    // ---------- Permission contract tests ----------

    [Fact]
    public void MobilePermissionDto_HasExpectedFields()
    {
        var dto = new MobilePermissionDto("expense.read", true);
        Assert.Equal("expense.read", dto.Permission);
        Assert.True(dto.Granted);
    }

    [Fact]
    public void MobilePermissionsPageResponse_HasAdminInfo()
    {
        var response = new MobilePermissionsPageResponse("admin-1", "أحمد محمد", Array.Empty<MobilePermissionDto>());
        Assert.Equal("admin-1", response.AdminId);
        Assert.Equal("أحمد محمد", response.AdminName);
        Assert.Empty(response.Permissions);
    }

    // ---------- Identity contract tests ----------

    [Fact]
    public void MobileIdentityPersonDto_HasExpectedFields()
    {
        var dto = new MobileIdentityPersonDto("person-1", "سارة علي", null, "01000000000", "sara@example.com",
            false);

        Assert.Equal("person-1", dto.PersonId);
        Assert.Equal("سارة علي", dto.DisplayName);
        Assert.False(dto.IsArchived);
    }

    [Fact]
    public void MobileIdentityPageResponse_CanBeEmpty()
    {
        var response = new MobileIdentityPageResponse(
            Array.Empty<MobileIdentityPersonDto>(),
            Array.Empty<MobileIdentityAccountDto>(),
            Array.Empty<MobileIdentityOccupancyDto>(),
            Array.Empty<MobileIdentityRoleDto>(),
            Array.Empty<MobileIdentityCatalogOptionDto>(),
            Array.Empty<MobileIdentityCatalogOptionDto>(),
            Array.Empty<MobileIdentityCatalogOptionDto>());
        Assert.Empty(response.People);
        Assert.Empty(response.Accounts);
        Assert.Empty(response.Occupancies);
        Assert.Empty(response.Roles);
    }

    [Fact]
    public void MobileIdentityGovernanceDtos_ExposeReadableScopedInventory()
    {
        var account = new MobileIdentityAccountDto("account-guid", "person-guid", "سارة علي", 1,
            true, null, 1, false, 0, 2);
        var occupancy = new MobileIdentityOccupancyDto("occupancy-guid", "person-guid", "سارة علي",
            "building-1", "عمارة النور", "apartment-4", "4", 1, true,
            DateTime.UtcNow, null, true);
        var role = new MobileIdentityRoleDto("assignment-guid", "account-guid", "سارة علي", "admin",
            1, "building-1", "عمارة النور", null, null, DateTime.UtcNow, null, null, "إسناد إداري");

        Assert.Equal("سارة علي", account.PersonName);
        Assert.Equal("عمارة النور", occupancy.BuildingName);
        Assert.Equal("4", occupancy.ApartmentNumber);
        Assert.True(occupancy.IsCurrent);
        Assert.Equal("admin", role.RoleKey);
        Assert.Equal("عمارة النور", role.BuildingName);
    }

    // ---------- Provisioning contract tests ----------

    [Fact]
    public void MobileProvisioningReportDto_HasExpectedFields()
    {
        var dto = new MobileProvisioningReportDto(10, 5, 15, 12, 10, 2, 3, "تم إنشاء 10 حسابات وتخطي 2.");
        Assert.Equal(10, dto.Eligible);
        Assert.Equal(5, dto.Provisionable);
        Assert.Equal(10, dto.ActiveAccounts);
        Assert.Equal("تم إنشاء 10 حسابات وتخطي 2.", dto.Message);
    }

    [Fact]
    public void MobileProvisioningResultDto_HasExpectedFields()
    {
        var dto = new MobileProvisioningResultDto(true, 10, 2, 5, "تم التفعيل بنجاح.");
        Assert.True(dto.Success);
        Assert.Equal(10, dto.Created);
        Assert.Equal(5, dto.Remaining);
    }

    // ---------- System health contract tests ----------

    [Fact]
    public void MobileHealthDto_HasExpectedFields()
    {
        var dto = new MobileHealthDto("Healthy", "1.3", "12h 30m", "Connected", "2026-12-27 16:00");
        Assert.Equal("Healthy", dto.Status);
        Assert.Equal("1.3", dto.Version);
        Assert.Equal("Connected", dto.Database);
    }

    [Fact]
    public void MobileHealthPageResponse_HasHealth()
    {
        var health = new MobileHealthDto("Healthy", "1.3", "12h 30m", "Connected", "2026-12-27 16:00");
        var response = new MobileHealthPageResponse(health);
        Assert.Same(health, response.Health);
    }

    // ---------- Logs contract tests ----------

    [Fact]
    public void MobileLogEntryDto_HasExpectedFields()
    {
        var dto = new MobileLogEntryDto("log-1", "Error", "فشل الاتصال", "AuthService", DateTime.UtcNow);
        Assert.Equal("log-1", dto.Id);
        Assert.Equal("Error", dto.Level);
        Assert.Equal("فشل الاتصال", dto.Message);
    }

    [Fact]
    public void MobileLogsPageResponse_CanBeEmpty()
    {
        var response = new MobileLogsPageResponse(Array.Empty<MobileLogEntryDto>());
        Assert.Empty(response.Logs);
        Assert.Equal(0, response.Total);
        Assert.Equal(1, response.Page);
    }

    [Fact]
    public void MobileLogsPageResponse_ExposesServerPagingMetadata()
    {
        var response = new MobileLogsPageResponse(
            [new MobileLogEntryDto("correlation-1", "Error", "فشل الاتصال", "Database", DateTime.UtcNow)],
            125, 2, 50);

        Assert.Single(response.Logs);
        Assert.Equal(125, response.Total);
        Assert.Equal(2, response.Page);
        Assert.Equal(50, response.PageSize);
    }

    // ---------- Presence contract tests ----------

    [Fact]
    public void MobilePresenceDto_HasExpectedFields()
    {
        var dto = new MobilePresenceDto("101", "أحمد محمد", true, "الآن");
        Assert.Equal("101", dto.ApartmentId);
        Assert.Equal("أحمد محمد", dto.ResidentName);
        Assert.True(dto.IsPresent);
    }

    [Fact]
    public void MobilePresencePageResponse_CanBeEmpty()
    {
        var response = new MobilePresencePageResponse(Array.Empty<MobilePresenceDto>());
        Assert.Empty(response.Presences);
    }

    // ---------- DVR contract tests ----------

    [Fact]
    public void MobileDvrDto_HasExpectedFields()
    {
        var dto = new MobileDvrDto("dvr-1", "الرواق الرئيسي", "192.168.1.50", "متصل", true);
        Assert.Equal("dvr-1", dto.DvrId);
        Assert.Equal("الرواق الرئيسي", dto.Name);
        Assert.True(dto.IsOnline);
    }

    [Fact]
    public void MobileDvrsPageResponse_CanBeEmpty()
    {
        var response = new MobileDvrsPageResponse(Array.Empty<MobileDvrDto>());
        Assert.Empty(response.Dvrs);
    }

    // ---------- Help contract tests ----------

    [Fact]
    public void MobileHelpTopicDto_HasExpectedFields()
    {
        var dto = new MobileHelpTopicDto("help-1", "كيفية دفع الإيجار", "المالية",
            "اضغط على زر الدفع في صفحة المحفظة.", "https://help.example.com/pay-rent");

        Assert.Equal("help-1", dto.Id);
        Assert.Equal("كيفية دفع الإيجار", dto.Title);
        Assert.Equal("المالية", dto.Category);
        Assert.Equal("https://help.example.com/pay-rent", dto.Url);
    }

    [Fact]
    public void MobileHelpPageResponse_CanBeEmpty()
    {
        var response = new MobileHelpPageResponse(Array.Empty<MobileHelpTopicDto>());
        Assert.Empty(response.Topics);
    }

    // ---------- WhatsApp contract tests ----------

    [Fact]
    public void MobileWhatsAppTemplateDto_HasExpectedFields()
    {
        var dto = new MobileWhatsAppTemplateDto("tmpl-1", "تذكير بالإيجار",
            "ياعميل، يرجى سداد إيجار الشهر الحالي.", true);

        Assert.Equal("tmpl-1", dto.Id);
        Assert.Equal("تذكير بالإيجار", dto.Name);
        Assert.True(dto.Active);
    }

    [Fact]
    public void MobileWhatsAppPageResponse_CanBeEmpty()
    {
        var response = new MobileWhatsAppPageResponse(Array.Empty<MobileWhatsAppTemplateDto>());
        Assert.Empty(response.Templates);
    }

    // ---------- QR Access contract tests ----------

    [Fact]
    public void MobileQrAccessDto_HasExpectedFields()
    {
        var dto = new MobileQrAccessDto("qr-1", "101", "أحمد محمد", "2026-12-31", true);

        Assert.Equal("qr-1", dto.LinkId);
        Assert.Equal("101", dto.ApartmentNumber);
        Assert.Equal("أحمد محمد", dto.ResidentName);
        Assert.True(dto.IsActive);
    }

    [Fact]
    public void MobileQrAccessPageResponse_CanBeEmpty()
    {
        var response = new MobileQrAccessPageResponse(Array.Empty<MobileQrAccessDto>());
        Assert.Empty(response.Links);
    }
}
