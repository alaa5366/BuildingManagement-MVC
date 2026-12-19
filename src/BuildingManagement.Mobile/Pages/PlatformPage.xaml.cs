using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PlatformPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public PlatformPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PlatformRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();
            var profile = await Task.Run(() => _api.GetMeAsync(_token));
            if (profile is null) throw new UnauthorizedAccessException();
            if (!string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                SummaryLabel.Text = "هذه الصفحة لمسؤول المنصة فقط.";
                Rows.Clear();
                return;
            }

            Rows.Clear();
            var overview = await Task.Run(() => _api.GetSuperAdminOverviewAsync(_token));
            if (overview is null)
            {
                SummaryLabel.Text = "تعذر تحميل مؤشرات المنصة.";
                return;
            }
            SummaryLabel.Text = "نظرة عامة على العملاء والاشتراكات";
            Rows.Add(PlatformRow.Section("مؤشرات المنصة"));
            Rows.Add(PlatformRow.Metric("إجمالي العملاء", overview.TotalTenants.ToString()));
            Rows.Add(PlatformRow.Metric("العملاء النشطون", overview.ActiveTenants.ToString()));
            Rows.Add(PlatformRow.Metric("العملاء التجريبيون", overview.DemoTenants.ToString()));
            Rows.Add(PlatformRow.Metric("الاشتراكات", overview.TotalSubscriptions.ToString()));
            Rows.Add(PlatformRow.Metric("الاشتراكات النشطة", overview.ActiveSubscriptions.ToString()));
            Rows.Add(PlatformRow.Metric("الاشتراكات التجريبية", overview.TrialSubscriptions.ToString()));

            var subscriptions = await Task.Run(() => _api.GetSuperAdminSubscriptionsAsync(_token));
            Rows.Add(PlatformRow.Section("اشتراكات العملاء"));
            if (subscriptions is null || subscriptions.Items.Count == 0)
            {
                Rows.Add(PlatformRow.Metric("لا توجد اشتراكات.", ""));
                return;
            }
            foreach (var item in subscriptions.Items)
                Rows.Add(new PlatformRow
                {
                    Title = item.TenantName,
                    Value = item.SubscriptionStatus,
                    Details = item.PlanName + " • " + item.BillingCycle + " • " + item.TenantStatus,
                    Meta = item.TenantKey + " • ينتهي: " + item.CurrentPeriodEndUtc.ToString("dd/MM/yyyy"),
                    TenantId = item.TenantId,
                    TenantStatus = item.TenantStatus,
                    CanManage = true,
                    StatusToggleText = string.Equals(item.TenantStatus, "Suspended", StringComparison.OrdinalIgnoreCase)
                        ? "تفعيل المستأجر" : "إيقاف المستأجر"
                });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Platform load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات المنصة.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnExtendClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PlatformRow { TenantId: { } tenantId } }) return;
        var daysText = await DisplayPromptAsync(MobileStrings.T("تمديد الاشتراك"), MobileStrings.T("عدد الأيام (1-3650)"),
            initialValue: "30", keyboard: Keyboard.Numeric);
        if (!int.TryParse(daysText, out var days) || days is < 1 or > 3650) return;
        var reason = await DisplayPromptAsync(MobileStrings.T("سبب التمديد"), MobileStrings.T("مطلوب 10 أحرف على الأقل"), maxLength: 500);
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 10)
        {
            await DisplayAlertAsync(MobileStrings.T("تمديد الاشتراك"), MobileStrings.T("اكتب سبباً من 10 أحرف على الأقل."), "حسناً");
            return;
        }
        try
        {
            await Task.Run(() => _api.ExtendTenantSubscriptionAsync(_token, tenantId,
                new MobileTenantExtendRequest(days, reason.Trim())));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Extend tenant failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تمديد الاشتراك"), MobileStrings.T("تعذر تمديد الاشتراك."), "حسناً");
        }
    }

    private async void OnTenantStatusClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PlatformRow { TenantId: { } tenantId } row }) return;
        var suspend = !string.Equals(row.TenantStatus, "Suspended", StringComparison.OrdinalIgnoreCase);
        var reason = await DisplayPromptAsync(suspend ? "إيقاف المستأجر" : "تفعيل المستأجر",
            "السبب (من 10 إلى 500 حرف)", maxLength: 500);
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 10)
        {
            await DisplayAlertAsync(MobileStrings.T("حالة المستأجر"), MobileStrings.T("اكتب سبباً من 10 أحرف على الأقل."), "حسناً");
            return;
        }
        try
        {
            await Task.Run(() => _api.SetTenantStatusAsync(_token, tenantId,
                new MobileTenantStatusRequest(suspend ? "Suspended" : "Active", reason.Trim())));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Tenant status failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("حالة المستأجر"), MobileStrings.T("تعذر تغيير حالة المستأجر."), "حسناً");
        }
    }
}

/// <summary>One line of the platform overview.</summary>
public sealed class PlatformRow
{
    public string Title { get; init; } = "";
    public string Value { get; init; } = "";
    public string Details { get; init; } = "";
    public string Meta { get; init; } = "";
    public Color TitleColor { get; init; } = Color.FromArgb("#12433C");
    public Guid? TenantId { get; init; }
    public string TenantStatus { get; init; } = "";
    public string StatusToggleText { get; init; } = "";
    public bool CanManage { get; init; }
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasMeta => !string.IsNullOrWhiteSpace(Meta);

    public static PlatformRow Section(string title) => new() { Title = title, TitleColor = Color.FromArgb("#176B5B") };
    public static PlatformRow Metric(string title, string value) => new() { Title = title, Value = value };
}
