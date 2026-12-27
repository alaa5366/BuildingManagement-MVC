using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PresencePage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public PresencePage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PresenceRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadPresenceAsync();
    }

    private async Task LoadPresenceAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var page = await Task.Run(() => _api.GetPresenceAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل سجلات الحضور.";
                return;
            }

            SummaryLabel.Text = $"الحضور • العدد: {page.Presences.Count}";

            foreach (var p in page.Presences)
                Rows.Add(new PresenceRow(p));

            EmptyLabel.Text = "لا توجد سجلات حضور متاحة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Presence load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل سجلات الحضور.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadPresenceAsync();

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One presence row.</summary>
public sealed class PresenceRow(MobilePresenceDto p)
{
    public string ApartmentId => p.ApartmentId;
    public string ApartmentNumber => p.ApartmentNumber;
    public string ResidentName => p.ResidentName;
    public bool IsPresent => p.IsPresent;
    public string PresenceStatus => IsPresent ? "حاضر" : "غائب";
    public string PresenceColor => IsPresent ? "#176B5B" : "#B42318";
    public string LastSeen => p.LastSeen?.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) ?? "غير معروف";
}
