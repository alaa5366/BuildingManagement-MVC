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
                AddTab(L("المحفظة", "Wallet"), () => new MobileFeaturePage(api, "wallet"));
                AddTab(L("الصيانة", "Maintenance"), () => new MobileFeaturePage(api, "maintenance"));
                AddTab(L("الإشعارات", "Notifications"), () => new MobileFeaturePage(api, "notifications"));
                break;
            case "admin":
                AddTab(L("الشقق", "Apartments"), () => new MobileFeaturePage(api, "building-management"));
                AddTab(L("السكان", "Residents"), () => new MobileFeaturePage(api, "residents"));
                AddTab(L("المحفظة", "Wallet"), () => new MobileFeaturePage(api, "wallet"));
                break;
            case "tenantbilling":
                AddTab(L("الاشتراكات", "Subscriptions"), () => new MobileFeaturePage(api, "subscriptions"));
                break;
            case "superadmin":
                AddTab(L("العمارات", "Buildings"), () => new MobileFeaturePage(api, "buildings"));
                AddTab(L("المنصة", "Platform"), () => new MobileFeaturePage(api, "platform"));
                AddTab(L("الاشتراكات", "Subscriptions"), () => new MobileFeaturePage(api, "subscriptions"));
                break;
        }
        AddTab(L("الإعدادات", "Settings"), () => new SettingsPage(api));

        Items.Add(tabs);
    }

    private static string L(string arabic, string english) =>
        MobileLocalization.CurrentLanguage == "ar" ? arabic : english;
}
