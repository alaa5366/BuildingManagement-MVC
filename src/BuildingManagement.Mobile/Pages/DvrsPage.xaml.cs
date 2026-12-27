using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class DvrsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public DvrsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<DvrRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadDvrsAsync();
    }

    private async Task LoadDvrsAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var page = await Task.Run(() => _api.GetDvrsAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل أجهزة DVR.";
                return;
            }

            SummaryLabel.Text = $"أجهزة DVR • العدد: {page.Dvrs.Count}";

            foreach (var dvr in page.Dvrs)
                Rows.Add(new DvrRow(dvr));

            EmptyLabel.Text = "لا توجد أجهزة DVR مسجلة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"DVRs load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل أجهزة DVR.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadDvrsAsync();

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One DVR row.</summary>
public sealed class DvrRow(MobileDvrDto dvr)
{
    public string DvrId => dvr.DvrId;
    public string Name => dvr.Name;
    public string IpAddress => dvr.IpAddress;
    public bool IsOnline => dvr.IsOnline;
    public string DvrStatus => IsOnline ? "متصل" : "غير متصل";
    public string DvrColor => IsOnline ? "#176B5B" : "#B42318";
}
