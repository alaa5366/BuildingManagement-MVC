using BuildingManagement.Mobile.Services;
using CommunityToolkit.Maui.Views;

namespace BuildingManagement.Mobile.Pages;

/// <summary>Plays one camera HLS stream through the authenticated mobile proxy.</summary>
public partial class CameraPlayerPage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly string _cameraId;
    private readonly string _cameraName;
    private string _token = "";

    public CameraPlayerPage(MobileApiClient api, string cameraId, string cameraName)
    {
        InitializeComponent();
        _api = api;
        _cameraId = cameraId;
        _cameraName = cameraName;
        CameraLabel.Text = cameraName;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await StartAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Player.Stop();
    }

    private async Task StartAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();
            var result = await Task.Run(() => _api.GetCameraHlsAsync(_token, _cameraId));
            if (result is null)
            {
                SummaryLabel.Text = "تعذر إنشاء رابط البث.";
                return;
            }
            var absolute = new Uri(new Uri(MobileApiSettings.BaseUrl), result.HlsUrl).AbsoluteUri;
            SummaryLabel.Text = _cameraName + " • بث مباشر";
            Player.Source = MediaSource.FromUri(absolute);
            Player.Play();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Camera player failed: {ex}");
            SummaryLabel.Text = "تعذر تجهيز البث. تحقق من إعداد الكاميرات والبث.";
        }
    }
}
