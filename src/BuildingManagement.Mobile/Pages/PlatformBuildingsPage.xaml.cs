using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PlatformBuildingsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private int _page = 1;

    public PlatformBuildingsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<BuildingListRow> Rows { get; } = new();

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
                SummaryLabel.Text = "هذه الوظيفة متاحة لمسؤول المنصة فقط.";
                Rows.Clear();
                return;
            }

            var result = await Task.Run(() => _api.GetSuperAdminBuildingsAsync(_token, _page, 25));
            Rows.Clear();
            if (result is null)
            {
                SummaryLabel.Text = "تعذر تحميل قائمة العمارات.";
                return;
            }
            SummaryLabel.Text = $"إجمالي العمارات: {result.Total} • الصفحة {result.Page} من {Math.Max(1, result.TotalPages)}";
            foreach (var building in result.Items) Rows.Add(new BuildingListRow(building));
            PrevButton.IsVisible = result.Page > 1;
            NextButton.IsVisible = result.Page < result.TotalPages;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Platform buildings failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل قائمة العمارات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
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

    private async void OnCreateClicked(object? sender, EventArgs e)
    {
        var name = await DisplayPromptAsync(MobileStrings.T("إنشاء عمارة"), MobileStrings.T("اسم العمارة"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var number = await DisplayPromptAsync(MobileStrings.T("رقم العمارة"), MobileStrings.T("اختياري بصيغة BLD-001"));
        var whatsapp = await DisplayPromptAsync(MobileStrings.T("واتساب الإدارة"), MobileStrings.T("رقم دولي بالأرقام مع + اختياري"));
        if (string.IsNullOrWhiteSpace(whatsapp)) return;
        var logo = await DisplayPromptAsync(MobileStrings.T("شعار العمارة"), MobileStrings.T("رابط صورة اختياري"));
        var expenses = await DisplayAlertAsync(MobileStrings.T("التصنيفات الافتراضية"), MobileStrings.T("إنشاء تصنيفات المصروفات الافتراضية؟"), "نعم", "لا");
        var revenues = await DisplayAlertAsync(MobileStrings.T("التصنيفات الافتراضية"), MobileStrings.T("إنشاء تصنيفات الإيرادات الافتراضية؟"), "نعم", "لا");
        try
        {
            var created = await Task.Run(() => _api.CreateSuperAdminBuildingAsync(_token,
                new MobileSuperAdminBuildingCreateRequest(name.Trim(), number, whatsapp.Trim(), logo, expenses, revenues)));
            if (created is null)
            {
                await DisplayAlertAsync(MobileStrings.T("إنشاء العمارة"), MobileStrings.T("تعذر إنشاء العمارة. راجع الاسم ورقم العمارة وواتساب الإدارة."), "حسناً");
                return;
            }
            await DisplayAlertAsync("تم إنشاء العمارة",
                $"{created.Name}\nرقم العمارة: {created.BuildingNumber}\n\nيتم إنشاء حساب مسؤول العمارة وإسناد صلاحياته من إدارة الحسابات بشكل منفصل.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create building failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إنشاء العمارة"), MobileStrings.T("تعذر إنشاء العمارة."), "حسناً");
        }
    }

    private async void OnManageClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingListRow row }) return;
        await Navigation.PushAsync(new PlatformBuildingDetailsPage(_api, row.Id));
    }
}

/// <summary>One building in the platform list.</summary>
public sealed class BuildingListRow
{
    public BuildingListRow(MobileSuperAdminBuildingSummary building)
    {
        Id = building.Id;
        Title = building.Name;
        Details = $"رقم العمارة: {building.BuildingNumber}\nالأدوار: {building.FloorsCount} • الشقق: {building.ApartmentsCount}";
        Meta = string.IsNullOrWhiteSpace(building.AdminWhatsapp) ? "" : "واتساب الإدارة: " + building.AdminWhatsapp;
    }

    public string Id { get; }
    public string Title { get; }
    public string Details { get; }
    public string Meta { get; }
    public bool HasMeta => !string.IsNullOrWhiteSpace(Meta);
}
