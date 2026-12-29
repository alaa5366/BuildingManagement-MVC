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

}

/// <summary>One permission row.</summary>
public sealed class PermissionRow(MobilePermissionDto perm, Action<PermissionRow> onToggle)
{
    private static readonly IReadOnlyDictionary<string, string> ArabicLabels =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["buildings.manage"] = "إدارة المباني",
            ["admins.manage"] = "إدارة المشرفين",
            ["residents.manage"] = "إدارة السكان",
            ["apartment.disable"] = "تعطيل الشقق",
            ["dvrs.manage"] = "إدارة أجهزة DVR",
            ["cameras.view"] = "عرض الكاميرات",
            ["cameras.manage"] = "إدارة الكاميرات",
            ["template.import"] = "استيراد القوالب",
            ["wallet.manage"] = "إدارة المحفظة",
            ["expenses.manage"] = "إدارة المصروفات",
            ["revenues.manage"] = "إدارة الإيرادات",
            ["categories.manage"] = "إدارة التصنيفات المالية",
            ["reports.view"] = "عرض التقارير",
            ["polls.manage"] = "إدارة الاستطلاعات",
            ["maintenance.manage"] = "إدارة الصيانة",
            ["notifications.send"] = "إرسال الإشعارات",
            ["whatsapp.use"] = "استخدام واتساب الأعمال",
            ["audit.view.all"] = "عرض سجل التدقيق الكامل",
            ["audit.view.building"] = "عرض سجل تدقيق المبنى",
            ["audit.view.own"] = "عرض سجل العمليات الشخصية",
            ["system.logs.view"] = "عرض سجلات النظام",
            ["system.health.view"] = "عرض صحة النظام",
            ["settings.manage.global"] = "إدارة الإعدادات العامة",
            ["settings.manage.building"] = "إدارة إعدادات المبنى",
            ["settings.manage.own"] = "إدارة الإعدادات الشخصية",
            ["tools.manage"] = "إدارة أدوات النظام",
            ["backup.manage"] = "إدارة النسخ الاحتياطية",
            ["backup.view"] = "عرض النسخ الاحتياطية",
            ["backup.create"] = "إنشاء نسخة احتياطية",
            ["backup.download"] = "تنزيل نسخة احتياطية",
            ["backup.restore"] = "استعادة نسخة احتياطية",
            ["backup.delete"] = "حذف نسخة احتياطية",
            ["sync.manage"] = "إدارة المزامنة",
            ["secret.access"] = "الوصول إلى البيانات السرية"
        };

    public string Permission => perm.Permission;
    public string Group
    {
        get
        {
            var group = perm.Permission.Split('.', 2)[0];
            var arabic = group switch
            {
                "buildings" or "admins" or "residents" or "apartment" => "إدارة الحسابات والمباني",
                "dvrs" or "cameras" => "الكاميرات والأجهزة",
                "wallet" or "expenses" or "revenues" or "categories" => "المالية",
                "reports" => "التقارير",
                "polls" or "maintenance" or "notifications" or "whatsapp" => "التواصل والخدمات",
                "audit" or "system" or "tools" or "secret" => "النظام والتدقيق",
                "settings" => "الإعدادات",
                "backup" or "sync" => "النسخ الاحتياطي والمزامنة",
                _ => "عام"
            };
            return MobileStrings.T(arabic);
        }
    }
    public string Description => MobileStrings.T(
        ArabicLabels.TryGetValue(perm.Permission, out var label) ? label : perm.Permission);
    public bool Granted { get; set; } = perm.Granted;
    public Action<PermissionRow> OnToggle => onToggle;
}
