using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

/// <summary>
/// Live camera streams: lists the active cameras and resolves a short-lived,
/// authenticated HLS URL that can be shared or opened in an external player.
/// </summary>
public partial class LiveCamerasPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public LiveCamerasPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<LiveCameraRow> Rows { get; } = new();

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
            var devices = await Task.Run(() => _api.GetDvrDevicesAsync(_token));
            Rows.Clear();
            if (devices is null)
            {
                SummaryLabel.Text = "تعذر تحميل الكاميرات.";
                return;
            }
            foreach (var device in devices.Items.Where(item => item.IsActive))
                foreach (var camera in device.Cameras.Where(item => item.IsActive))
                    Rows.Add(new LiveCameraRow(camera.Id, camera.Name, device.Name, camera.Channel));
            SummaryLabel.Text = Rows.Count == 0
                ? "لا توجد كاميرات نشطة."
                : $"كاميرات نشطة: {Rows.Count} — الرابط صالح 30 دقيقة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Live cameras load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الكاميرات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnWatchClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: LiveCameraRow row }) return;
        await Navigation.PushAsync(new CameraPlayerPage(_api, row.Id, row.Title));
    }

    private async void OnStreamClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: LiveCameraRow row }) return;
        try
        {
            var result = await Task.Run(() => _api.GetCameraHlsAsync(_token, row.Id));
            if (result is null)
            {
                await DisplayAlertAsync(MobileStrings.T("البث المباشر"), MobileStrings.T("تعذر إنشاء رابط البث."), "حسناً");
                return;
            }
            var absolute = new Uri(new Uri(MobileApiSettings.BaseUrl), result.HlsUrl).AbsoluteUri;
            var choice = await DisplayActionSheetAsync(result.Name, "إلغاء", null,
                "نسخ الرابط", "مشاركة الرابط", "فتح خارجياً");
            switch (choice)
            {
                case "نسخ الرابط":
                    await Clipboard.Default.SetTextAsync(absolute);
                    await DisplayAlertAsync(MobileStrings.T("البث المباشر"), MobileStrings.T("تم نسخ الرابط (صالح 30 دقيقة)."), "حسناً");
                    break;
                case "مشاركة الرابط":
                    await Share.Default.RequestAsync(new ShareTextRequest(absolute, "بث الكاميرا"));
                    break;
                case "فتح خارجياً":
                    await Launcher.Default.OpenAsync(absolute);
                    break;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Stream link failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("البث المباشر"), MobileStrings.T("تعذر إنشاء رابط البث. تحقق من تفعيل ميزة الكاميرات والبث."), "حسناً");
        }
    }
}

/// <summary>One active camera.</summary>
public sealed class LiveCameraRow
{
    public LiveCameraRow(string id, string name, string deviceName, int channel)
    {
        Id = id;
        Title = name;
        Details = $"{deviceName} • القناة {channel}";
    }

    public string Id { get; }
    public string Title { get; }
    public string Details { get; }
}
