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
        var term = await DisplayPromptAsync(MobileStrings.T("بحث الحسابات"), MobileStrings.T("الاسم أو الهاتف أو البريد أو Account ID"), initialValue: _search);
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
            await DisplayAlertAsync(MobileStrings.T("إدارة الحساب"), MobileStrings.T("تعذر تنفيذ العملية."), "حسناً");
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
            var labels = new List<string> { "➕ إنشاء مسؤول جديد" };
            if (admins is not null)
                labels.AddRange(admins.Items.Select(item => $"{item.Name} • {(item.IsActive ? MobileStrings.T("نشط") : "موقوف")}"));
            var selected = await DisplayActionSheetAsync(MobileStrings.T("مسؤولو المباني"), "إلغاء", null, labels.ToArray());
            if (selected == "➕ إنشاء مسؤول جديد")
            {
                await CreateAdminAsync();
                return;
            }
            if (admins is null) return;
            var index = labels.IndexOf(selected) - 1;
            if (index < 0 || index >= admins.Items.Count) return;
            var admin = admins.Items[index];
            if (!Guid.TryParse(admin.AccountId, out var adminAccountId)) return;
            var actions = new List<string> { "تعديل البيانات", "تعديل الصلاحيات", admin.IsActive ? "إيقاف المسؤول" : "تفعيل المسؤول", "تغيير PIN", "حذف المسؤول" };
            var action = await DisplayActionSheetAsync(admin.Name, "إلغاء", null, actions.ToArray());
            if (action == "تعديل البيانات")
            {
                await EditAdminDetailsAsync(admin);
                return;
            }
            if (action == "تعديل الصلاحيات")
            {
                await EditPermissionsAsync(adminAccountId);
                return;
            }
            MobileManagedAdminMutationResponse? mutation = null;
            if (action == "إيقاف المسؤول" || action == "تفعيل المسؤول")
                mutation = await Task.Run(() => _api.SetSuperAdminManagedAdminStatusAsync(
                    _token, adminAccountId, new MobileManagedAdminStatusRequest(!admin.IsActive)));
            else if (action == "تغيير PIN")
            {
                var pin = await DisplayPromptAsync(MobileStrings.T("تغيير PIN"), MobileStrings.T("PIN جديد من 6 إلى 12 رقماً"), keyboard: Keyboard.Numeric);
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
            await DisplayAlertAsync(MobileStrings.T("مسؤولو المباني"), MobileStrings.T("تعذر تحميل قائمة المسؤولين."), "حسناً");
        }
    }

    private async Task EditAdminDetailsAsync(MobileManagedAdminDto admin)
    {
        if (!Guid.TryParse(admin.AccountId, out var adminId)) return;
        var name = await DisplayPromptAsync(MobileStrings.T("تعديل المسؤول"), MobileStrings.T("الاسم"), initialValue: admin.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        var phone = await DisplayPromptAsync(MobileStrings.T("تعديل المسؤول"), MobileStrings.T("رقم الهاتف"), initialValue: admin.Phone);
        if (string.IsNullOrWhiteSpace(phone)) return;
        var isActive = await DisplayAlertAsync(MobileStrings.T("حالة المسؤول"), MobileStrings.T("هل تريد أن يظل الحساب نشطاً؟"), MobileStrings.T("نشط"), MobileStrings.T("إيقاف"));
        try
        {
            var result = await _api.UpdateSuperAdminManagedAdminAsync(_token, adminId,
                new MobileManagedAdminUpdateRequest(name.Trim(), phone.Trim(), admin.Permissions, isActive));
            await DisplayAlertAsync(MobileStrings.T("تعديل المسؤول"), result?.Message ?? MobileStrings.T("تعذر تحديث بيانات المسؤول."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update managed admin failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تعديل المسؤول"), MobileStrings.T("تعذر تحديث بيانات المسؤول. تحقق من رقم الهاتف والصلاحيات."), "حسناً");
        }
    }
    private async Task CreateAdminAsync()
    {
        var name = await DisplayPromptAsync(MobileStrings.T("مسؤول جديد"), MobileStrings.T("الاسم"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var phone = await DisplayPromptAsync(MobileStrings.T("مسؤول جديد"), MobileStrings.T("رقم الهاتف"));
        if (string.IsNullOrWhiteSpace(phone)) return;
        var buildings = await Task.Run(() => _api.GetSuperAdminBuildingsAsync(_token, 1, 100));
        if (buildings is null || buildings.Items.Count == 0)
        {
            await DisplayAlertAsync(MobileStrings.T("مسؤول جديد"), MobileStrings.T("لا توجد عمارات مسجلة بعد."), "حسناً");
            return;
        }
        var choices = buildings.Items.Select(item => $"{item.Name} ({item.BuildingNumber})").ToArray();
        var selected = await DisplayActionSheetAsync(MobileStrings.T("اختر العمارة"), "إلغاء", null, choices);
        var buildingIndex = Array.IndexOf(choices, selected);
        if (buildingIndex < 0) return;
        var linkExistingResident = await DisplayAlertAsync(MobileStrings.T("ربط حساب موجود"),
            MobileStrings.T("هل تريد ربط حساب ساكن موجود بنفس رقم الهاتف بدلاً من إنشاء حساب جديد؟"),
            MobileStrings.T("ربط حساب موجود"), MobileStrings.T("إنشاء حساب جديد"));
        string? pin = null;
        if (!linkExistingResident)
        {
            pin = await DisplayPromptAsync(MobileStrings.T("مسؤول جديد"), MobileStrings.T("PIN من 6 إلى 12 رقماً"), keyboard: Keyboard.Numeric);
            if (string.IsNullOrWhiteSpace(pin)) return;
            pin = pin.Trim();
        }
        try
        {
            var created = await Task.Run(() => _api.CreateSuperAdminManagedAdminAsync(_token,
                new MobileManagedAdminCreateRequest(name.Trim(), phone.Trim(),
                    buildings.Items[buildingIndex].Id, pin, [], linkExistingResident)));
            await DisplayAlertAsync(MobileStrings.T("مسؤول جديد"), created?.Message ?? MobileStrings.T("تعذر إنشاء المسؤول."), MobileStrings.T("حسناً"));
            if (created?.Success == true && Guid.TryParse(created.AccountId, out var createdAdminId))
                await EditPermissionsAsync(createdAdminId);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create admin failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("مسؤول جديد"), MobileStrings.T("تعذر إنشاء المسؤول. تحقق من رقم الهاتف والـ PIN."), "حسناً");
        }
    }

    private async Task EditPermissionsAsync(Guid adminAccountId)
    {
        var catalog = await Task.Run(() => _api.GetPlatformPermissionCatalogAsync(_token));
        if (catalog is null || !catalog.Value.TryGetProperty("permissions", out var permissionArray)
            || permissionArray.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            await DisplayAlertAsync(MobileStrings.T("الصلاحيات"), MobileStrings.T("تعذر تحميل دليل الصلاحيات."), "حسناً");
            return;
        }
        var entries = permissionArray.EnumerateArray().Select(item => new
        {
            Key = item.TryGetProperty("key", out var key) ? key.GetString() ?? "" : "",
            Label = item.TryGetProperty("label", out var label) ? label.GetString() ?? "" : ""
        }).Where(item => !string.IsNullOrWhiteSpace(item.Key)).ToArray();

        var selected = new HashSet<string>(StringComparer.Ordinal);
        var current = await Task.Run(() => _api.GetPlatformAdminPermissionsAsync(_token, adminAccountId));
        if (current is not null && current.Value.TryGetProperty("permissions", out var currentArray)
            && currentArray.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var permission in currentArray.EnumerateArray())
                if (permission.GetString() is { } value) selected.Add(value);

        while (true)
        {
            var labels = entries.Select(entry => (selected.Contains(entry.Key) ? "✓ " : "○ ") + entry.Label).ToList();
            labels.Add("💾 حفظ الصلاحيات");
            labels.Add("📋 تطبيق قالب جاهز");
            var choice = await DisplayActionSheetAsync(MobileStrings.T("صلاحيات المسؤول"), "إلغاء", null, labels.ToArray());
            if (choice is null or "إلغاء") return;
            if (choice == "💾 حفظ الصلاحيات")
            {
                var saved = await Task.Run(() => _api.SavePlatformAdminPermissionsAsync(_token, adminAccountId, selected.ToList()));
                await DisplayAlertAsync("الصلاحيات", saved ? "تم حفظ الصلاحيات." : "تعذر حفظ الصلاحيات.", "حسناً");
                return;
            }
            if (choice == "📋 تطبيق قالب جاهز")
            {
                var template = await DisplayActionSheetAsync(MobileStrings.T("القالب"), "إلغاء", null,
                    "full", "super", "financial", "maintenance");
                if (template is "full" or "super" or "financial" or "maintenance")
                {
                    await Task.Run(() => _api.ApplyPlatformPermissionTemplateAsync(_token, adminAccountId, template));
                    var refreshed = await Task.Run(() => _api.GetPlatformAdminPermissionsAsync(_token, adminAccountId));
                    selected.Clear();
                    if (refreshed is not null && refreshed.Value.TryGetProperty("permissions", out var refreshedArray)
                        && refreshedArray.ValueKind == System.Text.Json.JsonValueKind.Array)
                        foreach (var permission in refreshedArray.EnumerateArray())
                            if (permission.GetString() is { } value) selected.Add(value);
                }
                continue;
            }
            var index = labels.IndexOf(choice);
            if (index < 0 || index >= entries.Length) continue;
            if (!selected.Remove(entries[index].Key)) selected.Add(entries[index].Key);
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
