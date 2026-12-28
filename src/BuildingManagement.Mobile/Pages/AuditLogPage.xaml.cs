using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class AuditLogPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private int _page = 1;
    private string? _action;
    private string? _severity;

    public AuditLogPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<AuditRow> Rows { get; } = new();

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
            var result = await Task.Run(() => _api.GetAuditPageAsync(_token, _action, _severity, _page, 25));
            Rows.Clear();
            if (result is null)
            {
                SummaryLabel.Text = "تعذر تحميل سجل التدقيق.";
                return;
            }
            foreach (var item in result.Items) Rows.Add(new AuditRow(item));
            SummaryLabel.Text = $"الإجمالي: {result.Total} • الصفحة {result.Page} من {Math.Max(1, result.TotalPages)}";
            PrevButton.IsVisible = result.Page > 1;
            NextButton.IsVisible = result.Page < result.TotalPages;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Audit log load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل سجل التدقيق.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnExportClicked(object? sender, EventArgs e)
    {
        try
        {
            ExportButton.IsEnabled = false;
            var file = await Task.Run(() => _api.DownloadAuditCsvAsync(_token, _action, _severity));
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("سجل التدقيق"), MobileStrings.T("لا توجد بيانات للتصدير أو تعذر تنزيل الملف."), "حسناً");
                return;
            }

            var path = Path.Combine(FileSystem.CacheDirectory, $"audit-log-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv");
            await File.WriteAllBytesAsync(path, file.Bytes);
            await Share.Default.RequestAsync(new ShareFileRequest("سجل التدقيق CSV", new ShareFile(path, "text/csv")));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Audit CSV export failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("سجل التدقيق"), MobileStrings.T("تعذر تصدير سجل التدقيق."), "حسناً");
        }
        finally
        {
            ExportButton.IsEnabled = true;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnPrevClicked(object? sender, EventArgs e)
    {
        if (_page <= 1) return;
        _page--;
        await LoadAsync();
    }

    private async void OnNextClicked(object? sender, EventArgs e)
    {
        _page++;
        await LoadAsync();
    }

    private async void OnSearchClicked(object? sender, EventArgs e)
    {
        var value = await DisplayPromptAsync(MobileStrings.T("بحث في السجل"), MobileStrings.T("اسم الحدث مثل apartment.closed (اتركه فارغاً للكل)"),
            initialValue: _action);
        if (value is null) return;
        _action = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        _page = 1;
        await LoadAsync();
    }

    private async void OnSeverityClicked(object? sender, EventArgs e)
    {
        var choice = await DisplayActionSheetAsync(MobileStrings.T("الخطورة"), "إلغاء", "الكل", "info", "warning", "error");
        if (choice is null or "إلغاء") return;
        _severity = choice == "الكل" ? null : choice;
        _page = 1;
        await LoadAsync();
    }
}

/// <summary>One audit entry prepared for display.</summary>
public sealed class AuditRow
{
    public AuditRow(MobileAuditEntryDto item)
    {
        Title = item.Action;
        Severity = item.Severity;
        SeverityColor = item.Severity switch
        {
            "error" => "#B42318",
            "warning" => "#B54708",
            _ => "#176B5B"
        };
        var scopeParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.BuildingId)) scopeParts.Add("عمارة: " + item.BuildingId);
        if (!string.IsNullOrWhiteSpace(item.ApartmentId)) scopeParts.Add("شقة: " + item.ApartmentId);
        Scope = string.Join(" • ", scopeParts);
        Meta = (item.CreatedAt.HasValue ? item.CreatedAt.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "—")
            + (string.IsNullOrWhiteSpace(item.UserRole) ? "" : " • " + item.UserRole)
            + (string.IsNullOrWhiteSpace(item.UserId) ? "" : " • " + item.UserId);
        Details = item.Details;
    }

    public string Title { get; }
    public string Severity { get; }
    public string SeverityColor { get; }
    public string Scope { get; }
    public string Meta { get; }
    public string Details { get; }
    public bool HasScope => !string.IsNullOrWhiteSpace(Scope);
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
}
