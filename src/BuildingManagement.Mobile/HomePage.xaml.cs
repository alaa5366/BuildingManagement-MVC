using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile;

public partial class HomePage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly MobileOfflineCache _offlineCache;
    private readonly ObservableCollection<MobileNotificationItem> _notifications = [];
    private readonly ObservableCollection<MobileMaintenanceItem> _maintenance = [];
    private readonly ObservableCollection<MobilePendingDepositItem> _pendingDeposits = [];
    private readonly ObservableCollection<MobileDepositHistoryItem> _depositHistory = [];
    private readonly ObservableCollection<MobilePollItem> _polls = [];
    private FileResult? _selectedReceipt;

    public HomePage(MobileApiClient api, MobileOfflineCache offlineCache)
    {
        InitializeComponent();
        _api = api;
        _offlineCache = offlineCache;
        NotificationsView.ItemsSource = _notifications;
        MaintenanceView.ItemsSource = _maintenance;
        PendingDepositsView.ItemsSource = _pendingDeposits;
        DepositHistoryView.ItemsSource = _depositHistory;
        PollsView.ItemsSource = _polls;
        ApplyLocalization();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        ApplyLocalization();
        await LoadAsync();
    }

    private void ApplyLocalization()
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
        TotalTenantsCaption.Text = MobileLocalization.Get("totalTenants");
        ActiveTenantsCaption.Text = MobileLocalization.Get("activeTenants");
        DemoTenantsCaption.Text = MobileLocalization.Get("demoTenants");
        TotalSubscriptionsCaption.Text = MobileLocalization.Get("totalSubscriptions");
        ActiveSubscriptionsCaption.Text = MobileLocalization.Get("activeSubscriptions");
        TrialSubscriptionsCaption.Text = MobileLocalization.Get("trialSubscriptions");
        SubscriptionsListTitle.Text = MobileLocalization.Get("customerSubscriptions");
        NoSubscriptionsLabel.Text = MobileLocalization.Get("noSubscriptions");
        NotificationsTitle.Text = MobileLocalization.Get("notifications");
        PlatformOverviewTitle.Text = MobileLocalization.Get("platformOverview");
        MaintenanceTitle.Text = MobileLocalization.Get("maintenance");
        WalletTitle.Text = MobileLocalization.Get("walletTitle");
        SubmitDepositButton.Text = MobileLocalization.Get("submitDeposit");
        IssueInvoiceButton.Text = MobileLocalization.Get("issueInvoice");
        PendingDepositsTitle.Text = MobileLocalization.Get("pendingDeposits");
        AnnouncementPanelTitle.Text = MobileLocalization.Get("announcementTitle");
        AnnouncementTitleEntry.Placeholder = MobileLocalization.Get("announcementSubject");
        AnnouncementBodyEditor.Placeholder = MobileLocalization.Get("announcementBody");
        PublishAnnouncementButton.Text = MobileLocalization.Get("publishAnnouncement");
        ChooseReceiptButton.Text = MobileLocalization.Get("chooseReceipt");
        PollsTitle.Text = MobileLocalization.Get("polls");
        PollQuestionEntry.Placeholder = MobileLocalization.Get("pollQuestion");
        PollOptionsEntry.Placeholder = MobileLocalization.Get("pollOptions");
        PollDeadlineEntry.Placeholder = MobileLocalization.Get("pollDeadline");
        CreatePollButton.Text = MobileLocalization.Get("createPoll");
        RequestPanelTitle.Text = MobileLocalization.Get("newMaintenanceRequest");
        MaintenanceRequestTitleEntry.Placeholder = MobileLocalization.Get("requestTitle");
        MaintenanceRequestDescriptionEditor.Placeholder = MobileLocalization.Get("requestDescription");
        SubmitMaintenanceButton.Text = MobileLocalization.Get("submitRequest");
        RefreshButton.Text = MobileLocalization.Get("refresh");
        LogoutButton.Text = MobileLocalization.Get("signOut");
        EmptyNotificationsLabel.Text = MobileLocalization.Get("noNotifications");
        EmptyMaintenanceLabel.Text = MobileLocalization.Get("noMaintenance");
        NotificationsNavButton.Text = MobileLocalization.Get("notifications");
        WalletNavButton.Text = MobileLocalization.Get("walletTitle");
        MaintenanceNavButton.Text = MobileLocalization.Get("maintenance");
        PollsNavButton.Text = MobileLocalization.Get("polls");
        PlatformOverviewNavButton.Text = "📈 " + MobileLocalization.Get("platformOverview");
        PlatformSubscriptionsNavButton.Text = MobileLocalization.Get("customerSubscriptions");
        SettingsNavButton.Text = "⚙️ " + MobileLocalization.Get("settings");
        AnnouncementsNavButton.Text = MobileLocalization.Get("announcements");
        FinanceNavButton.Text = MobileLocalization.Get("expenses");
        QrNavButton.Text = "🔑 " + MobileLocalization.Get("qrAccess");
        ResidentHomeSummaryNavButton.Text = "🏠 " + MobileLocalization.Get("residentHomeSummary");
        BuildingManagementNavButton.Text = "🏢 Building";
        ResidentsNavButton.Text = "👥 " + MobileLocalization.Get("resident");
        PlatformAccountsNavButton.Text = "👤 Accounts";
        PlatformBuildingsNavButton.Text = "🏬 Buildings";
        PlatformDemosNavButton.Text = "📝 Demo requests";
        CamerasNavButton.Text = "📷 " + (MobileLocalization.CurrentLanguage == "ar" ? "الكاميرات و DVR" : "DVR & Cameras");
        ReportsNavButton.Text = "📊 " + (MobileLocalization.CurrentLanguage == "ar" ? "التقارير المالية" : "Financial reports");
        BackupsNavButton.Text = "💾 " + (MobileLocalization.CurrentLanguage == "ar" ? "النسخ الاحتياطي" : "Backups");
        LanguagesNavButton.Text = "🌐 " + (MobileLocalization.CurrentLanguage == "ar" ? "اللغات والترجمة" : "Languages");
        PhoneCorrectionsNavButton.Text = "📱 " + (MobileLocalization.CurrentLanguage == "ar" ? "تصحيح الهاتف" : "Phone updates");

        // These tiles all shared one generic icon: the emoji in the title is the icon now.
        foreach (var element in new VisualElement[]
        {
            PlatformOverviewNavButton, SettingsNavButton, QrNavButton, BuildingManagementNavButton,
            ResidentsNavButton, PlatformAccountsNavButton, PlatformBuildingsNavButton,
            PlatformDemosNavButton, ResidentHomeSummaryNavButton, CamerasNavButton,
            ReportsNavButton, BackupsNavButton, LanguagesNavButton, PhoneCorrectionsNavButton
        })
        {
            if (element is Button tile) tile.ImageSource = null;
        }
    }

    private async void OnDashboardNavigateClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string section }) return;
        if (section == "settings")
        {
            await Navigation.PushAsync(new SettingsPage(_api));
            return;
        }
        if (section == "notifications")
        {
            await Navigation.PushAsync(new Pages.NotificationsPage(_api));
            return;
        }
        if (section == "wallet")
        {
            await Navigation.PushAsync(new Pages.WalletPage(_api));
            return;
        }
        if (section == "maintenance")
        {
            await Navigation.PushAsync(new Pages.MaintenancePage(_api));
            return;
        }
        if (section == "announcements")
        {
            await Navigation.PushAsync(new Pages.AnnouncementsPage(_api));
            return;
        }
        if (section == "polls")
        {
            await Navigation.PushAsync(new Pages.PollsPage(_api));
            return;
        }
        if (section == "building-management")
        {
            await Navigation.PushAsync(new Pages.BuildingManagementPage(_api));
            return;
        }
        if (section == "residents")
        {
            await Navigation.PushAsync(new Pages.ResidentsPage(_api));
            return;
        }
        if (section == "reports")
        {
            await Navigation.PushAsync(new Pages.ReportsPage(_api));
            return;
        }
        if (section == "finance")
        {
            await Navigation.PushAsync(new Pages.FinancePage(_api));
            return;
        }
        if (section == "qr")
        {
            await Navigation.PushAsync(new Pages.QrPage(_api));
            return;
        }
        if (section == "resident-home")
        {
            await Navigation.PushAsync(new Pages.ResidentHomePage(_api));
            return;
        }
        if (section == "phone-corrections")
        {
            await Navigation.PushAsync(new Pages.PhoneCorrectionsPage(_api));
            return;
        }
        if (section == "cameras")
        {
            await Navigation.PushAsync(new Pages.CamerasPage(_api));
            return;
        }
        if (section is "platform-overview" or "platform-subscriptions")
        {
            await Navigation.PushAsync(new Pages.PlatformPage(_api));
            return;
        }
        if (section == "platform-demos")
        {
            await Navigation.PushAsync(new Pages.DemosPage(_api));
            return;
        }
        if (section == "platform-buildings")
        {
            await Navigation.PushAsync(new Pages.PlatformBuildingsPage(_api));
            return;
        }
        if (section == "platform-accounts")
        {
            await Navigation.PushAsync(new Pages.AccountsPage(_api));
            return;
        }
        var pageSection = section switch
        {
            "platform-overview" => "platform",
            "platform-subscriptions" => "subscriptions",
            "platform-accounts" => "accounts",
            "platform-buildings" => "buildings",
            "platform-demos" => "demos",
            _ => section
        };
        await Navigation.PushAsync(new MobileFeaturePage(_api, pageSection));
    }
    // Rebuild visible dashboard tiles in display order so role-specific hidden
    // features never leave empty grid rows or isolated cards.
    private void ArrangeDashboardTiles()
    {
        var tiles = new Button[]
        {
            PlatformOverviewNavButton, PlatformSubscriptionsNavButton,
            NotificationsNavButton, WalletNavButton, MaintenanceNavButton, PollsNavButton,
            SettingsNavButton, AnnouncementsNavButton, FinanceNavButton, QrNavButton,
            BuildingManagementNavButton, ResidentsNavButton, PlatformAccountsNavButton,
            PlatformBuildingsNavButton, PlatformDemosNavButton, ResidentHomeSummaryNavButton,
            CamerasNavButton, ReportsNavButton, BackupsNavButton, LanguagesNavButton,
            PhoneCorrectionsNavButton
        };

        DashboardTilesGrid.Children.Clear();
        DashboardTilesGrid.RowDefinitions.Clear();
        var visibleTiles = tiles.Where(tile => tile.IsVisible).ToArray();
        var rowCount = (visibleTiles.Length + 1) / 2;
        for (var row = 0; row < rowCount; row++)
            DashboardTilesGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (var index = 0; index < visibleTiles.Length; index++)
        {
            var tile = visibleTiles[index];
            Grid.SetRow(tile, index / 2);
            Grid.SetColumn(tile, index % 2);
            tile.HeightRequest = 88;
            tile.MinimumHeightRequest = 88;
            tile.HorizontalOptions = LayoutOptions.Fill;
            tile.VerticalOptions = LayoutOptions.Fill;
            tile.CornerRadius = 18;
            tile.Padding = new Thickness(8, 8);
            tile.FontSize = 13;
            DashboardTilesGrid.Children.Add(tile);
        }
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
            WelcomeLabel.Text = $"{MobileLocalization.Get("welcome")} {GetReadableDisplayName(profile)}";
            ContextLabel.Text = BuildReadableContext(profile, MobileLocalization.Get(profile.Role));

            var isResident = string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase);
            var isAdmin = string.Equals(profile.Role, "admin", StringComparison.OrdinalIgnoreCase);
            var isSuperAdmin = string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase);
            var canReadNotifications = isResident
                ? profile.Permissions.Contains("notification.self.read", StringComparer.OrdinalIgnoreCase)
                : isAdmin && profile.Permissions.Contains("notification.dispatch", StringComparer.OrdinalIgnoreCase);
            var canManagePolls = isAdmin && profile.Permissions.Contains("polls.manage", StringComparer.OrdinalIgnoreCase);

            DashboardNavigation.IsVisible = true;
            SettingsNavButton.IsVisible = true;
            PlatformOverviewNavButton.IsVisible = isSuperAdmin;
            PlatformSubscriptionsNavButton.IsVisible = isSuperAdmin;
            NotificationsNavButton.IsVisible = canReadNotifications;
            WalletNavButton.IsVisible = isResident || isAdmin;
            MaintenanceNavButton.IsVisible = isResident || isAdmin;
            PollsNavButton.IsVisible = isResident || canManagePolls;
            AnnouncementsNavButton.IsVisible = isResident || (isAdmin &&
                profile.Permissions.Any(permission => string.Equals(permission, "notification.dispatch", StringComparison.OrdinalIgnoreCase)));
            FinanceNavButton.IsVisible = isAdmin &&
                (profile.Permissions.Contains("expense.read", StringComparer.OrdinalIgnoreCase) ||
                 profile.Permissions.Contains("revenue.read", StringComparer.OrdinalIgnoreCase));
            QrNavButton.IsVisible = isResident || (isAdmin &&
                profile.Permissions.Any(permission => string.Equals(permission, "residents.manage", StringComparison.OrdinalIgnoreCase)));
            ResidentHomeSummaryNavButton.IsVisible = isResident;
            BuildingManagementNavButton.IsVisible = isAdmin && profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase);
            ResidentsNavButton.IsVisible = BuildingManagementNavButton.IsVisible;
            CamerasNavButton.IsVisible = isAdmin && profile.Permissions.Contains("dvrs.manage", StringComparer.OrdinalIgnoreCase);
            ReportsNavButton.IsVisible = isAdmin && profile.Permissions.Contains("reports.view", StringComparer.OrdinalIgnoreCase);
            PlatformAccountsNavButton.IsVisible = isSuperAdmin;
            PlatformBuildingsNavButton.IsVisible = isSuperAdmin;
            PlatformDemosNavButton.IsVisible = isSuperAdmin;
            BackupsNavButton.IsVisible = isSuperAdmin && profile.Permissions.Contains("backup.view", StringComparer.OrdinalIgnoreCase);
            LanguagesNavButton.IsVisible = isSuperAdmin && profile.Permissions.Contains("settings.manage.global", StringComparer.OrdinalIgnoreCase);
            PhoneCorrectionsNavButton.IsVisible = isResident || ((isAdmin || isSuperAdmin) && profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase));
            ArrangeDashboardTiles();

            // Keep the home screen as a lightweight launchpad; feature pages load their own live data.
            SuperAdminPanel.IsVisible = false;
            NotificationsTitle.IsVisible = false;
            UnreadLabel.IsVisible = false;
            NotificationsView.IsVisible = false;
            ResidentRequestPanel.IsVisible = false;
            AdminAnnouncementPanel.IsVisible = false;
            WalletPanel.IsVisible = false;
            PollPanel.IsVisible = false;
            MaintenanceTitle.IsVisible = false;
            MaintenanceView.IsVisible = false;
        }
        catch (HttpRequestException ex) when (ex.StatusCode is null)
        {
            var cachedProfile = await LoadCachedAsync<MobileMeResponse>("profile", "active");
            if (cachedProfile is not null)
                await LoadOfflineSnapshotAsync(cachedProfile);
            else
                WelcomeLabel.Text = MobileLocalization.Get("connectionUnavailable");
        }
        catch (HttpRequestException ex) when (ex.StatusCode is not null)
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
        var parts = new List<string> { string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase) ? GetReadableDisplayName(profile) : roleLabel };
        if (IsReadableLabel(profile.BuildingName))
            parts.Add(profile.BuildingName!.Trim());
        else if (!string.IsNullOrWhiteSpace(profile.BuildingNumber))
        {
            var buildingPrefix = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar"
                ? "\u0645\u0628\u0646\u0649"
                : "Building";
            parts.Add($"{buildingPrefix} {profile.BuildingNumber.Trim()}");
        }

        var apartment = IsReadableLabel(profile.ApartmentLabel)
            ? profile.ApartmentLabel!.Trim()
            : profile.ApartmentNumber?.ToString(CultureInfo.CurrentCulture);
        if (!string.IsNullOrWhiteSpace(apartment))
        {
            var apartmentPrefix = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar"
                ? "\u0634\u0642\u0629"
                : "Apt.";
            parts.Add($"{apartmentPrefix} {apartment}");
        }

        if (IsReadableLabel(profile.FloorLabel))
        {
            var floorPrefix = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar"
                ? "\u0627\u0644\u062f\u0648\u0631"
                : "Floor";
            parts.Add($"{floorPrefix} {profile.FloorLabel!.Trim()}");
        }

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

    private async Task LoadOfflineSnapshotAsync(MobileMeResponse profile)
    {
        CamerasNavButton.IsVisible = false;
        BackupsNavButton.IsVisible = false;
        LanguagesNavButton.IsVisible = false;
        PhoneCorrectionsNavButton.IsVisible = false;
        ReportsNavButton.IsVisible = false;
        var scope = GetCacheScope(profile);
        var isResident = string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase);
        var isAdmin = string.Equals(profile.Role, "admin", StringComparison.OrdinalIgnoreCase);
        var canManagePolls = isAdmin && profile.Permissions.Contains("polls.manage", StringComparer.OrdinalIgnoreCase);
        NotificationsNavButton.IsVisible = true;
        WalletNavButton.IsVisible = isResident || isAdmin;
        MaintenanceNavButton.IsVisible = true;
        PollsNavButton.IsVisible = isResident || canManagePolls;
        ArrangeDashboardTiles();
        WelcomeLabel.Text = $"{MobileLocalization.Get("welcome")} {GetReadableDisplayName(profile)}";
        var roleLabel = MobileLocalization.Get(profile.Role);
        ContextLabel.Text = BuildReadableContext(profile, roleLabel, offline: true);
        if (string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase))
        {
            DashboardNavigation.IsVisible = true;
            PlatformOverviewNavButton.IsVisible = true;
            PlatformSubscriptionsNavButton.IsVisible = true;
            NotificationsNavButton.IsVisible = false;
            WalletNavButton.IsVisible = false;
            MaintenanceNavButton.IsVisible = false;
            PollsNavButton.IsVisible = false;
            SuperAdminPanel.IsVisible = true;
            NotificationsView.IsVisible = false;
            UnreadLabel.IsVisible = false;
            MaintenanceTitle.IsVisible = false;
            MaintenanceView.IsVisible = false;
            WalletPanel.IsVisible = false;
            var overview = await LoadCachedAsync<MobileSuperAdminOverviewResponse>("superadmin-overview", scope);
            if (overview is not null)
            {
                TotalTenantsLabel.Text = overview.TotalTenants.ToString(CultureInfo.InvariantCulture);
                ActiveTenantsLabel.Text = overview.ActiveTenants.ToString(CultureInfo.InvariantCulture);
                DemoTenantsLabel.Text = overview.DemoTenants.ToString(CultureInfo.InvariantCulture);
                TotalSubscriptionsLabel.Text = overview.TotalSubscriptions.ToString(CultureInfo.InvariantCulture);
                ActiveSubscriptionsLabel.Text = overview.ActiveSubscriptions.ToString(CultureInfo.InvariantCulture);
                TrialSubscriptionsLabel.Text = overview.TrialSubscriptions.ToString(CultureInfo.InvariantCulture);
            }
            var cachedSubscriptions = await LoadCachedAsync<MobileSuperAdminSubscriptionsResponse>("superadmin-subscriptions", scope);
            if (cachedSubscriptions is not null)
                SuperAdminSubscriptionsView.ItemsSource = cachedSubscriptions.Items;
            ArrangeDashboardTiles();
            return;
        }
        DashboardNavigation.IsVisible = true;
        PlatformOverviewNavButton.IsVisible = false;
        PlatformSubscriptionsNavButton.IsVisible = false;
        SuperAdminPanel.IsVisible = false;
        NotificationsView.IsVisible = true;
        NotificationsTitle.Text = MobileLocalization.Get("notifications");
        UnreadLabel.IsVisible = true;
        UnreadLabel.Text = MobileLocalization.Get("offlineReadOnly");
        MaintenanceTitle.IsVisible = !string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase);
        MaintenanceView.IsVisible = !string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase);
        WalletPanel.IsVisible = isResident || isAdmin;
        ResidentDepositPanel.IsVisible = false;
        AdminDepositPanel.IsVisible = isAdmin;
        PendingDepositsView.IsVisible = false;
        PendingDepositsTitle.IsVisible = false;
        DepositHistoryView.IsVisible = isAdmin;
        ResidentRequestPanel.IsVisible = false;
        AdminAnnouncementPanel.IsVisible = false;
        AdminPollPanel.IsVisible = false;
        PollPanel.IsVisible = isResident || canManagePolls;
        DepositHistoryTitle.Text = MobileLocalization.Get("depositHistory");
        ArrangeDashboardTiles();

        _notifications.Clear();
        var notifications = await LoadCachedAsync<MobileNotificationsPageResponse>("notifications", scope);
        if (notifications is not null)
            foreach (var item in notifications.Items) _notifications.Add(new MobileNotificationItem(item, false));

        _maintenance.Clear();
        var maintenance = await LoadCachedAsync<MobileMaintenancePageResponse>("maintenance", scope);
        if (maintenance is not null)
            foreach (var item in maintenance.Items) _maintenance.Add(new MobileMaintenanceItem(item, false));

        _polls.Clear();
        var polls = await LoadCachedAsync<MobilePollsResponse>("polls", scope);
        if (polls is not null && PollPanel.IsVisible)
            foreach (var item in polls.Items) _polls.Add(new MobilePollItem(item, false, false));

        _pendingDeposits.Clear();
        _depositHistory.Clear();
        if (isAdmin)
        {
            var history = await LoadCachedAsync<MobileDepositHistoryResponse>("deposit-history", scope);
            if (history is not null)
                foreach (var item in history.Items) _depositHistory.Add(new MobileDepositHistoryItem(item, false));
            var adminWallet = await LoadCachedAsync<MobileAdminWalletResponse>("admin-wallet", scope);
            WalletSummaryLabel.Text = adminWallet is null ? MobileLocalization.Get("walletUnavailable") :
                $"{adminWallet.Period} â€¢ {MobileLocalization.Get("totalWallet")}: {adminWallet.TotalWallet:N2} â€¢ {MobileLocalization.Get("collected")}: {adminWallet.Collected:N2} â€¢ {MobileLocalization.Get("expenses")}: {adminWallet.Expenses:N2} â€¢ {MobileLocalization.Get("pendingDeposits")}: {adminWallet.PendingDeposits}";
        }
        else if (isResident)
        {
            var residentWallet = await LoadCachedAsync<MobileResidentWalletResponse>("resident-wallet", scope);
            WalletSummaryLabel.Text = residentWallet is null ? MobileLocalization.Get("walletUnavailable") :
                $"{MobileLocalization.Get("balance")}: {residentWallet.Balance:N2} â€¢ {MobileLocalization.Get("pendingDeposits")}: {residentWallet.PendingDeposits.Count} â€¢ {MobileLocalization.Get("transactions")}: {residentWallet.Transactions.Count}";
        }
    }
    private async void OnPublishAnnouncementClicked(object sender, EventArgs e)
    {
        var title = AnnouncementTitleEntry.Text?.Trim() ?? "";
        var body = AnnouncementBodyEditor.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(body))
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("announcementRequired"), "OK");
            return;
        }
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var result = await _api.CreateAnnouncementAsync(access, new MobileAnnouncementCreateRequest(title, body));
            if (result is null) throw new InvalidOperationException();
            AnnouncementTitleEntry.Text = "";
            AnnouncementBodyEditor.Text = "";
            await DisplayAlertAsync(MobileLocalization.Get("announcementPublished"),
                string.Format(CultureInfo.CurrentCulture, MobileLocalization.Get("announcementRecipients"), result.RecipientCount), "OK");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("announcementFailed"), "OK");
        }
    }

    private async void OnSubmitMaintenanceClicked(object sender, EventArgs e)
    {
        var title = MaintenanceRequestTitleEntry.Text?.Trim() ?? "";
        var description = MaintenanceRequestDescriptionEditor.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("requestTitle"), "OK");
            return;
        }
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var created = await _api.CreateMaintenanceRequestAsync(
                access, new MobileMaintenanceCreateRequest(title, description, null));
            if (created is null) throw new InvalidOperationException();
            MaintenanceRequestTitleEntry.Text = "";
            MaintenanceRequestDescriptionEditor.Text = "";
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("requestSubmitted"), "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("requestFailed"), "OK");
        }
    }

    private async void OnMaintenanceStatusClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string status, BindingContext: MobileMaintenanceItem item }) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            await _api.UpdateMaintenanceStatusAsync(access, item.Id, status);
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("loadError"), "OK");
        }
    }
    private async void OnSubmitDepositClicked(object sender, EventArgs e)
    {
        var rawAmount = DepositAmountEntry.Text?.Trim() ?? "";
        if (!decimal.TryParse(rawAmount, NumberStyles.Number, CultureInfo.CurrentCulture, out var amount) &&
            !decimal.TryParse(rawAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out amount))
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("invalidDepositAmount"), "OK");
            return;
        }
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var result = await _api.CreateDepositAsync(access,
                new MobileDepositCreateRequest(amount, DepositNoteEntry.Text?.Trim(), "",
                    Guid.NewGuid().ToString("D")));
            if (result is null) throw new InvalidOperationException();
            DepositAmountEntry.Text = "";
            DepositNoteEntry.Text = "";
            var receiptUploaded = true;
            if (_selectedReceipt is not null)
            {
                try
                {
                    await using var receiptStream = await _selectedReceipt.OpenReadAsync();
                    receiptUploaded = await _api.UploadDepositReceiptAsync(access, result.Id,
                        receiptStream, _selectedReceipt.FileName);
                }
                catch (Exception)
                {
                    receiptUploaded = false;
                }
                _selectedReceipt = null;
                SelectedReceiptLabel.Text = "";
            }
            var confirmation = $"{MobileLocalization.Get("depositSubmitted")} {result.Amount:N2} {result.CurrencyCode}";
            if (!receiptUploaded) confirmation += $"\n{MobileLocalization.Get("receiptUploadFailed")}";
            await DisplayAlertAsync("BuildingManagement", confirmation, "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("depositFailed"), "OK");
        }
    }

    private async void OnIssueInvoiceClicked(object sender, EventArgs e)
    {
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var invoice = await _api.IssueInvoiceAsync(access, "");
            if (invoice is null) throw new InvalidOperationException();
            var pdfBytes = await _api.DownloadInvoicePdfAsync(access, invoice.Month);
            if (pdfBytes is null || pdfBytes.Length == 0) throw new InvalidOperationException();
            var pdfPath = Path.Combine(FileSystem.CacheDirectory, $"invoice-{invoice.InvoiceNumber}.pdf");
            await File.WriteAllBytesAsync(pdfPath, pdfBytes);
            await PresentDownloadedFileAsync(pdfPath, MobileLocalization.Get("invoiceIssued"), "application/pdf");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("invoiceUnavailable"), "OK");
        }
    }

    private async void OnChooseReceiptClicked(object sender, EventArgs e)
    {
        try
        {
            _selectedReceipt = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = MobileLocalization.Get("chooseReceipt"),
                FileTypes = FilePickerFileType.Images
            });
            SelectedReceiptLabel.Text = _selectedReceipt?.FileName ?? "";
        }
        catch (Exception)
        {
            _selectedReceipt = null;
            SelectedReceiptLabel.Text = "";
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("receiptPickFailed"), "OK");
        }
    }

    private async void OnViewReceiptClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string id }) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var receipt = await _api.DownloadDepositReceiptAsync(access, id);
            if (receipt is null || receipt.Bytes.Length == 0) throw new InvalidOperationException();
            var extension = receipt.ContentType switch
            {
                "image/png" => ".png",
                "image/gif" => ".gif",
                "image/webp" => ".webp",
                _ => ".jpg"
            };
            var path = Path.Combine(FileSystem.CacheDirectory, $"receipt-{id}{extension}");
            await File.WriteAllBytesAsync(path, receipt.Bytes);
            await PresentDownloadedFileAsync(path, MobileLocalization.Get("receipt"), receipt.ContentType);
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("receiptUnavailable"), "OK");
        }
    }

    private async Task PresentDownloadedFileAsync(string path, string title, string contentType)
    {
        var openLabel = MobileLocalization.Get("openFile");
        var shareLabel = MobileLocalization.Get("shareFile");
        var choice = await DisplayActionSheetAsync(MobileLocalization.Get("fileActionTitle"),
            MobileLocalization.Get("no"), null, openLabel, shareLabel);

        if (choice == openLabel)
        {
            await Launcher.Default.OpenAsync(new OpenFileRequest(title, new ReadOnlyFile(path)));
            return;
        }

        if (choice == shareLabel)
        {
            await Share.Default.RequestAsync(new ShareFileRequest(title, new ShareFile(path, contentType)));
        }
    }
    private async void OnVoteClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MobilePollOptionItem option }) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            await _api.VoteAsync(access, option.PollId, option.Id);
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("voteRecorded"), "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("voteFailed"), "OK");
        }
    }

    private async void OnCreatePollClicked(object sender, EventArgs e)
    {
        var question = PollQuestionEntry.Text?.Trim() ?? "";
        var options = (PollOptionsEntry.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (string.IsNullOrWhiteSpace(question) || options.Length < 2)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("pollRequired"), "OK");
            return;
        }
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var created = await _api.CreatePollAsync(access,
                new MobilePollCreateRequest(question, null, options, PollDeadlineEntry.Text?.Trim()));
            if (created is null) throw new InvalidOperationException();
            PollQuestionEntry.Text = "";
            PollOptionsEntry.Text = "";
            PollDeadlineEntry.Text = "";
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("pollCreated"), "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("pollCreateFailed"), "OK");
        }
    }

    private async void OnClosePollClicked(object sender, EventArgs e) => await SetPollClosedFromUiAsync(sender, true);

    private async void OnReopenPollClicked(object sender, EventArgs e) => await SetPollClosedFromUiAsync(sender, false);

    private async Task SetPollClosedFromUiAsync(object sender, bool closed)
    {
        if (sender is not Button { CommandParameter: string id }) return;
        var action = MobileLocalization.Get(closed ? "closePoll" : "reopenPoll");
        var confirmed = await DisplayAlertAsync(action, MobileLocalization.Get(closed ? "closePollPrompt" : "reopenPollPrompt"),
            MobileLocalization.Get("yes"), MobileLocalization.Get("no"));
        if (!confirmed) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var updated = await _api.SetPollClosedAsync(access, id, closed);
            if (!updated) throw new InvalidOperationException();
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get(closed ? "pollClosed" : "pollReopened"), "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("pollStatusFailed"), "OK");
        }
    }

    private async void OnCancelDepositClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string id }) return;
        var reason = await DisplayPromptAsync(MobileLocalization.Get("cancelDeposit"),
            MobileLocalization.Get("cancelDepositReasonPrompt"), MobileLocalization.Get("yes"),
            MobileLocalization.Get("no"), maxLength: 500, placeholder: MobileLocalization.Get("cancelDepositReason"));
        if (string.IsNullOrWhiteSpace(reason)) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var cancelled = await _api.CancelDepositAsync(access, id, reason.Trim());
            if (!cancelled) throw new InvalidOperationException();
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("depositCancelled"), "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("depositCancelFailed"), "OK");
        }
    }
    private async void OnReverseDepositClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string id }) return;
        var reason = await DisplayPromptAsync(MobileLocalization.Get("reverseDeposit"),
            MobileLocalization.Get("reverseDepositReasonPrompt"), MobileLocalization.Get("yes"),
            MobileLocalization.Get("no"), maxLength: 500, placeholder: MobileLocalization.Get("reverseDepositReason"));
        if (string.IsNullOrWhiteSpace(reason)) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var result = await _api.ReverseDepositAsync(access, id, reason.Trim());
            if (result is null) throw new InvalidOperationException();
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("depositReversed"), "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("depositReverseFailed"), "OK");
        }
    }
    private async void OnConfirmDepositClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string id }) return;
        var confirmed = await DisplayAlertAsync(MobileLocalization.Get("confirmDeposit"),
            MobileLocalization.Get("confirmDepositPrompt"), MobileLocalization.Get("yes"), MobileLocalization.Get("no"));
        if (!confirmed) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            var result = await _api.ConfirmDepositAsync(access, id);
            if (result is null) throw new InvalidOperationException();
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("depositConfirmed"), "OK");
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("depositConfirmFailed"), "OK");
        }
    }

    private async void OnRefreshClicked(object sender, EventArgs e) => await LoadAsync();

    private async void OnMarkReadClicked(object sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: string id }) return;
        try
        {
            var access = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(access)) return;
            await _api.MarkNotificationReadAsync(access, id);
            await LoadAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("readError"), "OK");
        }
    }

    private async void OnLogoutClicked(object sender, EventArgs e)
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
}

public sealed class MobileNotificationItem
{
    private readonly MobileNotificationDto _item;
    public MobileNotificationItem(MobileNotificationDto item, bool canMarkRead) { _item = item; CanMarkRead = canMarkRead && !item.IsRead; }
    public string Id => _item.Id;
    public string Title => _item.Title;
    public string Body => _item.Body;
    public string Type => _item.Type;
    public DateTimeOffset CreatedAtUtc => _item.CreatedAtUtc;
    public bool CanMarkRead { get; }
}
public sealed class MobilePendingDepositItem
{
    private readonly MobilePendingDepositDto _item;
    public MobilePendingDepositItem(MobilePendingDepositDto item, bool canConfirm, bool canCancel) { _item = item; CanConfirm = canConfirm; CanCancel = canCancel; }
    public string Id => _item.Id;
    public string Note => _item.Note;
    public bool HasReceipt => _item.HasReceipt;
    public bool CanConfirm { get; }
    public bool CanCancel { get; }
    public string Summary => $"Apt {_item.ApartmentNumber} â€¢ {_item.Amount:N2} {_item.CurrencyCode} â€¢ {_item.Month}";
}

public sealed class MobileDepositHistoryItem
{
    private readonly MobileDepositHistoryDto _item;
    public MobileDepositHistoryItem(MobileDepositHistoryDto item, bool canReverse)
    {
        _item = item;
        CanReverse = canReverse && string.Equals(item.Status, "confirmed", StringComparison.OrdinalIgnoreCase);
    }
    public string Id => _item.Id;
    public string Note => string.IsNullOrWhiteSpace(_item.Note) ? _item.SubmittedAtUtc.ToLocalTime().ToString("g") : _item.Note;
    public bool CanReverse { get; }
    public string Summary => $"#{_item.Reference} â€¢ {_item.Amount:N2} â€¢ {_item.Status} â€¢ {_item.Month}";
}
public sealed class MobilePollItem
{
    public MobilePollItem(MobilePollDto poll, bool resident, bool showAdminActions = false)
    {
        Id = poll.Id;
        Question = poll.Question;
        Description = poll.Description;
        Summary = $"{poll.TotalVotes} votes â€¢ {(poll.Closed ? "Closed" : poll.HasVoted ? "Voted" : "Open")}";
        Closed = poll.Closed;
        ShowAdminActions = showAdminActions;
        Options = new ObservableCollection<MobilePollOptionItem>(poll.Options.Select(option =>
            new MobilePollOptionItem(poll.Id, option, resident && !poll.HasVoted && !poll.Closed)));
    }
    public string Id { get; }
    public string Question { get; }
    public string Description { get; }
    public bool Closed { get; }
    public bool ShowAdminActions { get; }
    public bool ShowCloseAction => ShowAdminActions && !Closed;
    public bool ShowReopenAction => ShowAdminActions && Closed;
    public string Summary { get; }
    public ObservableCollection<MobilePollOptionItem> Options { get; }
}

public sealed class MobilePollOptionItem
{
    public MobilePollOptionItem(string pollId, MobilePollOptionDto option, bool canVote)
    {
        PollId = pollId;
        Id = option.Id;
        Summary = $"{option.Text} â€¢ {option.VoteCount}";
        CanVote = canVote;
    }
    public string PollId { get; }
    public string Id { get; }
    public string Summary { get; }
    public bool CanVote { get; }
}

public sealed class MobileMaintenanceItem
{
    private readonly MobileMaintenanceDto _item;
    public MobileMaintenanceItem(MobileMaintenanceDto item, bool showAdminActions = false) { _item = item; ShowAdminActions = showAdminActions; }
    public string Id => _item.Id;
    public bool ShowAdminActions { get; }
    public string Title => _item.Title;
    public string Description => _item.Description;
    public string Date => _item.Date;
    public string Status => MobileLocalization.Get("status_" + _item.Status);
}
