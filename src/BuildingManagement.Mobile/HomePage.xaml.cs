using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile;

public partial class HomePage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly ObservableCollection<MobileNotificationDto> _notifications = [];
    private readonly ObservableCollection<MobileMaintenanceItem> _maintenance = [];
    private readonly ObservableCollection<MobilePendingDepositItem> _pendingDeposits = [];

    public HomePage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        NotificationsView.ItemsSource = _notifications;
        MaintenanceView.ItemsSource = _maintenance;
        PendingDepositsView.ItemsSource = _pendingDeposits;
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
        RequestPanelTitle.Text = MobileLocalization.Get("newMaintenanceRequest");
        MaintenanceRequestTitleEntry.Placeholder = MobileLocalization.Get("requestTitle");
        MaintenanceRequestDescriptionEditor.Placeholder = MobileLocalization.Get("requestDescription");
        SubmitMaintenanceButton.Text = MobileLocalization.Get("submitRequest");
        RefreshButton.Text = MobileLocalization.Get("refresh");
        LogoutButton.Text = MobileLocalization.Get("signOut");
        EmptyNotificationsLabel.Text = MobileLocalization.Get("noNotifications");
        EmptyMaintenanceLabel.Text = MobileLocalization.Get("noMaintenance");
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

            WelcomeLabel.Text = $"{MobileLocalization.Get("welcome")} {profile.DisplayName}";
            var roleLabel = MobileLocalization.Get(profile.Role);
            ContextLabel.Text = $"{roleLabel}  •  {profile.BuildingId}  •  {profile.ApartmentId}";

            if (string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                ContextLabel.Text = roleLabel;
                SuperAdminPanel.IsVisible = true;
                ResidentRequestPanel.IsVisible = false;
                AdminAnnouncementPanel.IsVisible = false;
                NotificationsView.IsVisible = false;
                NotificationsTitle.Text = MobileLocalization.Get("platformOverview");
                UnreadLabel.IsVisible = false;
                MaintenanceTitle.IsVisible = false;
                WalletPanel.IsVisible = false;
                MaintenanceView.IsVisible = false;
                var platformAccess = await MobileSessionStorage.GetAccessTokenAsync();
                if (string.IsNullOrWhiteSpace(platformAccess)) return;
                var overview = await _api.GetSuperAdminOverviewAsync(platformAccess);
                if (overview is null) throw new InvalidOperationException("The platform overview is unavailable.");
                TotalTenantsLabel.Text = overview.TotalTenants.ToString(CultureInfo.InvariantCulture);
                ActiveTenantsLabel.Text = overview.ActiveTenants.ToString(CultureInfo.InvariantCulture);
                DemoTenantsLabel.Text = overview.DemoTenants.ToString(CultureInfo.InvariantCulture);
                TotalSubscriptionsLabel.Text = overview.TotalSubscriptions.ToString(CultureInfo.InvariantCulture);
                ActiveSubscriptionsLabel.Text = overview.ActiveSubscriptions.ToString(CultureInfo.InvariantCulture);
                TrialSubscriptionsLabel.Text = overview.TrialSubscriptions.ToString(CultureInfo.InvariantCulture);
                return;
            }

            SuperAdminPanel.IsVisible = false;
            WalletPanel.IsVisible = true;
            ResidentDepositPanel.IsVisible = string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase);
            AdminDepositPanel.IsVisible = string.Equals(profile.Role, "admin", StringComparison.OrdinalIgnoreCase);
            ResidentRequestPanel.IsVisible = string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase);
            AdminAnnouncementPanel.IsVisible = string.Equals(profile.Role, "admin", StringComparison.OrdinalIgnoreCase) &&
                profile.Permissions.Contains("notification.dispatch", StringComparer.OrdinalIgnoreCase);
            NotificationsView.IsVisible = true;
            NotificationsTitle.Text = MobileLocalization.Get("notifications");
            UnreadLabel.IsVisible = true;
            MaintenanceTitle.IsVisible = true;
            MaintenanceView.IsVisible = true;            var currentAccess = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(currentAccess)) return;
            var notificationsPage = await _api.GetNotificationsAsync(currentAccess, 1, 30);
            if (notificationsPage is not null)
            {
                _notifications.Clear();
                foreach (var item in notificationsPage.Items) _notifications.Add(item);
                UnreadLabel.Text = $"{MobileLocalization.Get("unread")}: {notificationsPage.UnreadCount}  •  {MobileLocalization.Get("total")}: {notificationsPage.TotalItems}";
            }

            currentAccess = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(currentAccess)) return;
            try
            {
                if (string.Equals(profile.Role, "resident", StringComparison.OrdinalIgnoreCase))
                {
                    var wallet = await _api.GetResidentWalletAsync(currentAccess);
                    WalletSummaryLabel.Text = wallet is null ? MobileLocalization.Get("walletUnavailable") :
                        $"{MobileLocalization.Get("balance")}: {wallet.Balance:N2}  •  {MobileLocalization.Get("pendingDeposits")}: {wallet.PendingDeposits.Count}  •  {MobileLocalization.Get("transactions")}: {wallet.Transactions.Count}";
                }
                else if (string.Equals(profile.Role, "admin", StringComparison.OrdinalIgnoreCase))
                {
                    var wallet = await _api.GetAdminWalletAsync(currentAccess);
                    WalletSummaryLabel.Text = wallet is null ? MobileLocalization.Get("walletUnavailable") :
                        $"{wallet.Period}  •  {MobileLocalization.Get("totalWallet")}: {wallet.TotalWallet:N2}  •  {MobileLocalization.Get("collected")}: {wallet.Collected:N2}  •  {MobileLocalization.Get("expenses")}: {wallet.Expenses:N2}  •  {MobileLocalization.Get("pendingDeposits")}: {wallet.PendingDeposits}";
                    try
                    {
                        var pending = await _api.GetPendingDepositsAsync(currentAccess);
                        _pendingDeposits.Clear();
                        if (pending is not null)
                            foreach (var item in pending.Items)
                                _pendingDeposits.Add(new MobilePendingDepositItem(item));
                    }
                    catch (HttpRequestException)
                    {
                        _pendingDeposits.Clear(); // wallet summary remains available when deposit.read is not granted
                    }
                }
            }
            catch (HttpRequestException)
            {
                WalletSummaryLabel.Text = MobileLocalization.Get("walletUnavailable");
            }

            currentAccess = await MobileSessionStorage.GetAccessTokenAsync();
            if (string.IsNullOrWhiteSpace(currentAccess)) return;
            try
            {
                var maintenancePage = await _api.GetMaintenanceAsync(currentAccess, 1, 30);
                _maintenance.Clear();
                if (maintenancePage is not null)
                    foreach (var item in maintenancePage.Items) _maintenance.Add(new MobileMaintenanceItem(item, string.Equals(profile.Role, "admin", StringComparison.OrdinalIgnoreCase)));
            }
            catch (HttpRequestException)
            {
                // The API can deny maintenance details when the role has no maintenance permission.
                _maintenance.Clear();
            }
        }
        catch (HttpRequestException)
        {
            UnreadLabel.Text = MobileLocalization.Get("connectionUnavailable");
        }
        catch (Exception)
        {
            UnreadLabel.Text = MobileLocalization.Get("loadError");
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
            await DisplayAlertAsync("BuildingManagement",
                $"{MobileLocalization.Get("depositSubmitted")} {result.Amount:N2} {result.CurrencyCode}", "OK");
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
            var message = $"{invoice.InvoiceNumber}\n{invoice.Month}\n{MobileLocalization.Get("balance")}: {invoice.CurrentBalance:N2} {invoice.CurrencyCode}";
            await DisplayAlertAsync(MobileLocalization.Get("invoiceIssued"), message, "OK");
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("invoiceUnavailable"), "OK");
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
            if (!string.IsNullOrWhiteSpace(refresh)) await _api.LogoutAsync(refresh);
            await MobileSessionStorage.ClearAsync();
            await Navigation.PopToRootAsync();
        }
        catch (Exception)
        {
            await DisplayAlertAsync("BuildingManagement", MobileLocalization.Get("logoutError"), "OK");
        }
    }
}

public sealed class MobilePendingDepositItem
{
    private readonly MobilePendingDepositDto _item;
    public MobilePendingDepositItem(MobilePendingDepositDto item) => _item = item;
    public string Id => _item.Id;
    public string Note => _item.Note;
    public string Summary => $"Apt {_item.ApartmentNumber} • {_item.Amount:N2} {_item.CurrencyCode} • {_item.Month}";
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
