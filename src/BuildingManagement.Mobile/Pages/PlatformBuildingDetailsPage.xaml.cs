using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PlatformBuildingDetailsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly string _buildingId;
    private string _token = "";
    private MobileBuildingManagementResponse? _building;

    public PlatformBuildingDetailsPage(MobileApiClient api, string buildingId)
    {
        InitializeComponent();
        _api = api;
        _buildingId = buildingId;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<BuildingDetailRow> Rows { get; } = new();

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
            _building = await Task.Run(() => _api.GetSuperAdminBuildingAsync(_token, _buildingId));
            Rows.Clear();
            if (_building is null)
            {
                SummaryLabel.Text = "العمارة غير موجودة أو تعذر تحميلها.";
                return;
            }
            BuildingLabel.Text = _building.BuildingName;
            SummaryLabel.Text = $"رقم العمارة: {_building.BuildingNumber} • الأدوار: {_building.Floors.Count} • الشقق: {_building.Apartments.Count}";

            foreach (var floor in _building.Floors.OrderBy(item => item.Order))
            {
                Rows.Add(new BuildingDetailRow
                {
                    Title = floor.Label,
                    Details = $"الدور رقم {floor.Order + 1} • {floor.ApartmentCount} شقة",
                    TitleColor = Color.FromArgb("#176B5B")
                });
                var apartments = _building.Apartments.Where(item => item.FloorId == floor.Id).OrderBy(item => item.Number);
                foreach (var apartment in apartments)
                    Rows.Add(new BuildingDetailRow
                    {
                        Id = apartment.Id,
                        Title = $"شقة {apartment.Number}",
                        Details = $"{apartment.Owner}\n{(apartment.IsClosed ? "مغلقة" : "مفتوحة")} • {(apartment.IsDisabled ? "الحساب معطل" : "الحساب متاح")}\nالرسوم الشهرية: {apartment.MonthlyFee.ToString("N2", CultureInfo.InvariantCulture)}",
                        Meta = apartment.Label,
                        CanEdit = true
                    });
                if (!apartments.Any())
                    Rows.Add(new BuildingDetailRow
                    {
                        Title = "لا توجد شقق في هذا الدور بعد.",
                        TitleColor = Color.FromArgb("#66756D")
                    });
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Building details failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل العمارة.";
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
            var result = await Task.Run(() => _api.CreateSuperAdminFloorAsync(_token, _buildingId,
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

    private async void OnAddApartmentClicked(object? sender, EventArgs e)
    {
        if (_building is null) return;
        if (_building.Floors.Count == 0)
        {
            await DisplayAlertAsync(MobileStrings.T("إضافة شقة"), MobileStrings.T("أضف دوراً أولاً."), "حسناً");
            return;
        }
        var floors = _building.Floors.OrderBy(floor => floor.Order).ToArray();
        var choices = floors.Select(floor => $"{floor.Label} • {floor.ApartmentCount} شقة").ToArray();
        var selected = await DisplayActionSheetAsync(MobileStrings.T("اختر الدور"), "إلغاء", null, choices);
        var index = Array.IndexOf(choices, selected);
        if (index < 0) return;
        try
        {
            var result = await Task.Run(() => _api.CreateSuperAdminApartmentAsync(_token, _buildingId,
                new MobileSuperAdminApartmentCreateRequest(floors[index].Id)));
            if (result is null) await DisplayAlertAsync(MobileStrings.T("إضافة شقة"), MobileStrings.T("تعذر إضافة الشقة."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Add apartment failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إضافة شقة"), MobileStrings.T("تعذر إضافة الشقة."), "حسناً");
        }
    }

    private async void OnEditBuildingClicked(object? sender, EventArgs e)
    {
        if (_building is null) return;
        var name = await DisplayPromptAsync(MobileStrings.T("تعديل العمارة"), MobileStrings.T("اسم العمارة"), initialValue: _building.BuildingName);
        if (string.IsNullOrWhiteSpace(name)) return;
        var number = await DisplayPromptAsync(MobileStrings.T("تعديل العمارة"), MobileStrings.T("رقم العمارة (BLD-001)"),
            initialValue: _building.BuildingNumber);
        var whatsapp = await DisplayPromptAsync(MobileStrings.T("تعديل العمارة"), MobileStrings.T("واتساب الإدارة (اختياري)"));
        var logo = await DisplayPromptAsync(MobileStrings.T("تعديل العمارة"), MobileStrings.T("رابط الشعار (اختياري)"));
        try
        {
            var updated = await Task.Run(() => _api.UpdateSuperAdminBuildingAsync(_token, _buildingId,
                new MobileSuperAdminBuildingUpdateRequest(name.Trim(), number, whatsapp, logo)));
            if (updated is null) await DisplayAlertAsync(MobileStrings.T("تعديل العمارة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update building failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تعديل العمارة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
        }
    }

    private async void OnDeleteBuildingClicked(object? sender, EventArgs e)
    {
        if (_building is null) return;
        if (!await DisplayAlertAsync("حذف العمارة",
            $"حذف «{_building.BuildingName}» نهائياً مع كل شققها وأدوارها؟ لا يمكن التراجع عن الحذف النهائي.",
            "حذف", "إلغاء")) return;
        if (!await DisplayAlertAsync(MobileStrings.T("تأكيد نهائي"), MobileStrings.T("هل أنت متأكد؟ سيتم حذف بيانات العمارة من النظام."),
            "نعم، احذف", "إلغاء")) return;
        try
        {
            if (!await Task.Run(() => _api.DeleteSuperAdminBuildingAsync(_token, _buildingId)))
            {
                await DisplayAlertAsync(MobileStrings.T("حذف العمارة"), MobileStrings.T("تعذر حذف العمارة."), "حسناً");
                return;
            }
            await Navigation.PopAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete building failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("حذف العمارة"), MobileStrings.T("تعذر حذف العمارة."), "حسناً");
        }
    }

    private async void OnEditApartmentClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingDetailRow row }) return;
        var apartment = _building?.Apartments.FirstOrDefault(item => item.Id == row.Id);
        if (apartment is null) return;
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
        var notes = await DisplayPromptAsync(MobileStrings.T("ملاحظات"), MobileStrings.T("ملاحظات الشقة (اختياري)"), initialValue: apartment.Notes);
        var email = await DisplayPromptAsync(MobileStrings.T("البريد الإلكتروني"), MobileStrings.T("بريد المالك أو المسؤول (اختياري)"), initialValue: apartment.Email);
        try
        {
            var updated = await Task.Run(() => _api.UpdateSuperAdminApartmentAsync(_token, _buildingId, apartment.Id,
                new MobileSuperAdminApartmentUpdateRequest(owner.Trim(), label ?? "", fee, notes, email)));
            if (updated is null) await DisplayAlertAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Edit apartment failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
        }
    }
}

/// <summary>One floor or apartment line in the building details.</summary>
public sealed class BuildingDetailRow
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Details { get; init; } = "";
    public string Meta { get; init; } = "";
    public Color TitleColor { get; init; } = Color.FromArgb("#12433C");
    public bool CanEdit { get; init; }
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasMeta => !string.IsNullOrWhiteSpace(Meta);
}
