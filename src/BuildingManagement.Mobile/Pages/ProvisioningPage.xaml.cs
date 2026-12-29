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
                SummaryLabel.Text = "تعذر تحميل تقرير حسابات الانتظار.";
                return;
            }

            SummaryLabel.Text = $"إنشاء حسابات انتظار للسكان • المؤهل: {report.Eligible} • متبقٍ لإنشاء حساب انتظار: {report.Provisionable}";
            TotalAccountsLabel.Text = report.TotalAccounts.ToString();
            NonActiveAccountsLabel.Text = report.NonActiveAccounts.ToString();
            RemainingLabel.Text = report.Provisionable.ToString();
            MessageLabel.Text = report.Message;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Provisioning load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل تقرير حسابات الانتظار.";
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
                await DisplayAlertAsync("إنشاء حسابات انتظار", "الرجاء إدخال حجم دفعة صحيح.", "حسناً");
                return;
            }

            ProvisionButton.IsEnabled = false;
            ProvisionButton.Text = "جارٍ إنشاء الحسابات...";

            var result = await Task.Run(() => _api.ProvisionBatchAsync(_token, batchSize));
            if (result is null)
            {
                await DisplayAlertAsync("إنشاء حسابات انتظار", "تعذر إنشاء الدفعة.", "حسناً");
                return;
            }

            await DisplayAlertAsync("إنشاء حسابات انتظار",
                $"تم إنشاء: {result.Created}\nتم تخطي: {result.Skipped}\nالمتبقي: {result.Remaining}\n{result.Message}",
                "حسناً");

            await LoadReportAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Provision batch failed: {ex}");
            await DisplayAlertAsync("إنشاء حسابات انتظار", "حدث خطأ أثناء إنشاء الدفعة.", "حسناً");
        }
        finally
        {
            ProvisionButton.IsEnabled = true;
            ProvisionButton.Text = "إنشاء دفعة حسابات انتظار";
        }
    }

}
