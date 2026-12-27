using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class SystemHealthPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public SystemHealthPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadHealthAsync();
    }

    private async Task LoadHealthAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var health = await Task.Run(() => _api.GetSystemHealthAsync(_token));
            if (health is null)
            {
                SummaryLabel.Text = "تعذر تحميل حالة النظام.";
                return;
            }

            SummaryLabel.Text = $"حالة النظام • {health.Health.Status}";
            StatusLabel.Text = health.Health.Status;
            VersionLabel.Text = health.Health.Version;
            UptimeLabel.Text = health.Health.Uptime;
            DatabaseLabel.Text = health.Health.Database;
            LastCheckLabel.Text = health.Health.LastCheck;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"System health load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل حالة النظام.";
        }
    }

    private async void OnRefreshClicked(object? sender, EventArgs e) => await LoadHealthAsync();

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}
