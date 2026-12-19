using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PaymentsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public PaymentsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PaymentRow> Rows { get; } = new();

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
            var profile = await Task.Run(() => _api.GetMeAsync(_token));
            if (profile is null) throw new UnauthorizedAccessException();
            if (!string.Equals(profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                SummaryLabel.Text = "هذه الصفحة لمسؤول المنصة فقط.";
                Rows.Clear();
                return;
            }

            var result = await Task.Run(() => _api.GetSaasPaymentsAsync(_token));
            Rows.Clear();
            if (result is null)
            {
                SummaryLabel.Text = "تعذر تحميل المدفوعات.";
                return;
            }
            foreach (var item in result.Items) Rows.Add(new PaymentRow(item));
            SummaryLabel.Text = $"مدفوعات بانتظار المراجعة: {result.Items.Count}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Payments load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل المدفوعات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnReviewClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PaymentRow row }) return;
        var decision = await DisplayActionSheetAsync(
            $"مراجعة دفعة {row.Title}", "إلغاء", null, "اعتماد الدفع", "رفض الدفع");
        if (decision is not ("اعتماد الدفع" or "رفض الدفع")) return;
        var approve = decision == "اعتماد الدفع";
        var notes = await DisplayPromptAsync(
            approve ? "اعتماد الدفع" : "رفض الدفع",
            "ملاحظات المراجعة (اختياري)", maxLength: 1000);
        if (notes is null) return;
        if (!await DisplayAlertAsync("تأكيد المراجعة",
            approve
                ? "سيتم اعتماد الدفع وتفعيل/تجديد الاشتراك والترخيص. متابعة؟"
                : "سيتم رفض الدفع دون تغيير الاشتراك. متابعة؟",
            approve ? "اعتماد" : "رفض", "إلغاء")) return;
        try
        {
            var reviewed = await Task.Run(() => _api.ReviewSaasPaymentAsync(
                _token, row.PaymentId, new MobileSaasPaymentReviewRequest(approve, notes)));
            await DisplayAlertAsync("مراجعة المدفوعات",
                reviewed ? (approve ? "تم اعتماد الدفع وتفعيل الاشتراك." : "تم رفض الدفع.") : "تعذر إتمام المراجعة.",
                "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Payment review failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("مراجعة المدفوعات"), MobileStrings.T("تعذر إتمام المراجعة."), "حسناً");
        }
    }

    private async void OnProofClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PaymentRow row }) return;
        try
        {
            var file = await Task.Run(() => _api.DownloadSaasPaymentProofAsync(_token, row.PaymentId));
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("الإثبات"), MobileStrings.T("ملف الإثبات غير متاح."), "حسناً");
                return;
            }
            var extension = file.ContentType.Contains("pdf", StringComparison.OrdinalIgnoreCase) ? ".pdf"
                : file.ContentType.Contains("png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
            var path = Path.Combine(FileSystem.CacheDirectory, $"payment-proof-{row.PaymentId:N}{extension}");
            await File.WriteAllBytesAsync(path, file.Bytes);
            await Share.Default.RequestAsync(new ShareFileRequest("إثبات الدفع", new ShareFile(path, file.ContentType)));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Payment proof failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الإثبات"), MobileStrings.T("تعذر تنزيل الإثبات."), "حسناً");
        }
    }
}

/// <summary>One pending SaaS payment.</summary>
public sealed class PaymentRow
{
    public PaymentRow(MobileSaasPaymentDto item)
    {
        PaymentId = item.PaymentId;
        Title = item.TenantName;
        Amount = item.Amount.ToString("N2", CultureInfo.InvariantCulture) + " " + item.CurrencyCode;
        Details = $"{item.Method} • {item.BillingCycle} • {item.TenantKey}";
        Meta = (string.IsNullOrWhiteSpace(item.ExternalReference) ? "" : "مرجع: " + item.ExternalReference + " • ")
            + "أُرسلت: " + item.SubmittedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
        HasProof = item.HasProof;
    }

    public Guid PaymentId { get; }
    public string Title { get; }
    public string Amount { get; }
    public string Details { get; }
    public string Meta { get; }
    public bool HasProof { get; }
}
