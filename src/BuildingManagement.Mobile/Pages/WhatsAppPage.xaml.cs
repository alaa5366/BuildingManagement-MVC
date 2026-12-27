using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class WhatsAppPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public WhatsAppPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<WhatsAppTemplateRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadTemplatesAsync();
    }

    private async Task LoadTemplatesAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var page = await Task.Run(() => _api.GetWhatsAppTemplatesAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل قوالب واتساب.";
                return;
            }

            SummaryLabel.Text = $"قوالب واتساب • العدد: {page.Templates.Count}";

            foreach (var t in page.Templates)
                Rows.Add(new WhatsAppTemplateRow(t));

            EmptyLabel.Text = "لا توجد قوالب واتساب متاحة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"WhatsApp load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل قوالب واتساب.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadTemplatesAsync();

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One WhatsApp template row.</summary>
public sealed class WhatsAppTemplateRow(MobileWhatsAppTemplateDto t)
{
    public string Id => t.Id;
    public string Name => t.Name;
    public string Message => t.Message;
    public bool Active => t.Active;
    public string ActiveStatus => Active ? "نشط" : "متوقف";
    public string ActiveColor => Active ? "#176B5B" : "#B42318";
}
