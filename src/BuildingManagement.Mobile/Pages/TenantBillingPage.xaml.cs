using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class TenantBillingPage : ContentPage
{
    private static readonly string[] CycleChoices =
        { "شهري", "ربع سنوي", "نصف سنوي", "سنوي" };
    private static readonly string[] CycleValues =
        { "Monthly", "Quarterly", "SemiAnnual", "Annual" };
    private static readonly string[] MethodChoices =
        { "تحويل بنكي", "نقدي", "محفظة إلكترونية", "أخرى" };
    private static readonly string[] MethodValues =
        { "BankTransfer", "Cash", "Wallet", "Other" };

    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileTenantBillingSummaryDto? _summary;

    public TenantBillingPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<TenantPaymentRow> Rows { get; } = new();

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
            _summary = await Task.Run(() => _api.GetTenantBillingAsync(_token));
            Rows.Clear();
            if (_summary is null)
            {
                SummaryLabel.Text = "هذه الصفحة متاحة لمالك المستأجر أو مدير الفوترة فقط.";
                TenantLabel.Text = "الاشتراكات";
                SubmitPaymentButton.IsVisible = false;
                StartSubscriptionButton.IsVisible = false;
                return;
            }
            TenantLabel.Text = _summary.TenantName;
            SummaryLabel.Text =
                $"{_summary.PlanName} • {_summary.SubscriptionStatus} • {_summary.BillingCycle} • " +
                $"ينتهي: {_summary.PeriodEndUtc:dd/MM/yyyy} • الحالي: " +
                $"{_summary.CurrentPrice.ToString("N2", CultureInfo.InvariantCulture)} {_summary.CurrencyCode}" +
                (_summary.TrialEndsAtUtc.HasValue ? $" • تجربة حتى {_summary.TrialEndsAtUtc.Value:dd/MM/yyyy}" : "");
            foreach (var item in _summary.Payments) Rows.Add(new TenantPaymentRow(item));
            SubmitPaymentButton.IsVisible = true;
            StartSubscriptionButton.IsVisible = _summary.AvailablePlans.Count > 0;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Tenant billing load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات الاشتراك.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnSubmitPaymentClicked(object? sender, EventArgs e)
    {
        if (_summary is null) return;
        var cycleChoice = await DisplayActionSheetAsync(MobileStrings.T("دورة الدفع"), "إلغاء", null, CycleChoices);
        var cycleIndex = Array.IndexOf(CycleChoices, cycleChoice);
        if (cycleIndex < 0) return;
        var methodChoice = await DisplayActionSheetAsync(MobileStrings.T("طريقة الدفع"), "إلغاء", null, MethodChoices);
        var methodIndex = Array.IndexOf(MethodChoices, methodChoice);
        if (methodIndex < 0) return;
        var reference = await DisplayPromptAsync(MobileStrings.T("مرجع الدفع"), MobileStrings.T("رقم العملية أو الملاحظة (اختياري)"));
        if (reference is null) return;
        var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "اختر إثبات الدفع (PNG أو JPEG أو PDF)" });
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenReadAsync();
            var uploaded = await Task.Run(() => _api.SubmitTenantPaymentAsync(
                _token, CycleValues[cycleIndex], MethodValues[methodIndex], reference, stream, file.FileName));
            await DisplayAlertAsync("الاشتراكات",
                uploaded
                    ? "تم إرسال إثبات الدفع. سيبقى الاشتراك كما هو حتى تعتمده المنصة."
                    : "تعذر إرسال إثبات الدفع.",
                "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Submit tenant payment failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الاشتراكات"), MobileStrings.T("تعذر إرسال إثبات الدفع. تحقق من نوع الملف وحجمه."), "حسناً");
        }
    }

    private async void OnStartSubscriptionClicked(object? sender, EventArgs e)
    {
        if (_summary is null || _summary.AvailablePlans.Count == 0) return;
        var planLabels = _summary.AvailablePlans
            .Select(item => $"{item.Name} • {item.MonthlyPrice.ToString("N2", CultureInfo.InvariantCulture)} {item.CurrencyCode}/شهر")
            .ToArray();
        var selectedPlan = await DisplayActionSheetAsync(MobileStrings.T("اختر الخطة"), "إلغاء", null, planLabels);
        var planIndex = Array.IndexOf(planLabels, selectedPlan);
        if (planIndex < 0) return;
        var cycleChoice = await DisplayActionSheetAsync(MobileStrings.T("دورة الدفع"), "إلغاء", null, CycleChoices);
        var cycleIndex = Array.IndexOf(CycleChoices, cycleChoice);
        if (cycleIndex < 0) return;
        try
        {
            await Task.Run(() => _api.StartTenantSubscriptionAsync(_token,
                new MobileTenantSubscriptionStartRequest(_summary.AvailablePlans[planIndex].PlanId, CycleValues[cycleIndex])));
            await DisplayAlertAsync("الاشتراكات",
                "تم إنشاء اشتراك بديل. أرسل إثبات الدفع؛ يبقى الوصول للقراءة فقط حتى تعتمده المنصة.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Start tenant subscription failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الاشتراكات"), MobileStrings.T("تعذر بدء اشتراك جديد."), "حسناً");
        }
    }

    private async void OnProofClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: TenantPaymentRow row } || row.ProofId is not Guid proofId) return;
        try
        {
            var file = await Task.Run(() => _api.DownloadTenantProofAsync(_token, proofId));
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("الإثبات"), MobileStrings.T("ملف الإثبات غير متاح."), "حسناً");
                return;
            }
            var extension = file.ContentType.Contains("pdf", StringComparison.OrdinalIgnoreCase) ? ".pdf"
                : file.ContentType.Contains("png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".jpg";
            var path = Path.Combine(FileSystem.CacheDirectory, $"tenant-proof-{proofId:N}{extension}");
            await File.WriteAllBytesAsync(path, file.Bytes);
            await Share.Default.RequestAsync(new ShareFileRequest("إثبات الدفع", new ShareFile(path, file.ContentType)));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Tenant proof download failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الإثبات"), MobileStrings.T("تعذر تنزيل الإثبات."), "حسناً");
        }
    }
}

/// <summary>One tenant payment entry.</summary>
public sealed class TenantPaymentRow
{
    public TenantPaymentRow(MobileTenantPaymentDto item)
    {
        Title = $"{item.Amount.ToString("N2", CultureInfo.InvariantCulture)} {item.CurrencyCode}";
        Amount = item.Status;
        Details = $"{item.Method} • {item.BillingCycle}" +
            (string.IsNullOrWhiteSpace(item.ExternalReference) ? "" : " • مرجع: " + item.ExternalReference);
        Meta = "أُرسل: " + item.SubmittedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm")
            + (item.ReviewedAtUtc.HasValue ? " • روجع: " + item.ReviewedAtUtc.Value.ToLocalTime().ToString("dd/MM/yyyy HH:mm") : "");
        ProofId = item.PaymentProofId;
    }

    public string Title { get; }
    public string Amount { get; }
    public string Details { get; }
    public string Meta { get; }
    public Guid? ProofId { get; }
    public bool HasProof => ProofId.HasValue;
}
