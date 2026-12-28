using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class ApplicationLogsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private int _currentPage = 1;
    private const int PageSize = 50;
    private int _total;
    private string? _levelFilter;
    private string? _searchFilter;

    public ApplicationLogsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<LogEntryRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadLogsAsync();
    }

    private async Task LoadLogsAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var page = await Task.Run(() => _api.GetApplicationLogsAsync(_token, _currentPage, PageSize, _levelFilter, _searchFilter));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل السجلات.";
                return;
            }

            _total = page.Total;
            _currentPage = page.Page;
            SummaryLabel.Text = $"السجلات • الإجمالي: {_total}";
            PageLabel.Text = $"صفحة {_currentPage} من {Math.Max(1, (int)Math.Ceiling(_total / (double)PageSize))}";
            PreviousButton.IsEnabled = _currentPage > 1;
            NextButton.IsEnabled = _currentPage * PageSize < _total;

            foreach (var log in page.Logs)
                Rows.Add(new LogEntryRow(log));

            EmptyLabel.Text = "لا توجد سجلات متاحة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Logs load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل السجلات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadLogsAsync();

    private async void OnPreviousPageClicked(object? sender, EventArgs e)
    {
        if (_currentPage <= 1) return;
        _currentPage--;
        await LoadLogsAsync();
    }

    private async void OnNextPageClicked(object? sender, EventArgs e)
    {
        if (_currentPage * PageSize >= _total) return;
        _currentPage++;
        await LoadLogsAsync();
    }

    private async void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        _searchFilter = e.NewTextValue?.Trim();
        _currentPage = 1;
        await LoadLogsAsync();
    }

    private async void OnLevelChanged(object? sender, EventArgs e)
    {
        var selected = LevelPicker.SelectedItem?.ToString();
        _levelFilter = string.IsNullOrWhiteSpace(selected) || selected == "الكل" ? null : selected;
        _currentPage = 1;
        await LoadLogsAsync();
    }

}

/// <summary>One log entry row.</summary>
public sealed class LogEntryRow(MobileLogEntryDto log)
{
    public string Level => log.Level;
    public string LevelColor => log.Level.Equals("Error", System.StringComparison.OrdinalIgnoreCase)
        ? "#B42318"
        : log.Level.Equals("Warning", System.StringComparison.OrdinalIgnoreCase)
            ? "#D97706"
            : "#176B5B";
    public string Message => log.Message;
    public string Source => log.Source;
    public string Timestamp => log.Timestamp.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
}
