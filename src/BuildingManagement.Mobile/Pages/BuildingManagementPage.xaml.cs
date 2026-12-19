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

    public ObservableCollection<BuildingRow> Rows { get; } = new();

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
            AddFloorButton.IsVisible = canManage;

            var building = await Task.Run(() => _api.GetBuildingManagementAsync(_token));
            Rows.Clear();
            if (building is null)
            {
                SummaryLabel.Text = "بيانات العمارة غير متاحة.";
                return;
            }
            BuildingLabel.Text = building.BuildingName;
            var activeApartments = building.Apartments.Where(item => !item.IsDeleted).ToList();
            var activeFloors = building.Floors.Where(item => !item.IsDeleted).ToList();
            var active = activeApartments.Count(apartment => !apartment.IsClosed && !apartment.IsDisabled);
            var inactive = activeApartments.Count(apartment => apartment.IsClosed || apartment.IsDisabled);
            var deleted = building.Apartments.Count(item => item.IsDeleted) + building.Floors.Count(item => item.IsDeleted);
            SummaryLabel.Text =
                $"{building.BuildingNumber} • {activeApartments.Count} شقة • {activeFloors.Count} دور • نشطة: {active} • مغلقة/معطلة: {inactive}"
                + (deleted > 0 ? $" • محذوفة: {deleted}" : "")
                + (canManage ? "" : " • عرض فقط");

            foreach (var floor in building.Floors
                .OrderBy(item => item.IsDeleted)
                .ThenBy(item => item.Order))
            {
                Rows.Add(BuildingRow.ForFloor(floor, canManage));
                foreach (var apartment in building.Apartments
                    .Where(item => item.FloorId == floor.Id)
                    .OrderBy(item => item.IsDeleted)
                    .ThenBy(item => item.Number))
                    Rows.Add(BuildingRow.ForApartment(apartment, canManage));
            }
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

    private async void OnAddFloorClicked(object? sender, EventArgs e)
    {
        var label = await DisplayPromptAsync(MobileStrings.T("إضافة دور"), MobileStrings.T("اسم أو وصف الدور"));
        if (string.IsNullOrWhiteSpace(label)) return;
        try
        {
            var result = await Task.Run(() => _api.CreateAdminFloorAsync(_token,
                new MobileSuperAdminFloorCreateRequest(label.Trim())));
            if (result is null) await DisplayAlertAsync(MobileStrings.T("إضافة دور"), MobileStrings.T("تعذر إضافة الدور."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Add floor failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إضافة دور"), MobileStrings.T("تعذر إضافة الدور."), "حسناً");
        }
    }

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var apartment = row.Apartment;
        var owner = await DisplayPromptAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("اسم المالك أو المسؤول"), initialValue: apartment.Owner);
        if (string.IsNullOrWhiteSpace(owner)) return;
        var label = await DisplayPromptAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("وصف الشقة (اختياري)"), initialValue: apartment.Label);
        var feeText = await DisplayPromptAsync(MobileStrings.T("الرسوم الشهرية"), MobileStrings.T("المبلغ"),
            initialValue: apartment.MonthlyFee.ToString(CultureInfo.InvariantCulture));
        if (!decimal.TryParse(feeText, NumberStyles.Number, CultureInfo.InvariantCulture, out var fee) || fee < 0)
        {
            await DisplayAlertAsync(MobileStrings.T("الرسوم الشهرية"), MobileStrings.T("أدخل مبلغاً صحيحاً غير سالب."), "حسناً");
            return;
        }
        var notes = await DisplayPromptAsync(MobileStrings.T("ملاحظات الشقة"), MobileStrings.T("ملاحظات (اختياري)"), initialValue: apartment.Notes);
        var email = await DisplayPromptAsync(MobileStrings.T("البريد الإلكتروني"), MobileStrings.T("بريد المالك أو المسؤول (اختياري)"), initialValue: apartment.Email);
        try
        {
            var updated = await Task.Run(() => _api.UpdateApartmentDetailsAsync(_token, apartment.Id,
                new MobileApartmentUpdateRequest(owner.Trim(), label ?? "", fee, notes, email)));
            if (updated is null) await DisplayAlertAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update apartment failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
        }
    }

    private async void OnToggleClosedClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var apartment = row.Apartment;
        var closing = !apartment.IsClosed;
        string? reason = null;
        if (closing)
        {
            reason = await DisplayPromptAsync(MobileStrings.T("إغلاق الشقة"), MobileStrings.T("سبب الإغلاق (اختياري)"));
            if (reason is null) return;
        }
        try
        {
            await Task.Run(() => _api.SetApartmentStatusAsync(_token, apartment.Id, closing ? "close" : "open", reason));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Apartment status failed: {ex}");
        }
    }

    private async void OnToggleDisabledClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var apartment = row.Apartment;
        var disabling = !apartment.IsDisabled;
        var reason = await DisplayPromptAsync(disabling ? "تعطيل الحساب" : "إعادة التفعيل", "السبب (اختياري)");
        if (reason is null) return;
        try
        {
            await Task.Run(() => _api.SetApartmentStatusAsync(_token, apartment.Id, disabling ? "disable" : "enable", reason));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Apartment disabled toggle failed: {ex}");
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row }) return;
        var isFloor = row.Floor is not null;
        var name = isFloor ? row.Floor!.Label : "شقة " + row.Apartment!.Number;
        if (!await DisplayAlertAsync("مسح",
            $"مسح {(isFloor ? "الدور" : "الشقة")} «{name}»؟ يمكن استرجاعها لاحقاً، وسيتم إلغاء دخول سكانها.",
            "مسح", "إلغاء")) return;
        try
        {
            if (isFloor) await Task.Run(() => _api.DeleteAdminFloorAsync(_token, row.Floor!.Id));
            else await Task.Run(() => _api.DeleteAdminApartmentAsync(_token, row.Apartment!.Id));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("مسح"), MobileStrings.T("تعذر المسح. حاول مرة أخرى."), "حسناً");
        }
    }

    private async void OnRestoreClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row }) return;
        var isFloor = row.Floor is not null;
        try
        {
            if (isFloor) await Task.Run(() => _api.RestoreAdminFloorAsync(_token, row.Floor!.Id));
            else await Task.Run(() => _api.RestoreAdminApartmentAsync(_token, row.Apartment!.Id));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Restore failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("استرجاع"), MobileStrings.T("تعذر الاسترجاع. حاول مرة أخرى."), "حسناً");
        }
    }
}

/// <summary>One floor or apartment line of the managed building.</summary>
public sealed class BuildingRow
{
    public MobileFloorManagementDto? Floor { get; private init; }
    public MobileApartmentManagementDto? Apartment { get; private init; }
    public string Title { get; private init; } = "";
    public string Details { get; private init; } = "";
    public string DisabledReason { get; private init; } = "";
    public string State { get; private init; } = "";
    public string StateColor { get; private init; } = "#067647";
    public string ToggleClosedText { get; private init; } = "";
    public string ToggleDisabledText { get; private init; } = "";
    public Color TitleColor { get; private init; } = Color.FromArgb("#12433C");
    public bool CanEdit { get; private init; }
    public bool CanToggleClosed { get; private init; }
    public bool CanToggleDisabled { get; private init; }
    public bool CanDelete { get; private init; }
    public bool CanRestore { get; private init; }
    public bool HasState => !string.IsNullOrWhiteSpace(State);
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasDisabledReason => !string.IsNullOrWhiteSpace(DisabledReason);
    public bool HasActions => CanEdit || CanToggleClosed || CanToggleDisabled || CanDelete || CanRestore;

    public static BuildingRow ForFloor(MobileFloorManagementDto floor, bool canManage) => new()
    {
        Floor = floor,
        Title = "🏢 " + floor.Label,
        Details = $"الدور رقم {floor.Order + 1} • {floor.ApartmentCount} شقة",
        State = floor.IsDeleted ? "محذوف" : "",
        StateColor = "#B42318",
        TitleColor = floor.IsDeleted ? Color.FromArgb("#B42318") : Color.FromArgb("#176B5B"),
        CanDelete = canManage && !floor.IsDeleted,
        CanRestore = canManage && floor.IsDeleted
    };

    public static BuildingRow ForApartment(MobileApartmentManagementDto apartment, bool canManage)
    {
        var state = apartment.IsDeleted ? "محذوفة"
            : apartment.IsDisabled ? "معطلة"
            : apartment.IsClosed ? "مغلقة" : "نشطة";
        return new BuildingRow
        {
            Apartment = apartment,
            Title = "شقة " + apartment.Number + (string.IsNullOrWhiteSpace(apartment.Label) ? "" : " — " + apartment.Label),
            Details = $"{(string.IsNullOrWhiteSpace(apartment.FloorLabel) ? "بدون دور" : apartment.FloorLabel)} • {(string.IsNullOrWhiteSpace(apartment.Owner) ? "لا مالك" : apartment.Owner)} • {(string.IsNullOrWhiteSpace(apartment.Phone) ? "لا هاتف" : apartment.Phone)} • رسوم: {apartment.MonthlyFee.ToString("N2", CultureInfo.InvariantCulture)}",
            DisabledReason = apartment.DisabledReason,
            State = state,
            StateColor = apartment.IsDeleted ? "#71808A" : apartment.IsDisabled ? "#B42318" : apartment.IsClosed ? "#B54708" : "#067647",
            TitleColor = apartment.IsDeleted ? Color.FromArgb("#71808A") : Color.FromArgb("#12433C"),
            ToggleClosedText = apartment.IsClosed ? "فتح الشقة" : "إغلاق الشقة",
            ToggleDisabledText = apartment.IsDisabled ? "إعادة تفعيل" : "تعطيل الحساب",
            CanEdit = canManage && !apartment.IsDeleted,
            CanToggleClosed = canManage && !apartment.IsDeleted,
            CanToggleDisabled = canManage && !apartment.IsDeleted,
            CanDelete = canManage && !apartment.IsDeleted,
            CanRestore = canManage && apartment.IsDeleted
        };
    }
}
