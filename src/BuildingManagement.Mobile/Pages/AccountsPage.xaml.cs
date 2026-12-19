using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class AccountsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private int _page = 1;
    private string? _search;

    public AccountsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<AccountRow> Rows { get; } = new();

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
                SummaryLabel.Text = "هذه الوظيفة متاحة لمسؤول المنصة فقط.";
                Rows.Clear();
                return;
            }

            var result = await Task.Run(() => _api.GetSuperAdminAccountsAsync(_token, _search, page: _page, pageSize: 25));
            Rows.Clear();
            if (result is null)
            {
                SummaryLabel.Text = "تعذر تحميل الحسابات.";
                return;
            }
            SummaryLabel.Text =
                $"الإجمالي: {result.TotalAccounts} • نشط: {result.ActiveAccounts} • غير نشط: {result.InactiveAccounts} • أرقام مكررة: {result.DuplicatePhoneAccounts} • بلا دور نشط: {result.AccountsWithoutActiveRole}";
            foreach (var account in result.Items) Rows.Add(new AccountRow(account));
            PrevButton.IsVisible = result.Page > 1;
            NextButton.IsVisible = result.Page < result.TotalPages;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Accounts load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الحسابات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnPrevClicked(object? sender, EventArgs e)
    {
        if (_page <= 1) return;
        _page--;
        await LoadAsync();
    }

    private async void OnNextClicked(object? sender, EventArgs e)
    {
        _page++;
        await LoadAsync();
    }

    private async void OnSearchClicked(object? sender, EventArgs e)
    {
        var term = await DisplayPromptAsync("بحث الحسابات", "الاسم أو الهاتف أو البريد أو Account ID", initialValue: _search);
        if (term is null) return;
        _search = string.IsNullOrWhiteSpace(term) ? null : term.Trim();
        _page = 1;
        await LoadAsync();
    }

    private async void OnManageClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: AccountRow row }) return;
        var account = row.Source;
        var actions = new List<string>();
        if (row.CanChangeStatus) actions.Add(row.Activate ? "تفعيل الحساب" : "إيقاف الحساب");
        if (row.CanResetPin) actions.Add("إصدار PIN مؤقت");
        if (actions.Count == 0) return;
        var choice = await DisplayActionSheetAsync(account.Name, "إلغاء", null, actions.ToArray());
        try
        {
            if (choice == "تفعيل الحساب" || choice == "إيقاف الحساب")
                await ChangeStatusAsync(row, choice == "تفعيل الحساب");
            else if (choice == "إصدار PIN مؤقت")
                await ResetPinAsync(row);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Account action failed: {ex}");
            await DisplayAlertAsync("إدارة الحساب", "تعذر تنفيذ العملية.", "حسناً");
        }
    }

    private async Task ChangeStatusAsync(AccountRow row, bool activate)
    {
        var identityVerified = false;
        if (activate && row.IsResident)
        {
            identityVerified = await DisplayAlertAsync("تأكيد التحقق",
                "أؤكد أنني تحققت من هوية الساكن وملكيته لرقم الهاتف قبل تفعيل الحساب.", "تم التحقق", "إلغاء");
            if (!identityVerified) return;
        }
        if (!await DisplayAlertAsync("تأكيد الإجراء", activate ? "تفعيل هذا الحساب؟" : "إيقاف هذا الحساب؟", "تأكيد", "إلغاء"))
            return;
        var mutation = await Task.Run(() => _api.SetSuperAdminManagedAccountStatusAsync(
            _token, row.AccountId, new MobileAccountStatusRequest(activate, identityVerified)));
        await DisplayAlertAsync("إدارة الحساب", mutation?.Message ?? "تعذر تنفيذ العملية.", "حسناً");
        await LoadAsync();
    }

    private async Task ResetPinAsync(AccountRow row)
    {
        var identityVerified = false;
        if (row.RequiresIdentityVerificationForPin)
        {
            identityVerified = await DisplayAlertAsync("تأكيد هوية الساكن",
                "أؤكد أنني تحققت من هوية الساكن وملكيته لرقم الهاتف قبل إصدار PIN جديد.", "تم التحقق", "إلغاء");
            if (!identityVerified) return;
        }
        if (!await DisplayAlertAsync("إصدار PIN",
            "سيتم إلغاء PIN السابق وإظهار PIN مؤقت مرة واحدة فقط. هل تريد المتابعة؟", "إصدار", "إلغاء")) return;
        var mutation = await Task.Run(() => _api.ResetSuperAdminManagedAccountPinAsync(
            _token, row.AccountId, new MobileAccountPinResetRequest(identityVerified)));
        if (mutation?.Success == true && !string.IsNullOrWhiteSpace(mutation.TemporaryPin))
            await DisplayAlertAsync("PIN مؤقت — يُعرض مرة واحدة",
                $"{mutation.Message}\n\nPIN: {mutation.TemporaryPin}\n\nلا تحفظه داخل التطبيق، وسلّمه لصاحب الحساب بعد التحقق.", "تم");
        else
            await DisplayAlertAsync("إدارة PIN", mutation?.Message ?? "تعذر إصدار PIN.", "حسناً");
        await LoadAsync();
    }

    private async void OnAdminsClicked(object? sender, EventArgs e)
    {
        try
        {
            var admins = await Task.Run(() => _api.GetSuperAdminManagedAdminsAsync(_token));
            if (admins is null || admins.Items.Count == 0)
            {
                await DisplayAlertAsync("مسؤولو المباني", "لا يوجد مسؤولو مباني مسجلون.", "حسناً");
                return;
            }
            var labels = admins.Items.Select(item => $"{item.Name} • {(item.IsActive ? "نشط" : "موقوف")}").ToArray();
            var selected = await DisplayActionSheetAsync("اختر مسؤول العمارة", "إلغاء", null, labels);
            var index = Array.IndexOf(labels, selected);
            if (index < 0) return;
            var admin = admins.Items[index];
            if (!Guid.TryParse(admin.AccountId, out var adminAccountId)) return;
            var actions = new[] { admin.IsActive ? "إيقاف المسؤول" : "تفعيل المسؤول", "تغيير PIN", "حذف المسؤول" };
            var action = await DisplayActionSheetAsync(admin.Name, "إلغاء", null, actions);
            MobileManagedAdminMutationResponse? mutation = null;
            if (action == "إيقاف المسؤول" || action == "تفعيل المسؤول")
                mutation = await Task.Run(() => _api.SetSuperAdminManagedAdminStatusAsync(
                    _token, adminAccountId, new MobileManagedAdminStatusRequest(!admin.IsActive)));
            else if (action == "تغيير PIN")
            {
                var pin = await DisplayPromptAsync("تغيير PIN", "PIN جديد من 6 إلى 12 رقماً", keyboard: Keyboard.Numeric);
                if (string.IsNullOrWhiteSpace(pin)) return;
                mutation = await Task.Run(() => _api.ChangeSuperAdminManagedAdminPinAsync(
                    _token, adminAccountId, new MobileManagedAdminPinRequest(pin.Trim())));
            }
            else if (action == "حذف المسؤول")
            {
                if (!await DisplayAlertAsync("حذف المسؤول", $"حذف {admin.Name}؟", "حذف", "إلغاء")) return;
                var deleted = await Task.Run(() => _api.DeleteSuperAdminManagedAdminAsync(_token, adminAccountId));
                await DisplayAlertAsync("مسؤولو المباني", deleted ? "تم الحذف." : "تعذر الحذف.", "حسناً");
                await LoadAsync();
                return;
            }
            else return;
            await DisplayAlertAsync("مسؤولو المباني", mutation?.Message ?? "تعذر تنفيذ العملية.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Admins management failed: {ex}");
            await DisplayAlertAsync("مسؤولو المباني", "تعذر تحميل قائمة المسؤولين.", "حسناً");
        }
    }
}

/// <summary>One account in the platform account list.</summary>
public sealed class AccountRow
{
    public AccountRow(MobileSuperAdminAccountDto account)
    {
        Source = account;
        AccountId = account.AccountId;
        Title = account.Name;
        Status = account.StatusLabel;
        StatusColor = account.AccountStatus == 1 ? "#067647" : "#B42318";
        var phone = string.IsNullOrWhiteSpace(account.Phone) ? "—" : account.Phone;
        var flags = (account.MustChangePin ? " • يجب تغيير PIN" : "")
            + (account.IsDuplicatePhone ? " • رقم مكرر" : "")
            + (account.IsArchived ? " • شخص مؤرشف" : "");
        Details = $"{account.Roles}{flags}\nالهاتف: {phone}\n{account.RoleContexts}";
        Meta = string.IsNullOrWhiteSpace(account.Email) ? $"Account: {account.AccountId:D}" : account.Email;
        var roles = account.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        IsResident = roles.Contains("resident", StringComparer.OrdinalIgnoreCase);
        var isManagedAdmin = roles.Any(role => role is "admin" or "building-admin");
        Activate = account.AccountStatus == 0;
        CanChangeStatus = account.CanChangeStatus && account.AccountStatus is 0 or 1;
        CanResetPin = account.CanManagePin && (account.AccountStatus == 1
            || (account.AccountStatus == 0 && IsResident && !isManagedAdmin && roles.Length == 1));
        RequiresIdentityVerificationForPin = account.RequiresIdentityVerificationForPin;
    }

    public MobileSuperAdminAccountDto Source { get; }
    public Guid AccountId { get; }
    public string Title { get; }
    public string Status { get; }
    public string StatusColor { get; }
    public string Details { get; }
    public string Meta { get; }
    public bool IsResident { get; }
    public bool Activate { get; }
    public bool CanChangeStatus { get; }
    public bool CanResetPin { get; }
    public bool RequiresIdentityVerificationForPin { get; }
    public bool HasActions => CanChangeStatus || CanResetPin;
}
