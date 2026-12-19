using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PlansPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public PlansPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PlanRow> Rows { get; } = new();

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
            var plans = await Task.Run(() => _api.GetSaasPlansAsync(_token));
            Rows.Clear();
            if (plans is null)
            {
                SummaryLabel.Text = "تعذر تحميل الخطط.";
                return;
            }
            foreach (var plan in plans) Rows.Add(new PlanRow(plan));
            SummaryLabel.Text = $"إجمالي الخطط: {plans.Count} • النشطة: {plans.Count(plan => plan.IsActive)}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Plans load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الخطط.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnCreateClicked(object? sender, EventArgs e)
    {
        try
        {
            var code = await DisplayPromptAsync(MobileStrings.T("خطة جديدة"), MobileStrings.T("الكود (مثل GROWTH-V3)"));
            if (string.IsNullOrWhiteSpace(code)) return;
            var name = await DisplayPromptAsync(MobileStrings.T("خطة جديدة"), MobileStrings.T("الاسم"));
            if (string.IsNullOrWhiteSpace(name)) return;
            var currency = await DisplayPromptAsync(MobileStrings.T("خطة جديدة"), MobileStrings.T("العملة (مثل EGP)"),
                initialValue: "EGP");
            if (string.IsNullOrWhiteSpace(currency)) return;
            async Task<decimal?> Price(string label)
            {
                var text = await DisplayPromptAsync(MobileStrings.T("أسعار الخطة"), label, initialValue: "0",
                    keyboard: Keyboard.Numeric);
                if (text is null) return null;
                return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value >= 0
                    ? value
                    : (decimal?)null;
            }
            var monthly = await Price(MobileStrings.T("السعر الشهري"));
            var quarterly = await Price(MobileStrings.T("السعر الربع سنوي"));
            var semiAnnual = await Price(MobileStrings.T("السعر النصف سنوي"));
            var annual = await Price(MobileStrings.T("السعر السنوي"));
            if (monthly is null || quarterly is null || semiAnnual is null || annual is null) return;

            var maxBuildingsText = await DisplayPromptAsync(MobileStrings.T("حدود الخطة"),
                MobileStrings.T("حد العمارات (اتركه فارغاً بلا حد)"), keyboard: Keyboard.Numeric);
            var maxUsersText = await DisplayPromptAsync(MobileStrings.T("حدود الخطة"),
                MobileStrings.T("حد المستخدمين (اتركه فارغاً بلا حد)"), keyboard: Keyboard.Numeric);
            var sortText = await DisplayPromptAsync(MobileStrings.T("حدود الخطة"), MobileStrings.T("ترتيب الظهور"),
                initialValue: "0", keyboard: Keyboard.Numeric);
            int? maxBuildings = int.TryParse(maxBuildingsText, out var mb) ? mb : null;
            int? maxUsers = int.TryParse(maxUsersText, out var mu) ? mu : null;
            var sortOrder = int.TryParse(sortText, out var so) ? so : 0;

            var catalog = await Task.Run(() => _api.GetPlanFeatureCatalogAsync(_token));
            if (catalog is null)
            {
                await DisplayAlertAsync(MobileStrings.T("الخطط"), MobileStrings.T("تعذر تحميل دليل الميزات."), "OK");
                return;
            }
            var selected = new HashSet<string>(StringComparer.Ordinal);
            while (true)
            {
                var labels = catalog.Select(item => (selected.Contains(item.Key) ? "✓ " : "○ ") + item.Name).ToList();
                labels.Add(MobileStrings.T("حفظ الخطة"));
                var choice = await DisplayActionSheetAsync(MobileStrings.T("ميزات الخطة"), MobileStrings.T("إلغاء"), null, labels.ToArray());
                if (choice is null || choice == MobileStrings.T("إلغاء")) return;
                if (choice == MobileStrings.T("حفظ الخطة")) break;
                var index = labels.IndexOf(choice);
                if (index < 0 || index >= catalog.Count) continue;
                if (!selected.Remove(catalog[index].Key)) selected.Add(catalog[index].Key);
            }

            var created = await Task.Run(() => _api.CreateSaasPlanAsync(_token, new MobilePlanCreateRequest(
                code.Trim(), name.Trim(), currency.Trim().ToUpperInvariant(),
                monthly.Value, quarterly.Value, semiAnnual.Value, annual.Value,
                maxBuildings, maxUsers, sortOrder,
                catalog.Select(item => new MobilePlanFeatureSelection(item.Key, selected.Contains(item.Key), null)).ToList())));
            await DisplayAlertAsync(MobileStrings.T("الخطط"),
                created is null ? MobileStrings.T("تعذر إنشاء الخطة.") : MobileStrings.T("تم إنشاء الخطة."), "OK");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create plan failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الخطط"), MobileStrings.T("تعذر إنشاء الخطة."), "OK");
        }
    }

    private async void OnToggleClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PlanRow row }) return;
        var activate = !row.IsActive;
        if (!await DisplayAlertAsync(activate ? "تفعيل الخطة" : "إيقاف الخطة",
            activate
                ? "ستصبح الخطة متاحة لاشتراكات جديدة."
                : "لن تكون الخطة متاحة لاشتراكات جديدة؛ الاشتراكات الحالية لا تتأثر.",
            activate ? "تفعيل" : "إيقاف", "إلغاء")) return;
        try
        {
            await Task.Run(() => _api.ToggleSaasPlanAsync(_token, row.PlanId));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Toggle plan failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الخطط"), MobileStrings.T("تعذر تغيير حالة الخطة."), "حسناً");
        }
    }
}

/// <summary>One subscription plan.</summary>
public sealed class PlanRow
{
    public PlanRow(MobileSaasPlanDto plan)
    {
        PlanId = plan.PlanId;
        IsActive = plan.IsActive;
        Title = $"{plan.Name} ({plan.Code})";
        State = plan.IsActive ? "نشطة" : "متوقفة";
        StateColor = plan.IsActive ? "#067647" : "#B42318";
        static string N(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
        Prices = $"شهري: {N(plan.MonthlyPrice)} • ربع: {N(plan.QuarterlyPrice)} • نصف: {N(plan.SemiAnnualPrice)} • سنوي: {N(plan.AnnualPrice)} {plan.CurrencyCode}";
        Limits = $"اشتراكات: {plan.SubscriptionCount}"
            + (plan.MaxBuildings.HasValue ? $" • حد العمارات: {plan.MaxBuildings}" : "")
            + (plan.MaxUsers.HasValue ? $" • حد المستخدمين: {plan.MaxUsers}" : "")
            + $" • ميزات مفعّلة: {plan.EnabledFeatures.Count}";
        ToggleText = plan.IsActive ? "إيقاف الخطة" : "تفعيل الخطة";
    }

    public Guid PlanId { get; }
    public bool IsActive { get; }
    public string Title { get; }
    public string State { get; }
    public string StateColor { get; }
    public string Prices { get; }
    public string Limits { get; }
    public string ToggleText { get; }
}
