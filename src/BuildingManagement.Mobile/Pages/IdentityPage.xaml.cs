using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class IdentityPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileIdentityPageResponse? _page;
    private string _activeTab = "people";

    public IdentityPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = InventoryRows;
    }

    public ObservableCollection<IdentityInventoryRow> InventoryRows { get; } = new();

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

            _page = await _api.GetIdentityPageAsync(_token, SearchBar.Text?.Trim());
            if (_page is null)
            {
                SummaryLabel.Text = "تعذر تحميل بيانات إدارة الهوية.";
                return;
            }

            SummaryLabel.Text = $"الأشخاص: {_page.People.Count} • الحسابات: {_page.Accounts.Count} • الإشغالات النشطة: {_page.Occupancies.Count(x => x.IsCurrent)} • الأدوار النشطة: {_page.Roles.Count(x => x.RevokedAtUtc is null)}";
            RenderActiveTab();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Identity load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات إدارة الهوية.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private void RenderActiveTab()
    {
        InventoryRows.Clear();
        if (_page is null) return;

        AddOccupancyButton.IsVisible = _activeTab == "occupancies";
        GrantRoleButton.IsVisible = _activeTab == "roles";

        switch (_activeTab)
        {
            case "people":
                foreach (var p in _page.People)
                {
                    var activeOccupancies = _page.Occupancies.Count(o =>
                        o.PersonId == p.PersonId && o.IsCurrent);
                    var personAccountIds = _page.Accounts
                        .Where(a => a.PersonId == p.PersonId)
                        .Select(a => a.AccountId)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var activeRoles = _page.Roles.Count(r =>
                        personAccountIds.Contains(r.AccountId) && r.RevokedAtUtc is null);

                    InventoryRows.Add(new IdentityInventoryRow(p.PersonId, "person",
                        p.DisplayName,
                        $"الهاتف: {p.Phone ?? "—"} • البريد: {p.Email ?? "—"}",
                        p.IsArchived ? "مؤرشف" : $"نشط • إشغالات: {activeOccupancies} • أدوار: {activeRoles}",
                        "تعديل", "إجراءات", true, true));
                }
                break;
            case "accounts":
                foreach (var a in _page.Accounts)
                    InventoryRows.Add(new IdentityInventoryRow(a.AccountId, "account", a.PersonName,
                        $"الحالة: {AccountStatus(a.Status)} • بيانات دخول نشطة: {a.ActiveCredentials} • تفضيلات: {a.PreferenceCount}",
                        $"تغيير PIN مطلوب: {(a.MustChangePin ? "نعم" : "لا")} • MFA: {(a.TwoFactorEnabled ? "مفعل" : "غير مفعل")} • رموز استرداد متاحة: {a.UnusedRecoveryCodes} • آخر دخول: {a.LastLoginAtUtc?.ToLocalTime().ToString("g") ?? "—"}",
                        "", "", false, false));
                break;
            case "occupancies":
                foreach (var o in _page.Occupancies)
                    InventoryRows.Add(new IdentityInventoryRow(o.OccupancyId, "occupancy",
                        $"{o.PersonName} — {o.BuildingName} — شقة {o.ApartmentNumber}",
                        $"نوع الإشغال: {o.OccupancyType} • أساسي: {(o.IsPrimary ? "نعم" : "لا")}",
                        $"من: {o.ValidFromUtc.ToLocalTime():d} • إلى: {o.ValidToUtc?.ToLocalTime().ToString("d") ?? "مستمر"} • الحالة: {(o.IsCurrent ? "نشط" : "منتهي")}",
                        o.IsCurrent ? "إنهاء الإشغال" : "", "", o.IsCurrent, false));
                break;
            case "roles":
                foreach (var r in _page.Roles)
                    InventoryRows.Add(new IdentityInventoryRow(r.AssignmentId, "role",
                        $"{r.PersonName} — {r.RoleKey}",
                        $"النطاق: {ScopeName(r.ScopeType)} • العمارة: {r.BuildingName ?? "—"} • الشقة: {r.ApartmentNumber ?? "—"}",
                        $"من: {r.ValidFromUtc.ToLocalTime():d} • إلى: {r.ValidToUtc?.ToLocalTime().ToString("d") ?? "مفتوح"} • الإلغاء: {r.RevokedAtUtc?.ToLocalTime().ToString("d") ?? "غير ملغى"}",
                        r.RevokedAtUtc is null ? "إلغاء الدور" : "", "", r.RevokedAtUtc is null, false));
                break;
        }

        EmptyLabel.Text = _activeTab switch
        {
            "people" => "لا توجد هويات.",
            "accounts" => "لا توجد حسابات مرتبطة.",
            "occupancies" => "لا توجد إشغالات.",
            _ => "لا توجد إسنادات أدوار."
        };
    }

    private static string AccountStatus(byte status) => status switch
    {
        1 => "نشط",
        0 => "معلق",
        2 => "موقوف",
        _ => status.ToString()
    };

    private static string ScopeName(byte scope) => scope switch
    {
        1 => "عمارة",
        2 => "شقة",
        3 => "شخصي",
        _ => $"نطاق {scope}"
    };

    private void OnPeopleTabClicked(object? sender, EventArgs e) { _activeTab = "people"; RenderActiveTab(); }
    private void OnAccountsTabClicked(object? sender, EventArgs e) { _activeTab = "accounts"; RenderActiveTab(); }
    private void OnOccupanciesTabClicked(object? sender, EventArgs e) { _activeTab = "occupancies"; RenderActiveTab(); }
    private void OnRolesTabClicked(object? sender, EventArgs e) { _activeTab = "roles"; RenderActiveTab(); }

    private async void OnCreatePersonClicked(object? sender, EventArgs e)
    {
        var displayName = await DisplayPromptAsync("إضافة هوية", "اسم العرض:", "حفظ", "إلغاء");
        if (string.IsNullOrWhiteSpace(displayName)) return;
        var legalName = await DisplayPromptAsync("إضافة هوية", "الاسم القانوني (اختياري):", "التالي", "تخطي");
        var phone = await DisplayPromptAsync("إضافة هوية", "رقم الهاتف (اختياري):", "التالي", "تخطي");
        var email = await DisplayPromptAsync("إضافة هوية", "البريد الإلكتروني (اختياري):", "حفظ", "تخطي");
        try
        {
            var request = new MobileIdentityPersonMutationRequest(displayName.Trim(), legalName, phone, email);
            if (!await _api.CreateIdentityPersonAsync(_token, request))
            {
                await DisplayAlertAsync("إضافة الهوية", "تعذر إنشاء الهوية. راجع الصلاحيات والبيانات.", "حسناً");
                return;
            }
            await DisplayAlertAsync("إضافة الهوية", "تم إنشاء سجل الهوية.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create identity failed: {ex}");
            await DisplayAlertAsync("إضافة الهوية", "حدث خطأ أثناء إنشاء الهوية.", "حسناً");
        }
    }

    private async void OnInventoryPrimaryAction(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: IdentityInventoryRow row }) return;
        try
        {
            switch (row.Kind)
            {
                case "person":
                    await EditPersonAsync(row.Id);
                    break;
                case "occupancy":
                    if (await DisplayAlertAsync("إنهاء الإشغال", "هل تريد إنهاء هذا الإشغال بتاريخ اليوم؟ سيتم الاحتفاظ بسجله.", "إنهاء", "إلغاء"))
                    {
                        var ok = await _api.EndIdentityOccupancyAsync(_token, Guid.Parse(row.Id), DateTime.UtcNow);
                        await ShowMutationResultAsync(ok, "تم إنهاء الإشغال.", "تعذر إنهاء الإشغال.");
                    }
                    break;
                case "role":
                    var reason = await DisplayPromptAsync("إلغاء الدور", "سبب الإلغاء:", "تأكيد", "إلغاء");
                    if (string.IsNullOrWhiteSpace(reason)) return;
                    var revoked = await _api.RevokeIdentityRoleAsync(_token, Guid.Parse(row.Id), reason.Trim());
                    await ShowMutationResultAsync(revoked, "تم إلغاء الدور.", "تعذر إلغاء الدور.");
                    break;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Identity action failed: {ex}");
            await DisplayAlertAsync("إدارة الهوية", "تعذر تنفيذ العملية. راجع البيانات والصلاحيات.", "حسناً");
        }
    }

    private async void OnInventorySecondaryAction(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: IdentityInventoryRow row } || row.Kind != "person") return;
        try
        {
            var person = _page?.People.FirstOrDefault(x => x.PersonId == row.Id);
            if (person is null || _page is null) return;
            var hasAccount = _page.Accounts.Any(x => x.PersonId == row.Id);
            var actions = new List<string>();
            if (!hasAccount) actions.Add("إنشاء حساب مبدئي");
            actions.Add(person.IsArchived ? "استعادة الهوية" : "أرشفة الهوية");
            var selected = await DisplayActionSheetAsync(person.DisplayName, "إلغاء", null, actions.ToArray());
            if (selected == "إنشاء حساب مبدئي")
            {
                if (!await DisplayAlertAsync("إنشاء حساب", $"إنشاء حساب مبدئي للشخص {row.Title}؟", "إنشاء", "إلغاء")) return;
                var created = await _api.CreatePendingIdentityAccountAsync(_token, Guid.Parse(row.Id));
                await ShowMutationResultAsync(created, "تم إنشاء الحساب المبدئي.", "تعذر إنشاء الحساب.");
                return;
            }
            if (selected is "أرشفة الهوية" or "استعادة الهوية")
            {
                var archived = selected == "أرشفة الهوية";
                if (!await DisplayAlertAsync("حالة الهوية", archived ? "أرشفة هذه الهوية؟ ستظل سجلاتها التاريخية محفوظة." : "استعادة هذه الهوية؟", archived ? "أرشفة" : "استعادة", "إلغاء")) return;
                var ok = await _api.SetPersonArchivedAsync(_token, row.Id, archived);
                await ShowMutationResultAsync(ok, archived ? "تمت أرشفة الهوية." : "تمت استعادة الهوية.", "تعذر تغيير حالة الهوية.");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Identity secondary action failed: {ex}");
            await DisplayAlertAsync("إدارة الهوية", "تعذر تنفيذ العملية.", "حسناً");
        }
    }

    private async Task EditPersonAsync(string personId)
    {
        var p = _page?.People.FirstOrDefault(x => x.PersonId == personId);
        if (p is null) return;
        var displayName = await DisplayPromptAsync("تعديل الهوية", "اسم العرض:", "حفظ", "إلغاء", initialValue: p.DisplayName);
        if (string.IsNullOrWhiteSpace(displayName)) return;
        var legalName = await DisplayPromptAsync("تعديل الهوية", "الاسم القانوني:", "التالي", "تخطي", initialValue: p.LegalName ?? "");
        var phone = await DisplayPromptAsync("تعديل الهوية", "رقم الهاتف:", "التالي", "تخطي", initialValue: p.Phone ?? "");
        var email = await DisplayPromptAsync("تعديل الهوية", "البريد الإلكتروني:", "حفظ", "تخطي", initialValue: p.Email ?? "");
        var ok = await _api.UpdateIdentityPersonAsync(_token, personId,
            new MobileIdentityPersonMutationRequest(displayName.Trim(), legalName, phone, email));
        await ShowMutationResultAsync(ok, "تم تحديث بيانات الهوية.", "تعذر حفظ التعديلات.");
    }

    private async void OnCreateOccupancyClicked(object? sender, EventArgs e)
    {
        if (_page is null || _page.People.Count == 0 || _page.Buildings.Count == 0 || _page.Apartments.Count == 0)
        {
            await DisplayAlertAsync("إضافة إشغال", "يلزم وجود أشخاص وعمارات وشقق مسجلة أولاً.", "حسناً");
            return;
        }

        var person = await ChooseAsync(_page.People.Where(x => !x.IsArchived).Select(x => (x.DisplayName, x.PersonId)).ToList(), "اختر الشخص");
        if (person is null) return;
        var building = await ChooseAsync(_page.Buildings.Select(x => (x.Name, x.Id)).ToList(), "اختر العمارة");
        if (building is null) return;
        var apartments = _page.Apartments.Where(x => x.ParentId == building.Value.Id).ToList();
        var apartment = await ChooseAsync(apartments.Select(x => ($"شقة {x.Name}", x.Id)).ToList(), "اختر الشقة");
        if (apartment is null) return;
        var typeText = await DisplayActionSheetAsync("نوع الإشغال", "إلغاء", null, "0", "1", "2", "3");
        if (!byte.TryParse(typeText, out var type)) return;
        var primary = await DisplayAlertAsync("الإشغال الأساسي", "هل هذا هو الإشغال الأساسي للشخص؟", "نعم", "لا");
        var notes = await DisplayPromptAsync("ملاحظات", "مرجع أو ملاحظات (اختياري):", "حفظ", "إلغاء");
        try
        {
            var request = new MobileIdentityOccupancyMutationRequest(Guid.Parse(person.Value.Id), building.Value.Id,
                apartment.Value.Id, type, primary, DateTime.UtcNow, notes);
            var ok = await _api.CreateIdentityOccupancyAsync(_token, request);
            await ShowMutationResultAsync(ok, "تم تسجيل الإشغال.", "تعذر تسجيل الإشغال.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create occupancy failed: {ex}");
            await DisplayAlertAsync("إضافة إشغال", "تعذر تسجيل الإشغال. تحقق من أن الشقة تتبع العمارة المختارة.", "حسناً");
        }
    }

    private async void OnGrantRoleClicked(object? sender, EventArgs e)
    {
        if (_page is null || _page.Accounts.Count == 0 || _page.RoleOptions.Count == 0)
        {
            await DisplayAlertAsync("منح دور", "لا توجد حسابات أو أدوار نشطة متاحة.", "حسناً");
            return;
        }
        var account = await ChooseAsync(_page.Accounts.Select(x => ($"{x.PersonName} • {_page.People.FirstOrDefault(p => p.PersonId == x.PersonId)?.Phone ?? "حساب"}", x.AccountId)).ToList(), "اختر الحساب");
        if (account is null) return;
        var role = await ChooseAsync(_page.RoleOptions.Select(x => ($"{x.Name} ({x.Id})", x.Id)).ToList(), "اختر الدور");
        if (role is null) return;
        var scopeChoice = await DisplayActionSheetAsync("نطاق الصلاحية", "إلغاء", null, "عمارة", "شقة", "شخصي");
        if (string.IsNullOrWhiteSpace(scopeChoice) || scopeChoice == "إلغاء") return;
        byte scope = scopeChoice switch { "عمارة" => 1, "شقة" => 2, _ => 3 };
        string? buildingId = null;
        string? apartmentId = null;
        if (scope is 1 or 2)
        {
            var building = await ChooseAsync(_page.Buildings.Select(x => (x.Name, x.Id)).ToList(), "اختر العمارة");
            if (building is null) return;
            buildingId = building.Value.Id;
            if (scope == 2)
            {
                var apt = await ChooseAsync(_page.Apartments.Where(x => x.ParentId == buildingId)
                    .Select(x => ($"شقة {x.Name}", x.Id)).ToList(), "اختر الشقة");
                if (apt is null) return;
                apartmentId = apt.Value.Id;
            }
        }
        var reason = await DisplayPromptAsync("سبب منح الدور", "اكتب سبب الإسناد:", "منح", "إلغاء");
        if (string.IsNullOrWhiteSpace(reason)) return;
        var request = new MobileIdentityRoleMutationRequest(Guid.Parse(account.Value.Id), role.Value.Id,
            scope, buildingId, apartmentId, DateTime.UtcNow, null, reason.Trim());
        var ok = await _api.GrantIdentityRoleAsync(_token, request);
        await ShowMutationResultAsync(ok, "تم منح الدور.", "تعذر منح الدور.");
    }

    private async Task<(string Name, string Id)?> ChooseAsync(List<(string Name, string Id)> options, string title)
    {
        if (options.Count == 0) return null;
        var names = options.Select(x => x.Name).ToArray();
        var selected = await DisplayActionSheetAsync(title, "إلغاء", null, names);
        if (string.IsNullOrWhiteSpace(selected) || selected == "إلغاء") return null;
        var index = Array.IndexOf(names, selected);
        return index >= 0 ? options[index] : null;
    }

    private async Task ShowMutationResultAsync(bool success, string successMessage, string errorMessage)
    {
        await DisplayAlertAsync("إدارة الهوية", success ? successMessage : errorMessage, "حسناً");
        if (success) await LoadAsync();
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();
    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => _ = LoadAsync();
}

public sealed class IdentityInventoryRow(string id, string kind, string title, string details, string status,
    string primaryAction, string secondaryAction, bool hasPrimaryAction, bool hasSecondaryAction)
{
    public string Id { get; } = id;
    public string Kind { get; } = kind;
    public string Title { get; } = title;
    public string Details { get; } = details;
    public string Status { get; } = status;
    public string PrimaryAction { get; } = primaryAction;
    public string SecondaryAction { get; } = secondaryAction;
    public bool HasPrimaryAction { get; } = hasPrimaryAction;
    public bool HasSecondaryAction { get; } = hasSecondaryAction;
}
