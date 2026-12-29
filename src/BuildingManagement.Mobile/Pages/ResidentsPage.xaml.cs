using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class ResidentsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private List<MobileApartmentManagementDto> _apartments = new();
    private Dictionary<string, string> _apartmentNames = new(StringComparer.Ordinal);

    public ResidentsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<ResidentRow> Rows { get; } = new();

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
            var canManage = string.Equals(_profile.Role, "admin", StringComparison.OrdinalIgnoreCase)
                && _profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase);
            AddButton.IsVisible = canManage;

            var residents = await Task.Run(() => _api.GetManagedResidentsAsync(_token));
            Rows.Clear();
            if (residents is null)
            {
                SummaryLabel.Text = "تعذر تحميل قائمة السكان.";
                return;
            }
            var building = await Task.Run(() => _api.GetBuildingManagementAsync(_token));
            _apartments = building?.Apartments.ToList() ?? new();
            _apartmentNames = _apartments.ToDictionary(
                item => item.Id, item => $"شقة {item.Number} • {item.FloorLabel}", StringComparer.Ordinal);

            foreach (var resident in residents.Residents)
                Rows.Add(new ResidentRow(resident, _apartmentNames, canManage));

            var active = residents.Residents.Count(r => r.AccountStatus == 1 && r.IsActive);
            var pending = residents.Residents.Count(r => r.AccountStatus == 0);
            var suspended = residents.Residents.Count(r => r.AccountStatus is 2 or 3);
            SummaryLabel.Text = $"الإجمالي: {residents.Residents.Count} • نشط: {active} • بانتظار PIN: {pending} • موقوف: {suspended}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Residents load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل قائمة السكان.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async Task<(string Number, string FloorLabel, string Id)?> ChooseApartmentAsync(string title, string? excludeId = null)
    {
        var targets = _apartments.Where(item => item.Id != excludeId).ToArray();
        if (targets.Length == 0)
        {
            await DisplayAlertAsync(MobileStrings.T("الشقق"), MobileStrings.T("لا توجد شقق متاحة."), "حسناً");
            return null;
        }
        var choices = targets.Select(item => $"{item.Number} - {item.FloorLabel}").ToArray();
        var selected = await DisplayActionSheetAsync(title, MobileStrings.T("إلغاء"), null, choices);
        var index = Array.IndexOf(choices, selected);
        if (index < 0) return null;
        return (targets[index].Number.ToString(), targets[index].FloorLabel, targets[index].Id);
    }

    private async void OnAddClicked(object? sender, EventArgs e)
    {
        var apartment = await ChooseApartmentAsync("اختر الشقة");
        if (apartment is null) return;
        var name = await DisplayPromptAsync(MobileStrings.T("إضافة ساكن"), MobileStrings.T("اسم الساكن"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var phone = await DisplayPromptAsync(MobileStrings.T("بيانات الساكن"), MobileStrings.T("رقم الهاتف (يمكن تركه فارغاً)"));
        var whatsapp = await DisplayPromptAsync(MobileStrings.T("بيانات الساكن"), MobileStrings.T("واتساب (اختياري)"));
        var email = await DisplayPromptAsync(MobileStrings.T("بيانات الساكن"), MobileStrings.T("البريد الإلكتروني (اختياري)"));
        var primary = await DisplayAlertAsync(MobileStrings.T("الساكن الرئيسي"), MobileStrings.T("هل هذا هو الساكن الرئيسي للشقة؟"), "نعم", "لا");
        var owner = await DisplayAlertAsync(MobileStrings.T("صفة الساكن"), MobileStrings.T("هل الساكن مالك الشقة؟"), "مالك", "مستأجر");
        try
        {
            var created = await Task.Run(() => _api.CreateManagedResidentAsync(_token,
                new MobileResidentCreateRequest(apartment.Value.Id, name.Trim(), phone ?? "", whatsapp, email, primary, owner)));
            if (created is null)
                await DisplayAlertAsync(MobileStrings.T("السكان"), MobileStrings.T("تعذر إضافة الساكن. راجع البيانات أو صلاحيات الباقة."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Add resident failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("السكان"), MobileStrings.T("تعذر إضافة الساكن."), "حسناً");
        }
    }

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ResidentRow row }) return;
        var resident = row.Source;
        var name = await DisplayPromptAsync(MobileStrings.T("تعديل الساكن"), MobileStrings.T("الاسم"), initialValue: resident.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        var phone = await DisplayPromptAsync(MobileStrings.T("تعديل الساكن"), MobileStrings.T("الهاتف"), initialValue: resident.Phone);
        var whatsapp = await DisplayPromptAsync(MobileStrings.T("تعديل الساكن"), MobileStrings.T("واتساب"), initialValue: resident.Whatsapp);
        var email = await DisplayPromptAsync(MobileStrings.T("تعديل الساكن"), MobileStrings.T("البريد الإلكتروني"), initialValue: resident.Email);
        var primary = await DisplayAlertAsync(MobileStrings.T("الساكن الرئيسي"), MobileStrings.T("هل هذا هو الساكن الرئيسي؟"), "نعم", "لا");
        var owner = await DisplayAlertAsync(MobileStrings.T("صفة الساكن"), MobileStrings.T("هل هو مالك؟"), "مالك", "مستأجر");
        try
        {
            await Task.Run(() => _api.UpdateManagedResidentAsync(_token, resident.Id,
                new MobileResidentUpdateRequest(name.Trim(), phone ?? "", whatsapp, email, primary, owner)));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update resident failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("السكان"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
        }
    }

    private async void OnMoveClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ResidentRow row }) return;
        var resident = row.Source;
        var target = await ChooseApartmentAsync("اختر الشقة الجديدة", resident.ApartmentId);
        if (target is null) return;
        if (!await DisplayAlertAsync("تأكيد النقل", $"نقل {resident.Name} إلى شقة {target.Value.Number}؟", "نقل", MobileStrings.T("إلغاء")))
            return;
        try
        {
            await Task.Run(() => _api.MoveManagedResidentAsync(_token, resident.Id,
                new MobileResidentMoveRequest(target.Value.Id)));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Move resident failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("السكان"), MobileStrings.T("تعذر نقل الساكن."), "حسناً");
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ResidentRow row }) return;
        var resident = row.Source;
        if (!await DisplayAlertAsync(MobileStrings.T("حذف الساكن"), string.Format(MobileStrings.T("هل تريد حذف سجل {0}؟ سيطبق النظام قواعد إلغاء/إنهاء ارتباط الحساب الحالية."), resident.Name), MobileStrings.T("حذف"), MobileStrings.T("إلغاء"))) return;
        try
        {
            await _api.DeleteResidentAsync(_token, resident.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete resident failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("السكان"), MobileStrings.T("تعذر حذف الساكن. قد يكون السجل مرتبطاً ببيانات لا تسمح بالحذف."), "حسناً");
        }
    }
    private async void OnToggleStatusClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ResidentRow row }) return;
        var resident = row.Source;
        var reason = await DisplayPromptAsync(resident.IsDisabled ? "إعادة التفعيل" : "تعطيل الساكن", "السبب (اختياري)");
        if (reason is null) return;
        try
        {
            await Task.Run(() => _api.SetManagedResidentStatusAsync(_token, resident.Id,
                new MobileResidentStatusRequest(resident.IsDisabled ? "enable" : "disable", reason)));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Resident status failed: {ex}");
        }
    }
}

/// <summary>One managed resident prepared for display.</summary>
public sealed class ResidentRow
{
    public ResidentRow(MobileResidentManagementDto resident, IReadOnlyDictionary<string, string> apartmentNames, bool canManage)
    {
        Source = resident;
        CanDelete = canManage;
        Name = resident.Name;
        Apartment = apartmentNames.TryGetValue(resident.ApartmentId, out var label)
            ? label
            : resident.ApartmentId;
        Details = $"{(resident.IsOwner ? "مالك" : "مقيم")} • {(resident.IsPrimary ? "رئيسي" : "تابع")} • {resident.Phone}";
        Contact = string.IsNullOrWhiteSpace(resident.Email) ? resident.Whatsapp : resident.Email;
        switch (resident.AccountStatus)
        {
            case 0:
                Status = "بانتظار PIN";
                StatusColor = "#B54708";
                StatusNote = "الحساب في انتظار التسجيل الفردي وإصدار PIN بعد التحقق من الهوية ورقم الهاتف.";
                break;
            case 1 when resident.IsActive:
                Status = "نشط";
                StatusColor = "#067647";
                break;
            case 1:
                Status = "صلاحية معطلة";
                StatusColor = "#B54708";
                break;
            default:
                Status = "حساب موقوف";
                StatusColor = "#B42318";
                StatusNote = "الحساب موقوف أو مقيد؛ يحتاج مراجعة إدارة الحسابات، ولا يمكن تفعيله من ملف الساكن.";
                break;
        }
        CanToggleStatus = resident.AccountStatus == 1;
        ToggleStatusText = resident.IsDisabled ? "إعادة تفعيل" : "تعطيل الساكن";
    }

    public MobileResidentManagementDto Source { get; }
    public string Name { get; }
    public string Apartment { get; }
    public string Details { get; }
    public string Contact { get; }
    public string Status { get; }
    public string StatusColor { get; }
    public string StatusNote { get; } = "";
    public string ToggleStatusText { get; }
    public bool HasContact => !string.IsNullOrWhiteSpace(Contact);
    public bool HasStatusNote => !string.IsNullOrWhiteSpace(StatusNote);
    public bool CanToggleStatus { get; }
    public bool CanDelete { get; }
}
