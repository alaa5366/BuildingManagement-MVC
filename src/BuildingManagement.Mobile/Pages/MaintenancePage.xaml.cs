using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class MaintenancePage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private bool IsResident => string.Equals(_profile?.Role, "resident", StringComparison.OrdinalIgnoreCase);
    private bool IsAdmin => string.Equals(_profile?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    private bool HasPermission(string permission) =>
        _profile?.Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase) == true;

    public MaintenancePage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<MaintenanceRow> Rows { get; } = new();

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

            NewRequestButton.IsVisible = IsResident;

            var canManage = IsAdmin && HasPermission("maintenance.manage");
            var canPostExpense = canManage && HasPermission("expense.post");

            var page = await Task.Run(() => _api.GetMaintenanceAsync(_token, 1, 50));
            Rows.Clear();
            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل سجلات الصيانة.";
                return;
            }
            foreach (var item in page.Items)
                Rows.Add(new MaintenanceRow(item)
                {
                    CanStart = canManage && item.Status is not ("done" or "cancelled"),
                    CanComplete = canManage && item.Status is not ("done" or "cancelled"),
                    CanPostExpense = canPostExpense && !item.AddedToExpense
                        && !string.Equals(item.Status, "cancelled", StringComparison.OrdinalIgnoreCase),
                    CanDelete = canManage
                });
            SummaryLabel.Text = $"إجمالي الطلبات: {page.TotalItems}   •   المعروض: {page.Items.Count}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Maintenance load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل سجلات الصيانة.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnNewRequestClicked(object? sender, EventArgs e)
    {
        var title = await DisplayPromptAsync(MobileStrings.T("طلب صيانة"), MobileStrings.T("عنوان الطلب"));
        if (string.IsNullOrWhiteSpace(title)) return;
        var description = await DisplayPromptAsync(MobileStrings.T("طلب صيانة"), MobileStrings.T("اشرح المشكلة"));
        var category = await DisplayPromptAsync(MobileStrings.T("طلب صيانة"), MobileStrings.T("التصنيف (اختياري)"));
        try
        {
            await Task.Run(() => _api.CreateMaintenanceRequestAsync(
                _token, new MobileMaintenanceCreateRequest(title.Trim(), description, category)));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create maintenance failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("طلب صيانة"), MobileStrings.T("تعذر إرسال الطلب. حاول مرة أخرى."), "حسناً");
        }
    }

    private async void OnStartClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MaintenanceRow row }) return;
        await SetStatusAsync(row, "inprogress");
    }

    private async void OnCompleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MaintenanceRow row }) return;
        await SetStatusAsync(row, "done");
    }

    private async Task SetStatusAsync(MaintenanceRow row, string status)
    {
        try
        {
            await Task.Run(() => _api.UpdateMaintenanceStatusAsync(_token, row.Id, status));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Maintenance status failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الصيانة"), MobileStrings.T("تعذر تحديث حالة الطلب."), "حسناً");
        }
    }

    private async void OnPostExpenseClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MaintenanceRow row }) return;
        var amountText = await DisplayPromptAsync("تسجيل تكلفة الصيانة",
            "أدخل التكلفة بالجنيه (حتى منزلتين عشريتين)", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0m)
            return;
        var month = row.Date.Length >= 7 ? row.Date[..7] : "";
        var confirm = await DisplayAlertAsync("تأكيد تسجيل المصروف",
            $"سيتم ترحيل {amount.ToString("N2", CultureInfo.InvariantCulture)} إلى مصروفات شهر {month} وإشعار السكان. هل تريد المتابعة؟",
            "تسجيل", "إلغاء");
        if (!confirm) return;
        try
        {
            var posted = await Task.Run(() => _api.PostMaintenanceExpenseAsync(_token, row.Id, amount));
            if (posted is null)
            {
                await DisplayAlertAsync("المصروفات",
                    "تعذر ترحيل التكلفة. راجع صلاحية expense.post وفئة المصروفات وحالة الطلب.", "حسناً");
                return;
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Post maintenance expense failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("المصروفات"), MobileStrings.T("تعذر ترحيل التكلفة."), "حسناً");
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MaintenanceRow row }) return;
        var confirm = await DisplayAlertAsync("حذف طلب الصيانة",
            "سيُحذف الطلب فقط إذا لم يرتبط بحركة مالية مُرحّلة أو مرفقات محفوظة. هل تريد المتابعة؟", "حذف", "إلغاء");
        if (!confirm) return;
        try
        {
            var result = await Task.Run(() => _api.DeleteMaintenanceRequestAsync(_token, row.Id));
            if (result is null)
            {
                await DisplayAlertAsync(MobileStrings.T("الصيانة"), MobileStrings.T("تعذر حذف الطلب؛ قد يكون مرتبطًا بحركة مالية أو مرفقات."), "حسناً");
                return;
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete maintenance failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الصيانة"), MobileStrings.T("تعذر حذف الطلب."), "حسناً");
        }
    }
}

/// <summary>One maintenance request prepared for display.</summary>
public sealed class MaintenanceRow
{
    public MaintenanceRow(MobileMaintenanceDto item)
    {
        Id = item.Id;
        Title = item.Title;
        Description = item.Description;
        Date = item.Date;
        Status = item.Status switch
        {
            "open" => "مفتوح",
            "inprogress" => "قيد التنفيذ",
            "done" => "مكتمل",
            "cancelled" => "ملغي",
            _ => item.Status
        };
        StatusColor = item.Status switch
        {
            "done" => "#067647",
            "cancelled" => "#B42318",
            "inprogress" => "#B54708",
            _ => "#176B5B"
        };
        var cost = item.PostedCost > 0
            ? " • تكلفة مرحّلة: " + item.PostedCost.ToString("N2", CultureInfo.InvariantCulture)
            : "";
        Meta = item.Date + cost;
    }

    public string Id { get; }
    public string Title { get; }
    public string Description { get; }
    public string Date { get; }
    public string Status { get; }
    public string StatusColor { get; }
    public string Meta { get; }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool CanStart { get; init; }
    public bool CanComplete { get; init; }
    public bool CanPostExpense { get; init; }
    public bool CanDelete { get; init; }
    public bool HasActions => CanStart || CanComplete || CanPostExpense || CanDelete;
}
