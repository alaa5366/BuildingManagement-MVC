using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class QrAccessPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public QrAccessPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<QrAccessRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadLinksAsync();
    }

    private async Task LoadLinksAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var page = await Task.Run(() => _api.GetQrAccessLinksAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل أكواد الوصول.";
                return;
            }

            SummaryLabel.Text = $"أكواد الوصول • العدد: {page.Links.Count}";

            foreach (var link in page.Links)
                Rows.Add(new QrAccessRow(link));

            EmptyLabel.Text = "لا توجد أكواد وصول نشطة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"QR access load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل أكواد الوصول.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadLinksAsync();

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One QR access row.</summary>
public sealed class QrAccessRow(MobileQrAccessDto link)
{
    public string LinkId => link.LinkId;
    public string ApartmentNumber => link.ApartmentNumber;
    public string ResidentName => link.ResidentName;
    public string ExpiresAt => link.ExpiresAt;
    public bool IsActive => link.IsActive;
    public string AccessStatus => IsActive ? "نشط" : "منتهي";
    public string AccessColor => IsActive ? "#176B5B" : "#B42318";
}
