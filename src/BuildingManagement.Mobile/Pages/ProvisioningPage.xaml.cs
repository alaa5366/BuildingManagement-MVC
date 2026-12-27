using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class ProvisioningPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public ProvisioningPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadReportAsync();
    }

    private async Task LoadReportAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var report = await Task.Run(() => _api.GetProvisioningReportAsync(_token));
            if (report is null)
            {
                SummaryLabel.Text = "تعذر تحميل تقرير التفعيل.";
                return;
            }

            SummaryLabel.Text = $"تفعيل حسابات السكان • تم إنشاء: {report.Created} • متبقٍ: {report.RemainingProvisionable}";
            CreatedLabel.Text = report.Created.ToString();
            SkippedLabel.Text = report.Skipped.ToString();
            RemainingLabel.Text = report.RemainingProvisionable.ToString();
            MessageLabel.Text = report.Message;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Provisioning load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل تقرير التفعيل.";
        }
    }

    private async void OnProvisionClicked(object? sender, EventArgs e)
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();

            var batchSizeText = BatchSizeEntry.Text?.Trim() ?? "25";
            if (!int.TryParse(batchSizeText, out var batchSize) || batchSize <= 0)
            {
                await DisplayAlertAsync("تفعيل حسابات", "الرجاء إدخال حجم دفعة صحيح.", "حسناً");
                return;
            }

            ProvisionButton.IsEnabled = false;
            ProvisionButton.Text = "جارٍ التفعيل...";

            var result = await Task.Run(() => _api.ProvisionBatchAsync(_token, batchSize));
            if (result is null)
            {
                await DisplayAlertAsync("تفعيل حسابات", "تعذر تفعيل الدفعة.", "حسناً");
                return;
            }

            await DisplayAlertAsync("تفعيل حسابات",
                $"تم إنشاء: {result.Created}\nتم تخطي: {result.Skipped}\nالمتبقي: {result.Remaining}\n{result.Message}",
                "حسناً");

            await LoadReportAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Provision batch failed: {ex}");
            await DisplayAlertAsync("تفعيل حسابات", "حدث خطأ أثناء تفعيل الدفعة.", "حسناً");
        }
        finally
        {
            ProvisionButton.IsEnabled = true;
            ProvisionButton.Text = "تفعيل دفعة جديدة";
        }
    }

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}
