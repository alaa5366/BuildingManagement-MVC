using System.Collections.ObjectModel;
using System.Globalization;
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
                CreateTenantButton.IsVisible = false;
                SummaryLabel.Text = "هذه الصفحة لمسؤول المنصة فقط.";
                Rows.Clear();
                return;
            }

            CreateTenantButton.IsVisible = true;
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

    private async void OnCreateTenantClicked(object? sender, EventArgs e)
    {
        try
        {
            var options = await _api.GetTenantProvisionOptionsAsync(_token);
            if (options is null || options.Plans.Count == 0 || options.Owners.Count == 0)
            {
                await DisplayAlertAsync("إضافة عميل", "يلزم وجود خطة نشطة وحساب مالك مؤهل برقم هاتف وPIN صالح.", "حسناً");
                return;
            }

            var tenantKey = await DisplayPromptAsync("إضافة عميل", "رمز العميل (A-Z / 0-9 / -):",
                "التالي", "إلغاء", maxLength: 64);
            if (string.IsNullOrWhiteSpace(tenantKey)) return;
            var tenantName = await DisplayPromptAsync("اسم العميل", "الاسم الظاهر:",
                "التالي", "إلغاء", maxLength: 160);
            if (string.IsNullOrWhiteSpace(tenantName)) return;

            var owner = await ChooseAsync(options.Owners
                .Select(item => ($"{item.Name} • {item.Phone}", item.AccountId.ToString("D"))).ToList(),
                "اختر مالك العميل");
            if (owner is null) return;

            var plan = await ChooseAsync(options.Plans
                .Select(item => ($"{item.Name} • {item.MonthlyPrice:0.##} {item.CurrencyCode}/شهر", item.PlanId.ToString("D"))).ToList(),
                "اختر الخطة");
            if (plan is null) return;

            var startTrial = await DisplayAlertAsync("فترة تجريبية",
                "هل تريد بدء فترة تجريبية لهذا العميل؟", "نعم", "بدون تجربة");
            DateTime? trialEndDateUtc = null;
            var trialDays = 0;
            if (startTrial)
            {
                var defaultEnd = DateTime.UtcNow.Date.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var dateText = await DisplayPromptAsync("نهاية الفترة التجريبية",
                    "أدخل تاريخ الانتهاء بصيغة yyyy-MM-dd:", "التالي", "إلغاء",
                    initialValue: defaultEnd, maxLength: 10);
                if (string.IsNullOrWhiteSpace(dateText)) return;
                if (!DateTime.TryParseExact(dateText.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsedEnd) ||
                    parsedEnd.Date <= DateTime.UtcNow.Date ||
                    parsedEnd.Date > DateTime.UtcNow.Date.AddDays(3650))
                {
                    await DisplayAlertAsync("تاريخ غير صالح", "اختر تاريخاً مستقبلياً خلال 10 سنوات.", "حسناً");
                    return;
                }
                trialEndDateUtc = DateTime.SpecifyKind(parsedEnd.Date, DateTimeKind.Utc);
                trialDays = Math.Max(1, (int)(parsedEnd.Date - DateTime.UtcNow.Date).TotalDays);
            }

            var buildingIds = new List<string>();
            if (options.Buildings.Count > 0 &&
                await DisplayAlertAsync("ربط العمارات", "هل تريد ربط عمارة موجودة بالعميل الآن؟", "نعم", "لاحقاً"))
            {
                var remaining = options.Buildings.ToList();
                while (remaining.Count > 0)
                {
                    var building = await ChooseAsync(remaining
                        .Select(item => ($"{item.BuildingNumber} • {item.Name}", item.Id)).ToList(),
                        "اختر عمارة للربط");
                    if (building is null) break;
                    buildingIds.Add(building.Value.Id);
                    remaining.RemoveAll(item => item.Id == building.Value.Id);
                    if (remaining.Count == 0 ||
                        !await DisplayAlertAsync("ربط عمارة أخرى", "هل تريد إضافة عمارة أخرى؟", "نعم", "انتهاء"))
                        break;
                }
            }

            var summary = $"العميل: {tenantName.Trim()}\nالرمز: {tenantKey.Trim().ToUpperInvariant()}\nالخطة: {plan.Value.Name}\nالمالك: {owner.Value.Name}\nالتجربة: {(startTrial ? trialEndDateUtc!.Value.ToString("yyyy-MM-dd") : "بدون تجربة")}\nالعمارات المرتبطة: {buildingIds.Count}";
            if (!await DisplayAlertAsync("مراجعة قبل الإنشاء", summary, "إنشاء العميل", "مراجعة لاحقاً"))
                return;

            var request = new MobileTenantProvisionRequest(
                tenantKey.Trim(), tenantName.Trim(), Guid.Parse(owner.Value.Id), Guid.Parse(plan.Value.Id),
                startTrial, trialDays, trialEndDateUtc, buildingIds);
            var created = await _api.ProvisionTenantAsync(_token, request);
            if (created is null)
            {
                await DisplayAlertAsync("إضافة عميل", "انتهت الجلسة أو تعذر إتمام الإنشاء.", "حسناً");
                return;
            }

            await DisplayAlertAsync("تم إنشاء العميل",
                $"تم إنشاء {tenantName.Trim()} بنجاح. يمكنك متابعة الاشتراك وإدارة العميل من قائمة المنصة.",
                "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Tenant provisioning UI failed: {ex}");
            await DisplayAlertAsync("إضافة عميل", "تعذر إنشاء العميل. تحقق من الرمز والمالك والخطة والحدود المسموحة.", "حسناً");
        }
    }

    private async Task<(string Name, string Id)?> ChooseAsync(
        List<(string Name, string Id)> options, string title)
    {
        if (options.Count == 0) return null;
        var labels = options.Select(item => item.Name).ToArray();
        var selected = await DisplayActionSheetAsync(title, "إلغاء", null, labels);
        if (string.IsNullOrWhiteSpace(selected) || selected == "إلغاء") return null;
        var index = Array.IndexOf(labels, selected);
        return index >= 0 ? options[index] : null;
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
