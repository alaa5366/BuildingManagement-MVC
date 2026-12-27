using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PermissionsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private readonly string _adminId;

    public PermissionsPage(MobileApiClient api, string adminId = "")
    {
        InitializeComponent();
        _api = api;
        _adminId = adminId;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PermissionRow> Rows { get; } = new();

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

            if (string.IsNullOrWhiteSpace(_adminId))
            {
                SummaryLabel.Text = "الرجاء اختيار مشرف من قائمة المشرفين لعرض صلاحياته.";
                Rows.Clear();
                return;
            }

            var page = await Task.Run(() => _api.GetPermissionsAsync(_token, _adminId));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل الصلاحيات.";
                return;
            }

            SummaryLabel.Text = $"الصلاحيات لـ: {page.AdminName} • العدد: {page.Permissions.Count}";

            foreach (var perm in page.Permissions)
                Rows.Add(new PermissionRow(perm, row => OnPermissionToggled(row.Permission, row.Granted)));

            EmptyLabel.Text = "لا توجد صلاحيات مسجلة لهذا المشرف.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Permissions load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الصلاحيات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnPermissionToggled(string permission, bool granted)
    {
        if (string.IsNullOrWhiteSpace(_adminId)) return;
        try
        {
            var ok = await Task.Run(() =>
                _api.TogglePermissionAsync(_token, _adminId, permission, granted));
            if (!ok)
            {
                await DisplayAlertAsync("تعديل صلاحية", "تعذر تعديل الصلاحية.", "حسناً");
            }
            else
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Toggle permission failed: {ex}");
            await DisplayAlertAsync("تعديل صلاحية", "حدث خطأ أثناء التنفيذ.", "حسناً");
        }
    }

    private async void OnPermissionChanged(object? sender, CheckedChangedEventArgs e)
    {
        if (sender is not CheckBox { BindingContext: PermissionRow row }) return;

        try
        {
            var ok = await Task.Run(() =>
                _api.TogglePermissionAsync(_token, _adminId, row.Permission, e.Value));
            if (!ok)
            {
                await DisplayAlertAsync("تعديل صلاحية", "تعذر تعديل الصلاحية.", "حسناً");
                row.Granted = !e.Value; // revert
            }
            else
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Toggle permission failed: {ex}");
            row.Granted = !e.Value; // revert
            await DisplayAlertAsync("تعديل صلاحية", "حدث خطأ أثناء التنفيذ.", "حسناً");
        }
    }

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One permission row.</summary>
public sealed class PermissionRow(MobilePermissionDto perm, Action<PermissionRow> onToggle)
{
    public string Permission => perm.Permission;
    public string Group => perm.Group;
    public string Description => perm.Description;
    public bool Granted { get; set; } = perm.Granted;
    public Action<PermissionRow> OnToggle => onToggle;
}
