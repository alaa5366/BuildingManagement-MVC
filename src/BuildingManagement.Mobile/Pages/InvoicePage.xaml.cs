using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class InvoicePage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public InvoicePage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<InvoiceRow> Rows { get; } = new();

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

            var page = await Task.Run(() => _api.GetInvoicesAsync(_token));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل الفواتير.";
                return;
            }

            SummaryLabel.Text = $"الفواتير • عدد الفواتير: {page.Invoices.Count} • الإجمالي: {page.Total.ToString("N2", CultureInfo.InvariantCulture)}";

            foreach (var invoice in page.Invoices)
                Rows.Add(new InvoiceRow(invoice));

            EmptyLabel.Text = "لا توجد فواتير متاحة في هذه الفترة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Invoice load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الفواتير.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnDownloadClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: InvoiceRow row }) return;

        try
        {
            var file = await Task.Run(() => _api.DownloadInvoiceAsync(_token, row.InvoiceNo));
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync("تحميل الفاتورة", "تعذر تحميل ملف الفاتورة.", "حسناً");
                return;
            }

            var fileName = $"Invoice_{row.InvoiceNo}.pdf";
            var cachePath = Path.Combine(FileSystem.CacheDirectory, fileName);
            await File.WriteAllBytesAsync(cachePath, file.Bytes);
            await Launcher.Default.OpenAsync(new OpenFileRequest
            {
                File = new ReadOnlyFile(cachePath)
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Invoice download failed: {ex}");
            await DisplayAlertAsync("تحميل الفاتورة", "تعذر فتح ملف الفاتورة.", "حسناً");
        }
    }

    private async void OnVerifyClicked(object? sender, EventArgs e)
    {
        var invoiceNo = await DisplayPromptAsync("تحقق من فاتورة", "أدخل رقم الفاتورة");
        if (string.IsNullOrWhiteSpace(invoiceNo)) return;

        try
        {
            // Open public verification page in browser (no auth needed)
            var url = $"https://building-management.runasp.net/Invoice/Verify?invoiceNo={Uri.EscapeDataString(invoiceNo.Trim())}";
            await Launcher.Default.OpenAsync(url);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Invoice verify failed: {ex}");
            await DisplayAlertAsync("تحقق من فاتورة", "تعذر فتح صفحة التحقق.", "حسناً");
        }
    }

    // Helper wrappers to keep async event handlers clean.
    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One invoice row.</summary>
public sealed class InvoiceRow(MobileInvoiceDto invoice)
{
    public string InvoiceNo => invoice.InvoiceNo;
    public string Amount => invoice.Amount.ToString("N2", CultureInfo.InvariantCulture);
    public string MonthLabel => invoice.MonthLabel;
    public string Status => invoice.Status;
    public string Date => invoice.IssueDate;
    public string Location => $"{invoice.BuildingName} • شقة {invoice.ApartmentNumber}";
}
