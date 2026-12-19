using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class ResidentHomePage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public ResidentHomePage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<SummaryRow> Rows { get; } = new();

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
            var summary = await Task.Run(() => _api.GetResidentHomeSummaryAsync(_token));
            Rows.Clear();
            if (summary is null)
            {
                SummaryLabel.Text = "تعذر تحميل ملخص الشقة. تحقق من اتصالك وصلاحية الحساب.";
                return;
            }
            SummaryLabel.Text = $"{summary.BuildingName} • شقة {summary.ApartmentLabel} • {summary.CurrentMonth}";

            static string N(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
            Rows.Add(SummaryRow.Metric("الرصيد", N(summary.Balance)));
            Rows.Add(SummaryRow.Metric("مدفوعات الشهر", N(summary.PaidThisMonth)));
            Rows.Add(SummaryRow.Metric("المطلوب شهرياً", N(summary.ExpectedMonthly)));
            Rows.Add(SummaryRow.Metric("نسبة السداد", summary.ProgressPercent + "%"));
            Rows.Add(SummaryRow.Metric("إشعارات غير مقروءة", summary.UnreadCount.ToString(CultureInfo.InvariantCulture)));
            Rows.Add(SummaryRow.Metric("استطلاعات نشطة", summary.ActivePollsCount.ToString(CultureInfo.InvariantCulture)));
            Rows.Add(SummaryRow.Metric("طلبات صيانة مفتوحة", summary.OpenMaintenanceCount.ToString(CultureInfo.InvariantCulture)));
            Rows.Add(SummaryRow.Metric("إجمالي المدفوعات", N(summary.TotalPaidAllTime)));
            Rows.Add(SummaryRow.Metric("المصروفات", N(summary.TotalExpenses)));
            Rows.Add(SummaryRow.Metric("الإيرادات", N(summary.TotalRevenue)));
            Rows.Add(SummaryRow.Metric("عدد الفترات المالية", summary.MonthsCount.ToString(CultureInfo.InvariantCulture)));
            if (summary.LastDepositAmount > 0)
                Rows.Add(SummaryRow.Metric("آخر دفعة", $"{N(summary.LastDepositAmount)} • {summary.LastDepositDate}"));

            Rows.Add(SummaryRow.Section("آخر الحركات المالية"));
            if (summary.RecentActivity.Count == 0)
                Rows.Add(SummaryRow.Metric("لا توجد حركات مالية حديثة.", ""));
            foreach (var item in summary.RecentActivity)
                Rows.Add(new SummaryRow
                {
                    Title = item.Type,
                    Details = item.Note + " • " + item.Status,
                    Meta = N(item.Amount) + " • " + item.CreatedAt
                });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Resident summary failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل ملخص الشقة.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();
}

/// <summary>One line of the resident summary.</summary>
public sealed class SummaryRow
{
    public string Title { get; init; } = "";
    public string Details { get; init; } = "";
    public string Meta { get; init; } = "";
    public Color TitleColor { get; init; } = Color.FromArgb("#12433C");
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasMeta => !string.IsNullOrWhiteSpace(Meta);

    public static SummaryRow Section(string title) => new() { Title = title, TitleColor = Color.FromArgb("#176B5B") };
    public static SummaryRow Metric(string title, string value) => new() { Title = title, Details = value };
}
