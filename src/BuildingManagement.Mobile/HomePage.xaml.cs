using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile;

/// <summary>
/// Post sign-in launchpad: a role-aware grid of service tiles. Each tile opens its
/// own dedicated page; this page never loads feature data itself.
/// </summary>
public partial class HomePage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly MobileOfflineCache _offlineCache;
    private readonly List<TileEntry> _tiles = new();

    private sealed record TileEntry(string Section, Button Button, Func<MobileMeResponse, bool> IsVisible);

    public HomePage(MobileApiClient api, MobileOfflineCache offlineCache)
    {
        InitializeComponent();
        _api = api;
        _offlineCache = offlineCache;
        BuildTiles();
        ApplyChrome();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        ApplyChrome();
        await LoadAsync();
    }

    private void ApplyChrome()
    {
        FlowDirection = MobileLocalization.Direction;
        Title = MobileLocalization.Get("home");
        DashboardActionsTitle.Text = MobileLocalization.CurrentLanguage switch
        {
            "ar" => "الخدمات المتاحة",
            "fr" => "Accès rapide",
            "de" => "Schnellzugriff",
            _ => "Quick access"
        };
        RefreshButton.Text = MobileLocalization.Get("refresh");
        LogoutButton.Text = MobileLocalization.Get("signOut");
    }

    private void BuildTiles()
    {
        AddTile("wallet", "المحفظة", "Wallet", "💰", profile => profile.Role is "resident" or "admin");
        AddTile("maintenance", "الصيانة", "Maintenance", "🛠️", profile => profile.Role is "resident" or "admin");
        AddTile("polls", "استطلاعات المبنى", "Polls", "📊",
            profile => profile.Role == "resident" ||
                profile.Permissions.Contains("polls.manage", StringComparer.OrdinalIgnoreCase));
        AddTile("announcements", "الإعلانات", "Announcements", "📣",
            profile => profile.Role == "resident" ||
                profile.Permissions.Contains("notification.dispatch", StringComparer.OrdinalIgnoreCase));
        AddTile("notifications", "الإشعارات", "Notifications", "🔔", profile => profile.Role is "resident" or "admin");
        AddTile("qr", "QR والدخول", "QR access", "🔑",
            profile => profile.Role == "resident" ||
                profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase));
        AddTile("phone-corrections", "تصحيح الهاتف", "Phone updates", "📱",
            profile => profile.Role is "resident" or "superadmin" ||
                profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase));
        AddTile("resident-home", "ملخص الشقة", "Home summary", "🏠", profile => profile.Role == "resident");
        AddTile("building-management", "إدارة العمارة", "Building", "🏢",
            profile => profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase));
        AddTile("residents", "السكان", "Residents", "👥",
            profile => profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase));
        AddTile("finance", "المالية", "Finance", "📒",
            profile => profile.Role == "admin" &&
                (profile.Permissions.Contains("expense.read", StringComparer.OrdinalIgnoreCase) ||
                 profile.Permissions.Contains("revenue.read", StringComparer.OrdinalIgnoreCase)));
        AddTile("reports", "التقارير المالية", "Reports", "📈",
            profile => profile.Permissions.Contains("reports.view", StringComparer.OrdinalIgnoreCase));
        AddTile("cameras", "الكاميرات و DVR", "DVR & Cameras", "📷",
            profile => profile.Permissions.Contains("dvrs.manage", StringComparer.OrdinalIgnoreCase));
        AddTile("platform-overview", "المنصة", "Platform", "🛡️", profile => profile.Role == "superadmin");
        AddTile("platform-accounts", "الحسابات", "Accounts", "👤", profile => profile.Role == "superadmin");
        AddTile("platform-buildings", "العمارات", "Buildings", "🏬", profile => profile.Role == "superadmin");
        AddTile("platform-demos", "طلبات العروض", "Demo requests", "📝", profile => profile.Role == "superadmin");
        AddTile("platform-payments", "المدفوعات", "Payments", "💳", profile => profile.Role == "superadmin");
        AddTile("platform-audit", "سجل التدقيق", "Audit log", "🧾", profile => profile.Role == "superadmin");
        AddTile("platform-plans", "الخطط", "Plans", "📦", profile => profile.Role == "superadmin");
        AddTile("backups", "النسخ الاحتياطي", "Backups", "💾",
            profile => profile.Role == "superadmin" &&
                profile.Permissions.Contains("backup.view", StringComparer.OrdinalIgnoreCase));
        AddTile("languages", "اللغات والترجمة", "Languages", "🌐",
            profile => profile.Role == "superadmin" &&
                profile.Permissions.Contains("settings.manage.global", StringComparer.OrdinalIgnoreCase));
        AddTile("settings", "الإعدادات", "Settings", "⚙️", _ => true);
    }

    private void AddTile(string section, string arabic, string english, string emoji, Func<MobileMeResponse, bool> isVisible)
    {
        var button = new Button
        {
            Text = emoji + " " + (MobileLocalization.CurrentLanguage == "ar" ? arabic : english),
            CommandParameter = section,
            BackgroundColor = Color.FromArgb("#F0F6F2"),
            TextColor = Color.FromArgb("#185443"),
            CornerRadius = 18,
            FontSize = 13,
            Padding = new Thickness(8),
            HeightRequest = 88,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
            IsVisible = false
        };
        button.Clicked += OnDashboardNavigateClicked;
        _tiles.Add(new TileEntry(section, button, isVisible));
    }

    private async Task LoadAsync()
    {
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access))
            {
                WelcomeLabel.Text = MobileLocalization.Get("sessionExpired");
                return;
            }
            var profile = await _api.GetMeAsync(access);
            if (profile is null)
            {
                WelcomeLabel.Text = MobileLocalization.Get("sessionExpired");
                return;
            }
            await TrySaveCacheAsync("profile", "active", profile);
            ShowProfile(profile, offline: false);
            DashboardNavigation.IsVisible = true;
            foreach (var tile in _tiles)
                tile.Button.IsVisible = tile.IsVisible(profile);
            ArrangeTiles();
        }
        catch (HttpRequestException ex) when (ex.StatusCode is null)
        {
            var cachedProfile = await LoadCachedAsync<MobileMeResponse>("profile", "active");
            if (cachedProfile is not null) ShowProfile(cachedProfile, offline: true);
            else WelcomeLabel.Text = MobileLocalization.Get("connectionUnavailable");
        }
        catch (HttpRequestException)
        {
            WelcomeLabel.Text = MobileLocalization.Get("sessionExpired");
        }
        catch (UnauthorizedAccessException)
        {
            WelcomeLabel.Text = MobileLocalization.Get("sessionExpired");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mobile dashboard load failed: {ex}");
            WelcomeLabel.Text = MobileLocalization.Get("loadError");
        }
    }

    private void ShowProfile(MobileMeResponse profile, bool offline)
    {
        var isArabic = MobileLocalization.CurrentLanguage == "ar";
        var name = GetReadableDisplayName(profile);
        WelcomeLabel.Text = string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase)
            ? (isArabic ? $"مرحبًا بك في {name}" : $"Welcome to {name}")
            : $"{MobileLocalization.Get("welcome")} {name}";
        ContextLabel.Text = BuildReadableContext(profile, MobileLocalization.Get(profile.Role), offline);
        DashboardNavigation.IsVisible = true;
        foreach (var tile in _tiles)
            tile.Button.IsVisible = !offline && tile.IsVisible(profile);
        // Offline: only pages backed by the local cache and settings stay reachable.
        if (offline)
        {
            var settingsTile = _tiles.FirstOrDefault(tile => tile.Section == "settings");
            if (settingsTile is not null) settingsTile.Button.IsVisible = true;
        }
        ArrangeTiles();
    }

    private void ArrangeTiles()
    {
        DashboardTilesGrid.Children.Clear();
        DashboardTilesGrid.RowDefinitions.Clear();
        var visibleTiles = _tiles.Where(tile => tile.Button.IsVisible).Select(tile => tile.Button).ToArray();
        var rowCount = (visibleTiles.Length + 1) / 2;
        for (var row = 0; row < rowCount; row++)
            DashboardTilesGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (var index = 0; index < visibleTiles.Length; index++)
        {
            var tile = visibleTiles[index];
            Grid.SetRow(tile, index / 2);
            Grid.SetColumn(tile, index % 2);
            DashboardTilesGrid.Children.Add(tile);
        }
    }

    private async void OnDashboardNavigateClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string section }) return;
        var api = _api;
        switch (section)
        {
            case "wallet": await Navigation.PushAsync(new Pages.WalletPage(api)); return;
            case "maintenance": await Navigation.PushAsync(new Pages.MaintenancePage(api)); return;
            case "polls": await Navigation.PushAsync(new Pages.PollsPage(api)); return;
            case "announcements": await Navigation.PushAsync(new Pages.AnnouncementsPage(api)); return;
            case "notifications": await Navigation.PushAsync(new Pages.NotificationsPage(api)); return;
            case "qr": await Navigation.PushAsync(new Pages.QrPage(api)); return;
            case "phone-corrections": await Navigation.PushAsync(new Pages.PhoneCorrectionsPage(api)); return;
            case "resident-home": await Navigation.PushAsync(new Pages.ResidentHomePage(api)); return;
            case "building-management": await Navigation.PushAsync(new Pages.BuildingManagementPage(api)); return;
            case "residents": await Navigation.PushAsync(new Pages.ResidentsPage(api)); return;
            case "finance": await Navigation.PushAsync(new Pages.FinancePage(api)); return;
            case "reports": await Navigation.PushAsync(new Pages.ReportsPage(api)); return;
            case "cameras": await Navigation.PushAsync(new Pages.CamerasPage(api)); return;
            case "platform-overview":
            case "platform-subscriptions": await Navigation.PushAsync(new Pages.PlatformPage(api)); return;
            case "platform-accounts": await Navigation.PushAsync(new Pages.AccountsPage(api)); return;
            case "platform-buildings": await Navigation.PushAsync(new Pages.PlatformBuildingsPage(api)); return;
            case "platform-demos": await Navigation.PushAsync(new Pages.DemosPage(api)); return;
            case "platform-payments": await Navigation.PushAsync(new Pages.PaymentsPage(api)); return;
            case "platform-audit": await Navigation.PushAsync(new Pages.AuditLogPage(api)); return;
            case "platform-plans": await Navigation.PushAsync(new Pages.PlansPage(api)); return;
            case "backups": await Navigation.PushAsync(new Pages.BackupsPage(api)); return;
            case "languages": await Navigation.PushAsync(new Pages.LanguagesPage(api)); return;
            case "settings": await Navigation.PushAsync(new SettingsPage(api)); return;
            default:
                await DisplayAlertAsync("BuildingManagement", MobileStrings.T("هذا القسم غير متاح حالياً على التطبيق."), "حسناً");
                return;
        }
    }

    private async void OnRefreshClicked(object? sender, EventArgs e) => await LoadAsync();

    private async void OnLogoutClicked(object? sender, EventArgs e)
    {
        try
        {
            var refresh = await MobileSessionStorage.GetRefreshTokenAsync();
            if (!string.IsNullOrWhiteSpace(refresh))
            {
                try { await _api.LogoutAsync(refresh); }
                catch (HttpRequestException) { /* Offline sign-out still clears local credentials and encrypted cache. */ }
            }
            await MobileSessionStorage.ClearAsync();
            (Application.Current as App)?.ResetToLogin();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("logoutError"), "OK");
        }
    }

    private static string GetReadableDisplayName(MobileMeResponse profile)
    {
        var isArabic = MobileLocalization.CurrentLanguage == "ar";
        if (string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase))
        {
            var apartment = IsReadableLabel(profile.ApartmentLabel)
                ? profile.ApartmentLabel!.Trim()
                : profile.ApartmentNumber?.ToString(CultureInfo.CurrentCulture);
            if (!string.IsNullOrWhiteSpace(apartment))
                return isArabic ? $"شقة {apartment}" : $"Apartment {apartment}";
            return isArabic ? "الشقة" : "Apartment";
        }

        if (IsReadableLabel(profile.DisplayName)) return profile.DisplayName!.Trim();
        return string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase)
            ? (isArabic ? "مسؤول المنصة" : "Platform administrator")
            : (isArabic ? "مسؤول المبنى" : "Building administrator");
    }

    private static bool IsReadableLabel(string? value) =>
        !string.IsNullOrWhiteSpace(value) && !Guid.TryParse(value.Trim(), out _);

    private static string BuildReadableContext(MobileMeResponse profile, string roleLabel, bool offline = false)
    {
        var isArabic = MobileLocalization.CurrentLanguage == "ar";
        var isResident = string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase);
        // The apartment is already in the welcome line; the context adds the workspace scope.
        var parts = new List<string> { isResident ? (isArabic ? "ساكن" : "Resident") : roleLabel };
        if (IsReadableLabel(profile.BuildingName))
            parts.Add(profile.BuildingName!.Trim());
        else if (!string.IsNullOrWhiteSpace(profile.BuildingNumber))
            parts.Add((isArabic ? "مبنى " : "Building ") + profile.BuildingNumber.Trim());
        if (IsReadableLabel(profile.FloorLabel))
            parts.Add((isArabic ? "الدور " : "Floor ") + profile.FloorLabel!.Trim());
        if (offline) parts.Add(MobileLocalization.Get("offlineReadOnly"));
        return string.Join("  •  ", parts);
    }

    private static string GetCacheScope(MobileMeResponse profile)
    {
        var permissionHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("|", profile.Permissions.OrderBy(permission => permission, StringComparer.OrdinalIgnoreCase)))));
        return $"{profile.AccountId}|{profile.TenantId}|{profile.Role}|{profile.BuildingId}|{profile.ApartmentId}|{permissionHash}";
    }

    private async Task TrySaveCacheAsync<T>(string name, string scope, T value)
    {
        try { await _offlineCache.SaveAsync(name, scope, value); }
        catch (Exception) { /* Offline cache failure must never block live app usage. */ }
    }

    private async Task<T?> LoadCachedAsync<T>(string name, string scope)
    {
        try { return await _offlineCache.LoadAsync<T>(name, scope); }
        catch (Exception) { return default; }
    }
}
