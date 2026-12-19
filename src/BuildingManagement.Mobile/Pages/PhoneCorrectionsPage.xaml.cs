using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PhoneCorrectionsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private bool IsResident => string.Equals(_profile?.Role, "resident", StringComparison.OrdinalIgnoreCase);
    private bool IsAdmin => string.Equals(_profile?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    private bool IsSuperAdmin => string.Equals(_profile?.Role, "superadmin", StringComparison.OrdinalIgnoreCase);

    public PhoneCorrectionsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PhoneCorrectionRow> Rows { get; } = new();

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
            Rows.Clear();

            if (IsResident)
            {
                SummaryLabel.Text = "أرسل رقمك الجديد للمراجعة — لن يتغير قبل الموافقة.";
                SubmitButton.IsVisible = true;
                EmptyLabel.Text = "لا يمكنك رؤية قائمة المراجعة من حساب ساكن.";
                return;
            }

            var canReview = IsSuperAdmin || (IsAdmin &&
                _profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase));
            if (!canReview)
            {
                SummaryLabel.Text = "مراجعة الطلبات تتطلب صلاحية إدارة السكان.";
                return;
            }

            SummaryLabel.Text = "طلبات معلقة — تحقق من الهوية والرقم قبل الموافقة.";
            var queue = await Task.Run(() => _api.GetPhoneCorrectionQueueAsync(_token));
            if (queue is null) throw new UnauthorizedAccessException();
            if (queue.Value.ValueKind != System.Text.Json.JsonValueKind.Array)
                return;
            foreach (var request in queue.Value.EnumerateArray())
            {
                var idText = request.TryGetProperty("requestId", out var idValue) ? idValue.GetString() : null;
                if (!Guid.TryParse(idText, out var requestId)) continue;
                var person = request.TryGetProperty("personName", out var personValue) ? personValue.GetString() : "ساكن";
                var building = request.TryGetProperty("buildingId", out var buildingValue) ? buildingValue.GetString() : "";
                var apartment = request.TryGetProperty("apartmentId", out var apartmentValue) ? apartmentValue.GetString() : "";
                var previous = request.TryGetProperty("previousPhone", out var oldValue) ? oldValue.GetString() : "";
                var requested = request.TryGetProperty("requestedPhone", out var newValue) ? newValue.GetString() : "";
                var date = request.TryGetProperty("requestedAtUtc", out var dateValue) && dateValue.TryGetDateTime(out var requestedAt)
                    ? requestedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) : "";
                Rows.Add(new PhoneCorrectionRow
                {
                    RequestId = requestId,
                    Person = person ?? "ساكن",
                    Details = $"الرقم الحالي: {previous}\nالرقم المطلوب: {requested}\nالشقة: {apartment}\nالمبنى: {building}",
                    Meta = "تاريخ الطلب: " + date
                });
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Phone corrections failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الطلبات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnSubmitClicked(object? sender, EventArgs e)
    {
        var phone = await DisplayPromptAsync("تصحيح رقم الهاتف",
            "أدخل الرقم الجديد بصيغة دولية تبدأ بعلامة +.", keyboard: Keyboard.Telephone);
        if (string.IsNullOrWhiteSpace(phone)) return;
        phone = phone.Trim().Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "");
        if (phone.Length is < 9 or > 16 || phone[0] != '+' || phone.Skip(1).Any(ch => !char.IsDigit(ch)))
        {
            await DisplayAlertAsync(MobileStrings.T("رقم الهاتف"), MobileStrings.T("أدخل رقمًا دوليًا صحيحًا مثل +201xxxxxxxxx."), "حسناً");
            return;
        }
        if (!await DisplayAlertAsync("تأكيد الطلب",
            $"سيتم إرسال الرقم {phone} للمراجعة، ولن يتغير رقم الحساب قبل الموافقة. متابعة؟", "إرسال", "إلغاء"))
            return;
        try
        {
            var result = await Task.Run(() => _api.SubmitResidentPhoneCorrectionAsync(_token, phone));
            await DisplayAlertAsync("طلب تصحيح الرقم",
                result?.ToString() ?? "تعذر إرسال الطلب. قد يكون هناك طلب سابق قيد المراجعة أو تعارض في رقم الهاتف.",
                "حسناً");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Phone correction submit failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("طلب تصحيح الرقم"), MobileStrings.T("تعذر إرسال الطلب."), "حسناً");
        }
    }

    private async void OnApproveClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PhoneCorrectionRow row }) return;
        var reason = await DisplayPromptAsync("موافقة على الطلب",
            "اكتب سبب المراجعة أو مستند التحقق (مطلوب).", maxLength: 500);
        if (string.IsNullOrWhiteSpace(reason)) return;
        if (!await DisplayAlertAsync("تأكيد تغيير الهوية",
            $"سيتم تغيير رقم {row.Person} وقد تُطلب إعادة تسجيل الدخول للحساب المرتبط. هل تحققت من ملكية الرقم؟",
            "موافقة وتغيير", "إلغاء")) return;
        try
        {
            var reviewed = await Task.Run(() => _api.ReviewPhoneCorrectionAsync(_token, row.RequestId, true, reason.Trim()));
            await DisplayAlertAsync("مراجعة الطلب", reviewed?.ToString() ?? "تعذر اعتماد الطلب.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Approve phone correction failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("مراجعة الطلب"), MobileStrings.T("تعذر اعتماد الطلب."), "حسناً");
        }
    }

    private async void OnRejectClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PhoneCorrectionRow row }) return;
        var reason = await DisplayPromptAsync(MobileStrings.T("رفض طلب تصحيح الرقم"), MobileStrings.T("سبب الرفض (مطلوب)."), maxLength: 500);
        if (string.IsNullOrWhiteSpace(reason)) return;
        try
        {
            var reviewed = await Task.Run(() => _api.ReviewPhoneCorrectionAsync(_token, row.RequestId, false, reason.Trim()));
            await DisplayAlertAsync("مراجعة الطلب", reviewed?.ToString() ?? "تعذر رفض الطلب.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Reject phone correction failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("مراجعة الطلب"), MobileStrings.T("تعذر رفض الطلب."), "حسناً");
        }
    }
}

/// <summary>One pending phone-correction request.</summary>
public sealed class PhoneCorrectionRow
{
    public Guid RequestId { get; init; }
    public string Person { get; init; } = "";
    public string Details { get; init; } = "";
    public string Meta { get; init; } = "";
}
