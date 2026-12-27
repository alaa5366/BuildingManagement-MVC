using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class HelpPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public HelpPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<HelpTopicRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadTopicsAsync();
    }

    private async Task LoadTopicsAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var page = await Task.Run(() => _api.GetHelpTopicsAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل موضوعات المساعدة.";
                return;
            }

            SummaryLabel.Text = $"المساعدة • العدد: {page.Topics.Count}";

            foreach (var topic in page.Topics)
                Rows.Add(new HelpTopicRow(topic, OnUrlTapped));

            EmptyLabel.Text = "لا توجد موضوعات مساعدة متاحة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Help load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل موضوعات المساعدة.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadTopicsAsync();

    private async void OnUrlTapped(HelpTopicRow row)
    {
        if (!string.IsNullOrWhiteSpace(row.Url))
        {
            try
            {
                await Launcher.Default.OpenAsync(row.Url);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Help URL open failed: {ex}");
                await DisplayAlertAsync("مساعدة", "تعذر فتح الرابط.", "حسناً");
            }
        }
    }

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One help topic row.</summary>
public sealed class HelpTopicRow(MobileHelpTopicDto topic, Action<HelpTopicRow> onUrlTapped)
{
    public string Id => topic.Id;
    public string Title => topic.Title;
    public string Category => topic.Category;
    public string Content => topic.Content;
    public string? Url => topic.Url;
    public Action<HelpTopicRow> OnUrlTapped => onUrlTapped;
}
