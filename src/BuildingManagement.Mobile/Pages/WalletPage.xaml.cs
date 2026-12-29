using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class WalletPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private bool IsResident => string.Equals(_profile?.Role, "resident", StringComparison.OrdinalIgnoreCase);
    private bool IsAdmin => string.Equals(_profile?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    private bool HasPermission(string permission) =>
        _profile?.Permissions.Contains(permission, StringComparer.OrdinalIgnoreCase) == true;

    // Resident statement filters.
    private string? _fromMonth, _toMonth, _type, _status;
    private int _page = 1;
    private bool _hasMore;

    public WalletPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<WalletRow> Rows { get; } = new();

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
            _profile = await Task.Run(() => _api.GetMeAsync(_token));
            if (_profile is null) throw new UnauthorizedAccessException();

            FilterButton.IsVisible = IsResident;
            DepositButton.IsVisible = IsResident;
            InvoiceButton.IsVisible = IsResident;

            Rows.Clear();
            _page = 1;
            if (IsResident) await LoadStatementAsync(reset: true);
            else if (IsAdmin) await LoadAdminAsync();
            else
            {
                SummaryLabel.Text = "هذه المحفظة غير متاحة لهذا الدور.";
                EmptyLabel.Text = "هذه المحفظة غير متاحة لهذا الدور.";
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Wallet load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل المحفظة.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    // ---------------- Resident statement ----------------
    private async Task LoadStatementAsync(bool reset)
    {
        var wallet = await Task.Run(() => _api.GetResidentWalletAsync(
            _token, _fromMonth, _toMonth, _type, _status, _page, 20));
        if (wallet is null)
        {
            if (reset) SummaryLabel.Text = "بيانات المحفظة غير متاحة.";
            return;
        }
        if (reset)
        {
            Rows.Clear();
            SummaryLabel.Text = $"الرصيد: {wallet.Balance.ToString("N2", CultureInfo.InvariantCulture)}   •   إيداعات معلقة: {wallet.PendingDeposits.Count}   •   حركات: {wallet.TotalTransactions}";
            EmptyLabel.Text = "لا توجد حركات مطابقة للفلاتر.";
        }
        foreach (var item in wallet.Transactions) Rows.Add(new WalletRow(item));
        _page = wallet.Page;
        _hasMore = wallet.HasMore;
        LoadMoreButton.IsVisible = _hasMore;
    }

    private async void OnFilterClicked(object? sender, EventArgs e)
    {
        var from = await DisplayPromptAsync(MobileStrings.T("كشف الحساب"), MobileStrings.T("من شهر YYYY-MM (اتركه فارغاً للكل)"), initialValue: _fromMonth ?? "");
        if (from is null) return;
        var to = await DisplayPromptAsync(MobileStrings.T("كشف الحساب"), MobileStrings.T("إلى شهر YYYY-MM (اتركه فارغاً للكل)"), initialValue: _toMonth ?? "");
        if (to is null) return;
        var type = await DisplayPromptAsync(MobileStrings.T("نوع الحركة"), "deposit / expense / revenue / adjustment / carry_over / monthly_fee_due", initialValue: _type ?? "");
        if (type is null) return;
        var status = await DisplayPromptAsync(MobileStrings.T("حالة الحركة"), "confirmed / pending / cancelled / reversed", initialValue: _status ?? "");
        if (status is null) return;
        _fromMonth = string.IsNullOrWhiteSpace(from) ? null : from.Trim();
        _toMonth = string.IsNullOrWhiteSpace(to) ? null : to.Trim();
        _type = string.IsNullOrWhiteSpace(type) ? null : type.Trim();
        _status = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        _page = 1;
        await LoadStatementAsync(reset: true);
    }

    private async void OnLoadMoreClicked(object? sender, EventArgs e)
    {
        if (!_hasMore) return;
        _page++;
        await LoadStatementAsync(reset: false);
    }

    private async void OnDepositClicked(object? sender, EventArgs e)
    {
        try
        {
            FileResult? receiptFile = null;
            MobileReceiptParseResponse? parsedReceipt = null;
            if (await DisplayAlertAsync(MobileStrings.T("إيصال الدفع"),
                MobileStrings.T("هل تريد اختيار صورة الإيصال وقراءة بياناتها تلقائياً؟"), MobileStrings.T("اختيار صورة"), MobileStrings.T("إدخال يدوي")))
            {
                receiptFile = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = MobileStrings.T("اختر صورة الإيصال") });
                if (receiptFile is not null)
                {
                    try
                    {
                        await using var parseStream = await receiptFile.OpenReadAsync();
                        parsedReceipt = await _api.ParseReceiptImageAsync(_token, parseStream, receiptFile.FileName);
                        if (parsedReceipt?.Success == true)
                        {
                            await DisplayAlertAsync(MobileStrings.T("قراءة الإيصال"),
                                parsedReceipt.Message ?? MobileStrings.T("تم استخراج البيانات. راجعها قبل الإرسال."), MobileStrings.T("حسناً"));
                        }
                        else
                        {
                            await DisplayAlertAsync(MobileStrings.T("قراءة الإيصال"),
                                parsedReceipt?.Message ?? MobileStrings.T("تعذرت قراءة الإيصال. يمكنك إدخال البيانات يدوياً."), MobileStrings.T("حسناً"));
                        }
                    }
                    catch (Exception ocrError)
                    {
                        System.Diagnostics.Debug.WriteLine($"Receipt OCR unavailable; continue with manual entry: {ocrError}");
                        await DisplayAlertAsync(MobileStrings.T("قراءة الإيصال"),
                            MobileStrings.T("تعذرت قراءة الإيصال. يمكنك إدخال البيانات يدوياً."), MobileStrings.T("حسناً"));
                    }
                }
            }

            var amountText = await DisplayPromptAsync(MobileStrings.T("إيداع جديد"), MobileStrings.T("راجع المبلغ المستخرج أو أدخل المبلغ"),
                initialValue: parsedReceipt?.Amount?.ToString(CultureInfo.InvariantCulture) ?? "",
                keyboard: Keyboard.Numeric);
            if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0) return;
            var month = await DisplayPromptAsync(MobileStrings.T("إيداع جديد"), MobileStrings.T("الشهر بصيغة YYYY-MM"), initialValue: DateTime.Now.ToString("yyyy-MM"));
            if (string.IsNullOrWhiteSpace(month)) return;
            var note = await DisplayPromptAsync(MobileStrings.T("إيداع جديد"), MobileStrings.T("ملاحظة (اختياري)"),
                initialValue: parsedReceipt?.Note ?? "");
            var deposit = await Task.Run(() => _api.CreateDepositAsync(
                _token, new MobileDepositCreateRequest(amount, note, month, Guid.NewGuid().ToString("N"))));
            if (deposit is null) throw new InvalidOperationException("Deposit was not created.");

            if (receiptFile is not null)
            {
                await using var uploadStream = await receiptFile.OpenReadAsync();
                var uploaded = await Task.Run(() => _api.UploadDepositReceiptAsync(
                    _token, deposit.Id, uploadStream, receiptFile.FileName));
                if (!uploaded)
                    await DisplayAlertAsync(MobileStrings.T("إيصال الدفع"),
                        MobileStrings.T("تم تسجيل الإيداع لكن تعذر رفع الإيصال."), "حسناً");
            }
            else if (await DisplayAlertAsync(MobileStrings.T("إيصال الدفع"),
                MobileStrings.T("هل تريد إرفاق صورة إيصال الآن؟"), MobileStrings.T("إرفاق"), MobileStrings.T("لاحقاً")))
            {
                var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = MobileStrings.T("اختر صورة الإيصال") });
                if (file is not null)
                {
                    await using var stream = await file.OpenReadAsync();
                    var uploaded = await Task.Run(() => _api.UploadDepositReceiptAsync(_token, deposit.Id, stream, file.FileName));
                    if (!uploaded) await DisplayAlertAsync(MobileStrings.T("إيصال الدفع"), MobileStrings.T("تم تسجيل الإيداع لكن تعذر رفع الإيصال."), "حسناً");
                }
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Deposit failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إيداع جديد"), MobileStrings.T("تعذر تسجيل الإيداع. تحقق من البيانات ثم حاول مجدداً."), "حسناً");
        }
    }
    private async void OnInvoiceClicked(object? sender, EventArgs e)
    {
        try
        {
            var month = await DisplayPromptAsync(MobileStrings.T("الفاتورة"), MobileStrings.T("الشهر بصيغة YYYY-MM"), initialValue: DateTime.Now.ToString("yyyy-MM"));
            if (string.IsNullOrWhiteSpace(month)) return;
            var invoice = await Task.Run(() => _api.IssueInvoiceAsync(_token, month));
            if (invoice is null)
            {
                await DisplayAlertAsync(MobileStrings.T("الفاتورة"), MobileStrings.T("تعذر إصدار الفاتورة."), "حسناً");
                return;
            }
            // An issued invoice is an immutable snapshot: it is returned as stored and
            // does not follow later deposits. Say so instead of implying a recalculation.
            if (DateTimeOffset.TryParse(invoice.IssueDate, out var issuedAt)
                && DateTimeOffset.Now - issuedAt > TimeSpan.FromMinutes(2))
                await DisplayAlertAsync("فاتورة صادرة مسبقاً",
                    $"الفاتورة {invoice.InvoiceNumber} صدرت بتاريخ {invoice.IssueDate}.\n\nالفاتورة مستند ثابت لا يتغير بعد الإصدار؛ الرصيد الحالي يظهر في المحفظة.",
                    "حسناً");
            var pdf = await Task.Run(() => _api.DownloadInvoicePdfAsync(_token, invoice.Month));
            if (pdf is null || pdf.Length == 0)
            {
                await DisplayAlertAsync("الفاتورة", $"رقم الفاتورة: {invoice.InvoiceNumber}", "حسناً");
                return;
            }
            var path = Path.Combine(FileSystem.CacheDirectory, $"invoice-{invoice.InvoiceNumber}.pdf");
            await File.WriteAllBytesAsync(path, pdf);
            await Share.Default.RequestAsync(new ShareFileRequest("فاتورة المبنى", new ShareFile(path, "application/pdf")));            if (await DisplayAlertAsync(MobileStrings.T("رمز التحقق من الفاتورة"), MobileStrings.T("هل تريد تنزيل ومشاركة QR للتحقق من صحة الفاتورة؟"), MobileStrings.T("مشاركة QR"), MobileStrings.T("لاحقاً")))
            {
                var qr = await Task.Run(() => _api.DownloadInvoiceQrAsync(_token, invoice.Month));
                if (qr is { Length: > 0 })
                {
                    var qrPath = Path.Combine(FileSystem.CacheDirectory, $"invoice-{invoice.InvoiceNumber}-qr.png");
                    await File.WriteAllBytesAsync(qrPath, qr);
                    await Share.Default.RequestAsync(new ShareFileRequest(MobileStrings.T("رمز التحقق من الفاتورة"), new ShareFile(qrPath, "image/png")));
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Invoice failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الفاتورة"), MobileStrings.T("تعذر إصدار الفاتورة أو تنزيلها."), "حسناً");
        }
    }

    // ---------------- Admin wallet ----------------
    private async Task LoadAdminAsync()
    {
        var wallet = await Task.Run(() => _api.GetAdminWalletAsync(_token));
        if (wallet is null)
        {
            SummaryLabel.Text = "بيانات المحفظة غير متاحة.";
            return;
        }
        static string N(decimal value) => value.ToString("N2", CultureInfo.InvariantCulture);
        SummaryLabel.Text =
            $"إجمالي المحافظ: {N(wallet.TotalWallet)}   •   محصّل: {N(wallet.Collected)}   •   مصروفات: {N(wallet.Expenses)}   •   إيرادات: {N(wallet.Revenues)}   •   معلّقة: {wallet.PendingDeposits}";
        EmptyLabel.Text = "لا توجد إيداعات معلقة.";

        var canConfirm = HasPermission("deposit.confirm");
        var canCancel = HasPermission("deposit.cancel");
        if (!HasPermission("deposit.read") && !canConfirm && !canCancel) return;

        var pending = await Task.Run(() => _api.GetPendingDepositsAsync(_token));
        if (pending is null) return;
        foreach (var item in pending.Items)
            Rows.Add(new WalletRow(item)
            {
                CanConfirm = canConfirm,
                CanCancel = canCancel
            });
    }

    private async void OnConfirmDepositClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: WalletRow row }) return;
        try
        {
            await Task.Run(() => _api.ConfirmDepositAsync(_token, row.Id));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Confirm deposit failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تأكيد الإيداع"), MobileStrings.T("تعذر تأكيد الإيداع."), "حسناً");
        }
    }

    private async void OnCancelDepositClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: WalletRow row }) return;
        var reason = await DisplayPromptAsync(MobileStrings.T("إلغاء الإيداع"), MobileStrings.T("سبب الإلغاء"));
        if (string.IsNullOrWhiteSpace(reason)) return;
        try
        {
            await Task.Run(() => _api.CancelDepositAsync(_token, row.Id, reason));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Cancel deposit failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إلغاء الإيداع"), MobileStrings.T("تعذر إلغاء الإيداع."), "حسناً");
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();
}

/// <summary>One wallet row: a resident statement entry or a pending admin deposit.</summary>
public sealed class WalletRow
{
    public WalletRow(MobileWalletTransactionDto item)
    {
        Id = item.Id;
        Title = item.Type;
        Subtitle = item.Note;
        Meta = item.Status + " • " + FormatWhen(item.CreatedAt);
        Amount = item.Amount.ToString("N2", CultureInfo.InvariantCulture);
        AmountColor = item.Amount < 0 ? "#B42318" : "#067647";
    }

    private static string FormatWhen(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            : value;

    public WalletRow(MobilePendingDepositDto item)
    {
        Id = item.Id;
        Title = string.IsNullOrWhiteSpace(item.ApartmentLabel) ? $"شقة {item.ApartmentNumber}" : item.ApartmentLabel;
        Subtitle = item.Note;
        Meta = $"{item.Month} • {item.SubmittedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm}";
        Amount = item.Amount.ToString("N2", CultureInfo.InvariantCulture) + " " + item.CurrencyCode;
        AmountColor = "#B54708";
    }

    public string Id { get; }
    public string Title { get; }
    public string Subtitle { get; }
    public string Meta { get; }
    public string Amount { get; }
    public string AmountColor { get; }
    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);
    public bool CanConfirm { get; init; }
    public bool CanCancel { get; init; }
    public bool HasActions => CanConfirm || CanCancel;
}
