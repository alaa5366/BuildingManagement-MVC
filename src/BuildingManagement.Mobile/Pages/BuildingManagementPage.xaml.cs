using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class BuildingManagementPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;

    public BuildingManagementPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<ApartmentRow> Rows { get; } = new();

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

            var building = await Task.Run(() => _api.GetBuildingManagementAsync(_token));
            Rows.Clear();
            if (building is null)
            {
                SummaryLabel.Text = "بيانات العمارة غير متاحة.";
                return;
            }
            BuildingLabel.Text = building.BuildingName;
            var active = building.Apartments.Count(apartment => !apartment.IsClosed && !apartment.IsDisabled);
            var inactive = building.Apartments.Count(apartment => apartment.IsClosed || apartment.IsDisabled);
            SummaryLabel.Text =
                $"{building.BuildingNumber} • {building.Apartments.Count} شقة • {building.Floors.Count} دور • نشطة: {active} • مغلقة/معطلة: {inactive}";

            if (!canManage)
            {
                SummaryLabel.Text += " • لديك عرض فقط";
                return;
            }
            foreach (var apartment in building.Apartments) Rows.Add(new ApartmentRow(apartment));
            if (Rows.Count == 0) EmptyLabel.Text = "لا توجد شقق في هذه العمارة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Building management load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات العمارة.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ApartmentRow row }) return;
        var apt = row.Source;
        var owner = await DisplayPromptAsync("تعديل الشقة", "اسم المالك أو المسؤول", initialValue: apt.Owner);
        if (string.IsNullOrWhiteSpace(owner)) return;
        var label = await DisplayPromptAsync("تعديل الشقة", "وصف الشقة (اختياري)", initialValue: apt.Label);
        var feeText = await DisplayPromptAsync("الرسوم الشهرية", "المبلغ",
            initialValue: apt.MonthlyFee.ToString(CultureInfo.InvariantCulture));
        if (!decimal.TryParse(feeText, NumberStyles.Number, CultureInfo.InvariantCulture, out var fee) || fee < 0)
        {
            await DisplayAlertAsync("الرسوم الشهرية", "أدخل مبلغاً صحيحاً غير سالب.", "حسناً");
            return;
        }
        var notes = await DisplayPromptAsync("ملاحظات الشقة", "ملاحظات (اختياري)", initialValue: apt.Notes);
        var email = await DisplayPromptAsync("البريد الإلكتروني", "بريد المالك أو المسؤول (اختياري)", initialValue: apt.Email);
        try
        {
            var updated = await Task.Run(() => _api.UpdateApartmentDetailsAsync(_token, apt.Id,
                new MobileApartmentUpdateRequest(owner.Trim(), label ?? "", fee, notes, email)));
            if (updated is null) await DisplayAlertAsync("تعديل الشقة", "تعذر حفظ التعديلات.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update apartment failed: {ex}");
            await DisplayAlertAsync("تعديل الشقة", "تعذر حفظ التعديلات.", "حسناً");
        }
    }

    private async void OnToggleClosedClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ApartmentRow row }) return;
        var closing = !row.Source.IsClosed;
        string? reason = null;
        if (closing)
        {
            reason = await DisplayPromptAsync("إغلاق الشقة", "سبب الإغلاق (اختياري)");
            if (reason is null) return;
        }
        try
        {
            await Task.Run(() => _api.SetApartmentStatusAsync(_token, row.Source.Id, closing ? "close" : "open", reason));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Apartment status failed: {ex}");
        }
    }

    private async void OnToggleDisabledClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ApartmentRow row }) return;
        var disabling = !row.Source.IsDisabled;
        var reason = await DisplayPromptAsync(disabling ? "تعطيل الحساب" : "إعادة التفعيل", "السبب (اختياري)");
        if (reason is null) return;
        try
        {
            await Task.Run(() => _api.SetApartmentStatusAsync(_token, row.Source.Id, disabling ? "disable" : "enable", reason));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Apartment disabled toggle failed: {ex}");
        }
    }
}

/// <summary>One apartment of the managed building.</summary>
public sealed class ApartmentRow
{
    public ApartmentRow(MobileApartmentManagementDto apartment)
    {
        Source = apartment;
        Title = "شقة " + apartment.Number +
            (string.IsNullOrWhiteSpace(apartment.Label) ? "" : " — " + apartment.Label);
        State = apartment.IsDisabled ? "معطلة" : apartment.IsClosed ? "مغلقة" : "نشطة";
        StateColor = apartment.IsDisabled ? "#B42318" : apartment.IsClosed ? "#B54708" : "#067647";
        var floor = string.IsNullOrWhiteSpace(apartment.FloorLabel) ? "بدون دور" : apartment.FloorLabel;
        var owner = string.IsNullOrWhiteSpace(apartment.Owner) ? "لا مالك" : apartment.Owner;
        var phone = string.IsNullOrWhiteSpace(apartment.Phone) ? "لا هاتف" : apartment.Phone;
        Details = $"{floor} • {owner} • {phone} • رسوم: {apartment.MonthlyFee.ToString("N2", CultureInfo.InvariantCulture)}";
        DisabledReason = apartment.DisabledReason;
        ToggleClosedText = apartment.IsClosed ? "فتح الشقة" : "إغلاق الشقة";
        ToggleDisabledText = apartment.IsDisabled ? "إعادة تفعيل" : "تعطيل الحساب";
    }

    public MobileApartmentManagementDto Source { get; }
    public string Title { get; }
    public string State { get; }
    public string StateColor { get; }
    public string Details { get; }
    public string DisabledReason { get; }
    public bool HasDisabledReason => !string.IsNullOrWhiteSpace(DisabledReason);
    public string ToggleClosedText { get; }
    public string ToggleDisabledText { get; }
}
