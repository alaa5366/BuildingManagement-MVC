using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile;

/// <summary>
/// Workspace shell shown after sign-in: a bottom tab bar with the sections that
/// matter for the signed-in role, while every other section stays reachable from
/// the home dashboard.
/// </summary>
public sealed class AppShell : Shell
{
    public AppShell(MobileApiClient api, MobileOfflineCache offlineCache, MobileContextDto context)
    {
        FlyoutBehavior = FlyoutBehavior.Disabled;
        BackgroundColor = Colors.White;
        SetForegroundColor(this, Color.FromArgb("#176B5B"));
        SetTitleColor(this, Color.FromArgb("#12433C"));
        SetUnselectedColor(this, Color.FromArgb("#71808A"));
        SetDisabledColor(this, Color.FromArgb("#A8B8B0"));
        SetTabBarBackgroundColor(this, Color.FromArgb("#FFFFFF"));
        SetTabBarTitleColor(this, Color.FromArgb("#176B5B"));
        SetTabBarForegroundColor(this, Color.FromArgb("#176B5B"));
        SetTabBarUnselectedColor(this, Color.FromArgb("#71808A"));
        SetTabBarDisabledColor(this, Color.FromArgb("#A8B8B0"));
        var tabs = new TabBar();

        void AddTab(string title, Func<Page> factory) =>
            tabs.Items.Add(new ShellContent
            {
                Title = title,
                ContentTemplate = new DataTemplate(factory)
            });

        AddTab(L("الرئيسية", "Home"), () => new HomePage(api, offlineCache));
        switch (context.Role?.ToLowerInvariant())
        {
            case "resident":
                AddTab(L("المحفظة", "Wallet"), () => new Pages.WalletPage(api));
                AddTab(L("الفواتير", "Invoices"), () => new Pages.InvoicePage(api));
                AddTab(L("الصيانة", "Maintenance"), () => new Pages.MaintenancePage(api));
                AddTab(L("الإشعارات", "Notifications"), () => new Pages.NotificationsPage(api));
                break;
            case "admin":
                AddTab(L("الشقق", "Apartments"), () => new Pages.BuildingManagementPage(api));
                AddTab(L("السكان", "Residents"), () => new Pages.ResidentsPage(api));
                AddTab(L("المحفظة", "Wallet"), () => new Pages.WalletPage(api));
                AddTab(L("الفواتير", "Invoices"), () => new Pages.InvoicePage(api));
                AddTab(L("الفترات المالية", "Financial Periods"), () => new Pages.FinancialPeriodsPage(api));
                AddTab(L("المشرفون", "Admins"), () => new Pages.AdminsPage(api));
                AddTab(L("الصلاحيات", "Permissions"), () => new Pages.PermissionsPage(api));
                AddTab(L("الهوية", "Identity"), () => new Pages.IdentityPage(api));
                AddTab(L("تفعيل الحسابات", "Provisioning"), () => new Pages.ProvisioningPage(api));
                AddTab(L("صحة النظام", "System Health"), () => new Pages.SystemHealthPage(api));
                AddTab(L("السجلات", "Logs"), () => new Pages.ApplicationLogsPage(api));
                AddTab(L("واتساب الأعمال", "WhatsApp"), () => new Pages.WhatsAppPage(api));
                AddTab(L("أكواد الوصول QR", "QR Access"), () => new Pages.QrAccessPage(api));
                break;
            case "tenantbilling":
                AddTab(L("الاشتراكات", "Subscriptions"), () => new Pages.TenantBillingPage(api));
                AddTab(L("الفواتير", "Invoices"), () => new Pages.InvoicePage(api));
                break;
            case "superadmin":
                AddTab(L("العمارات", "Buildings"), () => new Pages.PlatformBuildingsPage(api));
                AddTab(L("المنصة", "Platform"), () => new Pages.PlatformPage(api));
                AddTab(L("الفواتير", "Invoices"), () => new Pages.InvoicePage(api));
                AddTab(L("الفترات المالية", "Financial Periods"), () => new Pages.FinancialPeriodsPage(api));
                AddTab(L("المشرفون", "Admins"), () => new Pages.AdminsPage(api));
                AddTab(L("الصلاحيات", "Permissions"), () => new Pages.PermissionsPage(api));
                AddTab(L("الهوية", "Identity"), () => new Pages.IdentityPage(api));
                AddTab(L("تفعيل الحسابات", "Provisioning"), () => new Pages.ProvisioningPage(api));
                AddTab(L("صحة النظام", "System Health"), () => new Pages.SystemHealthPage(api));
                AddTab(L("السجلات", "Logs"), () => new Pages.ApplicationLogsPage(api));
                AddTab(L("الحضور", "Presence"), () => new Pages.PresencePage(api));
                AddTab(L("أجهزة DVR", "DVRs"), () => new Pages.DvrsPage(api));
                AddTab(L("واتساب الأعمال", "WhatsApp"), () => new Pages.WhatsAppPage(api));
                AddTab(L("أكواد الوصول QR", "QR Access"), () => new Pages.QrAccessPage(api));
                break;
        }
        AddTab(L("المساعدة", "Help"), () => new Pages.HelpPage(api));
        AddTab(L("الإعدادات", "Settings"), () => new SettingsPage(api));

        Items.Add(tabs);
    }

    private static string L(string arabic, string english) =>
        MobileLocalization.CurrentLanguage == "ar" ? arabic : english;
}
