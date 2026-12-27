using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class AdminsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public AdminsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<AdminRow> Rows { get; } = new();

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

            var page = await Task.Run(() => _api.GetAdminsAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل قائمة المشرفين.";
                return;
            }

            SummaryLabel.Text = $"المشرفون • العدد: {page.Admins.Count}";

            foreach (var admin in page.Admins)
                Rows.Add(new AdminRow(admin, OnPermissionTap));

            EmptyLabel.Text = "لا يوجد مشرفون مسجلون.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Admins load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل قائمة المشرفين.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnPermissionTap(AdminRow row)
    {
        await DisplayAlertAsync("صلاحيات المشرف",
            $"المشرف: {row.Name}\nعدد الصلاحيات الممنوحة: {row.PermissionCount}", "حسناً");
    }

    private async void OnActiveToggled(object? sender, ToggledEventArgs e)
    {
        if (sender is not Switch { BindingContext: AdminRow row }) return;

        try
        {
            var ok = await Task.Run(() => _api.UpdateAdminAsync(_token, row.AdminId, e.Value));
            if (!ok)
            {
                await DisplayAlertAsync("تعديل حالة المشرف", "تعذر تعديل حالة المشرف.", "حسناً");
                row.IsActive = !e.Value; // revert
            }
            else
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Toggle admin failed: {ex}");
            row.IsActive = !e.Value; // revert
            await DisplayAlertAsync("تعديل حالة المشرف", "حدث خطأ أثناء التنفيذ.", "حسناً");
        }
    }

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One admin row.</summary>
public sealed class AdminRow(MobileAdminDto admin, Action<AdminRow> onPermissionTap)
{
    public string AdminId => admin.AdminId;
    public string Name => admin.Name;
    public string Phone => admin.Phone;
    public string BuildingName => string.IsNullOrWhiteSpace(admin.BuildingName) ? "غير محدد" : admin.BuildingName;
    public string PinStatus => admin.PinStatus;
    public bool IsActive { get; set; } = admin.IsActive;
    public string Role => admin.Role;
    public int PermissionCount => admin.PermissionCount;
    public string PermissionsSummary => $"صلاحيات: {PermissionCount}";
    public Action<AdminRow> OnPermissionTap => onPermissionTap;
}
