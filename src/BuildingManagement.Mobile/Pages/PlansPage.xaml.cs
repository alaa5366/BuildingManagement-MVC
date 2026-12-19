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
