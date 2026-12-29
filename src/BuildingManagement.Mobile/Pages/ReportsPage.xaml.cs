using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class ReportsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private string _range = "6m";

    public ReportsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<ReportRow> Rows { get; } = new();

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
            _profile = await Task.Run(() => _api.GetMeAsync(_token));
            if (_profile is null) throw new UnauthorizedAccessException();
            var canView = string.Equals(_profile.Role, "admin", StringComparison.OrdinalIgnoreCase)
                && _profile.Permissions.Contains("reports.view", StringComparer.OrdinalIgnoreCase);
            ExportButton.IsVisible = canView;
            RangeButton.IsVisible = canView;
            if (!canView)
            {
                SummaryLabel.Text = "التقارير المالية متاحة لمسؤول المبنى المصرح له فقط.";
                Rows.Clear();
                return;
            }

            RangeButton.Text = RangeLabel(_range);
            Rows.Clear();
            using var document = await Task.Run(() => _api.GetFinancialReportAsync(_token, _range));
            if (document is null)
            {
                SummaryLabel.Text = "تعذر تحميل التقرير. تحقق من صلاحية التقارير واشتراك المبنى.";
                return;
            }
            var root = document.RootElement;
            SummaryLabel.Text = root.TryGetProperty("building", out var building)
                && building.TryGetProperty("name", out var buildingName)
                ? buildingName.GetString() ?? ""
                : "";
            if (!root.TryGetProperty("summary", out var summary))
            {
                SummaryLabel.Text = "استجابة التقرير غير مكتملة.";
                return;
            }

            Rows.Add(ReportRow.Metric("إجمالي التحصيلات", ReadMoney(summary, "collected")));
            Rows.Add(ReportRow.Metric("إجمالي الإيرادات", ReadMoney(summary, "revenues")));
            Rows.Add(ReportRow.Metric("إجمالي المصروفات", ReadMoney(summary, "expenses")));
            Rows.Add(ReportRow.Metric("صافي الرصيد", ReadMoney(summary, "netBalance")));

            if (root.TryGetProperty("monthly", out var monthly) && monthly.ValueKind == JsonValueKind.Array)
            {
                Rows.Add(ReportRow.Section("الأداء الشهري"));
                foreach (var item in monthly.EnumerateArray())
                {
                    var label = item.TryGetProperty("label", out var monthLabel) ? monthLabel.GetString() ?? "" : "";
                    Rows.Add(new ReportRow
                    {
                        Title = label,
                        Details = $"تحصيل: {ReadMoney(item, "collected")} • إيرادات: {ReadMoney(item, "revenues")} • مصروفات: {ReadMoney(item, "expenses")}",
                        Meta = $"الصافي: {ReadMoney(item, "net")}"
                    });
                }
            }

            if (root.TryGetProperty("expenseCategories", out var categories) && categories.ValueKind == JsonValueKind.Array)
            {
                Rows.Add(ReportRow.Section("توزيع المصروفات حسب الفئة"));
                foreach (var item in categories.EnumerateArray())
                {
                    var name = item.TryGetProperty("name", out var categoryName) ? categoryName.GetString() ?? "" : "";
                    Rows.Add(ReportRow.Metric(name, ReadMoney(item, "total")));
                }
            }

            if (root.TryGetProperty("wallets", out var wallets) && wallets.ValueKind == JsonValueKind.Array)
            {
                Rows.Add(ReportRow.Section(MobileStrings.T("توزيع أرصدة المحافظ")));
                foreach (var item in wallets.EnumerateArray())
                    Rows.Add(ReportRow.Apartment(item, "balance"));
            }

            if (root.TryGetProperty("debtors", out var debtors) && debtors.ValueKind == JsonValueKind.Array)
            {
                Rows.Add(ReportRow.Section("الشقق المدينة"));
                foreach (var item in debtors.EnumerateArray())
                    Rows.Add(ReportRow.Apartment(item, "balance"));
            }

            if (root.TryGetProperty("creditors", out var creditors)
                && creditors.ValueKind == JsonValueKind.Array && creditors.GetArrayLength() > 0)
            {
                Rows.Add(ReportRow.Section("الأرصدة الدائنة"));
                foreach (var item in creditors.EnumerateArray())
                    Rows.Add(ReportRow.Apartment(item, "balance"));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Reports load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل التقرير.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnRangeClicked(object? sender, EventArgs e)
    {
        var lastSix = MobileStrings.T("آخر 6 أشهر");
        var lastTwelve = MobileStrings.T("آخر 12 شهرًا");
        var currentYear = MobileStrings.T("السنة الحالية");
        var allPeriods = MobileStrings.T("كل الفترات");
        var selected = await DisplayActionSheetAsync(MobileStrings.T("الفترة الزمنية"), MobileStrings.T("إلغاء"), null,
            lastSix, lastTwelve, currentYear, allPeriods);
        var nextRange = selected switch
        {
            var value when value == lastSix => "6m",
            var value when value == lastTwelve => "12m",
            var value when value == currentYear => "year",
            var value when value == allPeriods => "all",
            _ => null
        };
        if (nextRange is null) return;
        _range = nextRange;
        await LoadAsync();
    }

    private async void OnExportClicked(object? sender, EventArgs e)
    {
        try
        {
            var file = await Task.Run(() => _api.DownloadFinancialReportCsvAsync(_token, _range));
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("التقارير"), MobileStrings.T("تعذر تنزيل ملف التقرير."), "حسنًا");
                return;
            }
            var path = Path.Combine(FileSystem.CacheDirectory,
                $"building-report-{_range}-{DateTime.UtcNow:yyyyMMddHHmmss}.csv");
            await File.WriteAllBytesAsync(path, file.Bytes);
            await Share.Default.RequestAsync(new ShareFileRequest("التقرير المالي",
                new ShareFile(path, file.ContentType)));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Report export failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("التقارير"), MobileStrings.T("تعذر تصدير التقرير."), "حسنًا");
        }
    }

    private static string RangeLabel(string range) => range switch
    {
        "12m" => MobileStrings.T("آخر 12 شهرًا"),
        "year" => MobileStrings.T("السنة الحالية"),
        "all" => MobileStrings.T("كل الفترات"),
        _ => MobileStrings.T("آخر 6 أشهر")
    };

    private static string ReadMoney(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return "—";
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var amount))
            return amount.ToString("N2", CultureInfo.InvariantCulture);
        return value.ToString();
    }
}

/// <summary>One line of the financial report.</summary>
public sealed class ReportRow
{
    public string Title { get; init; } = "";
    public string Details { get; init; } = "";
    public string Meta { get; init; } = "";
    public Color TitleColor { get; init; } = Color.FromArgb("#12433C");
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasMeta => !string.IsNullOrWhiteSpace(Meta);

    public static ReportRow Section(string title) => new()
    {
        Title = title,
        TitleColor = Color.FromArgb("#176B5B")
    };

    public static ReportRow Metric(string title, string value) => new()
    {
        Title = title,
        Details = value
    };

    public static ReportRow Apartment(JsonElement item, string balanceProperty)
    {
        var apartment = item.TryGetProperty("apartmentNumber", out var number) ? number.ToString() : "";
        var owner = item.TryGetProperty("owner", out var ownerValue) ? ownerValue.GetString() ?? "" : "";
        var balance = item.TryGetProperty(balanceProperty, out var balanceValue)
            ? balanceValue.ValueKind == JsonValueKind.Number && balanceValue.TryGetDecimal(out var amount)
                ? amount.ToString("N2", CultureInfo.InvariantCulture)
                : balanceValue.ToString()
            : "—";
        return new ReportRow { Title = $"شقة {apartment}", Details = owner, Meta = balance };
    }
}
