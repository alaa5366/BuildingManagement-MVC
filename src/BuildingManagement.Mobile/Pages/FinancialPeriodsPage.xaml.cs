using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class FinancialPeriodsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public FinancialPeriodsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PeriodRow> Rows { get; } = new();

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

            var page = await Task.Run(() => _api.GetFinancialPeriodsAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل الفترات المالية.";
                return;
            }

            SummaryLabel.Text = $"الفترات المالية • عدد الفترات: {page.Periods.Count}";

            foreach (var period in page.Periods)
                Rows.Add(new PeriodRow(period));

            EmptyLabel.Text = "لا توجد فترات مالية مسجلة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Financial periods load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الفترات المالية.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PeriodRow row }) return;

        var reason = await DisplayPromptAsync("إغلاق الفترة", "سبب الإغلاق (اختياري)");
        if (reason is null) return; // User cancelled

        try
        {
            var success = await Task.Run(() =>
                _api.CloseFinancialPeriodAsync(_token, row.PeriodId, row.Month, reason?.Trim()));

            if (success)
            {
                await DisplayAlertAsync("إغلاق الفترة", "تم إغلاق الفترة المالية بنجاح.", "حسناً");
                await LoadAsync();
            }
            else
            {
                await DisplayAlertAsync("إغلاق الفترة", "تعذر إغلاق الفترة. تأكد من صلاحياتك كمسؤول.", "حسناً");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Close financial period failed: {ex}");
            await DisplayAlertAsync("إغلاق الفترة", "تعذر إغلاق الفترة المالية.", "حسناً");
        }
    }

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One financial period row.</summary>
public sealed class PeriodRow(MobileFinancialPeriodDto period)
{
    public string PeriodId => period.PeriodId;
    public string Month => period.Month;
    public string Status => period.Status;
    public string StatusColor => period.Status.Equals("closed", StringComparison.OrdinalIgnoreCase)
        ? "#B42318"
        : "#176B5B";
    public string TotalDeposits => period.TotalDeposits.ToString("N2", CultureInfo.InvariantCulture);
    public string TotalLedger => period.TotalLedger.ToString("N2", CultureInfo.InvariantCulture);
    public string OpenedAt => period.OpenedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string? ClosedAt => period.ClosedAt?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string ClosedAtLabel => ClosedAt is null
        ? "الحالة: مفتوحة"
        : $"مغلقة في: {ClosedAt}";
    public bool IsClosed => !string.IsNullOrEmpty(ClosedAt);
    public bool CanClose => !IsClosed;
}
