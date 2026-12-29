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
        var invoiceNo = await DisplayPromptAsync(MobileStrings.T("تحقق من فاتورة"), MobileStrings.T("أدخل رقم الفاتورة"));
        if (string.IsNullOrWhiteSpace(invoiceNo)) return;
        await LoadInvoiceQrAsync(invoiceNo.Trim());
    }

    private async void OnQrClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: InvoiceRow row }) return;
        await LoadInvoiceQrAsync(row.InvoiceNo);
    }

    private async Task LoadInvoiceQrAsync(string invoiceNo)
    {
        try
        {
            var result = await _api.GetIssuedInvoiceQrAsync(_token, invoiceNo);
            if (result is null) throw new InvalidOperationException("Invoice verification QR unavailable.");
            var bytes = Convert.FromBase64String(result.QrBase64);
            var image = new Image { Source = ImageSource.FromStream(() => new MemoryStream(bytes)), Aspect = Aspect.AspectFit, HeightRequest = 260 };
            var url = new Label { Text = result.VerificationUrl, FontSize = 11, LineBreakMode = LineBreakMode.CharacterWrap, TextColor = Color.FromArgb("#344740") };
            var copy = new Button { Text = MobileStrings.T("نسخ رابط التحقق"), BackgroundColor = Color.FromArgb("#176B5B"), TextColor = Colors.White };
            var open = new Button { Text = MobileStrings.T("فتح صفحة التحقق"), BackgroundColor = Color.FromArgb("#E7F4ED"), TextColor = Color.FromArgb("#176B5B") };
            var close = new Button { Text = MobileStrings.T("إغلاق"), BackgroundColor = Color.FromArgb("#E8ECEA"), TextColor = Color.FromArgb("#344740") };
            var modal = new ContentPage { Title = MobileStrings.T("QR التحقق من الفاتورة"), FlowDirection = MobileLocalization.Direction,
                Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 12,
                    Children = { new Label { Text = MobileStrings.T("QR التحقق من الفاتورة"), FontSize = 20, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center }, image, url, copy, open, close } } } };
            copy.Clicked += async (_, _) => { await Clipboard.Default.SetTextAsync(result.VerificationUrl); await DisplayAlertAsync(MobileStrings.T("التحقق من الفاتورة"), MobileStrings.T("تم نسخ رابط التحقق."), "حسناً"); };
            open.Clicked += async (_, _) => await Launcher.Default.OpenAsync(new Uri(result.VerificationUrl));
            close.Clicked += async (_, _) => await Navigation.PopModalAsync();
            await Navigation.PushModalAsync(modal);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Invoice QR verification failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تحقق من فاتورة"), MobileStrings.T("تعذر إنشاء رابط التحقق. تأكد من رقم الفاتورة وصلاحية حسابك."), "حسناً");
        }
    }
    // Helper wrappers to keep async event handlers clean.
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
