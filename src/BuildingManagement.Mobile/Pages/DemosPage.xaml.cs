using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class DemosPage : ContentPage
{
    private static readonly string[] StatusChoices = { "جديد", "تم التواصل", "مؤهل", "مغلق", "غير مرغوب" };
    private readonly MobileApiClient _api;
    private string _token = "";
    private int _page = 1;

    public DemosPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<DemoRow> Rows { get; } = new();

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

            var result = await Task.Run(() => _api.GetSuperAdminDemoRequestsAsync(_token, page: _page, pageSize: 25));
            Rows.Clear();
            if (result is null)
            {
                SummaryLabel.Text = "تعذر تحميل طلبات العروض.";
                return;
            }
            SummaryLabel.Text = $"الإجمالي: {result.Total} طلب • الصفحة {result.Page}";
            foreach (var item in result.Items) Rows.Add(new DemoRow(item));
            PrevButton.IsVisible = result.Page > 1;
            NextButton.IsVisible = result.Page * result.PageSize < result.Total;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Demos load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل طلبات العروض.";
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

    private async void OnUpdateStatusClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: DemoRow row }) return;
        var selected = await DisplayActionSheetAsync(MobileStrings.T("حالة الطلب"), "إلغاء", null, StatusChoices);
        var index = Array.IndexOf(StatusChoices, selected);
        if (index < 0) return;
        try
        {
            var updated = await Task.Run(() => _api.UpdateSuperAdminDemoRequestStatusAsync(
                _token, row.Id, new MobileDemoRequestStatusRequest((byte)index)));
            if (updated is null) await DisplayAlertAsync(MobileStrings.T("طلبات العروض"), MobileStrings.T("تعذر تحديث حالة الطلب."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Demo status update failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("طلبات العروض"), MobileStrings.T("تعذر تحديث حالة الطلب."), "حسناً");
        }
    }
}

/// <summary>One demo request.</summary>
public sealed class DemoRow
{
    public DemoRow(MobileDemoRequestDto item)
    {
        Id = item.Id;
        Name = item.Name;
        Status = item.Status switch
        {
            0 => "جديد",
            1 => "تم التواصل",
            2 => "مؤهل",
            3 => "مغلق",
            4 => "غير مرغوب",
            _ => "غير معروف"
        };
        StatusColor = item.Status switch
        {
            0 => "#176B5B",
            1 => "#B54708",
            2 => "#067647",
            3 => "#71808A",
            _ => "#B42318"
        };
        Details = $"{item.Organization}\n{item.Email}\n{item.Phone}\nعدد العمارات: {item.BuildingCountRange}";
        Meta = "تاريخ الطلب: " + item.SubmittedAtUtc.ToLocalTime().ToString("g");
    }

    public Guid Id { get; }
    public string Name { get; }
    public string Status { get; }
    public string StatusColor { get; }
    public string Details { get; }
    public string Meta { get; }
}
