using System.Globalization;
using System.Text.Json;
using Path = System.IO.Path;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace BuildingManagement.Mobile;

public sealed class MobileFeaturePage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly string _section;
    private readonly VerticalStackLayout _content = new() { Spacing = 14, Padding = new Thickness(18, 20, 18, 32) };
    private string _token = "";
    private MobileMeResponse? _profile;
    private bool IsResident => string.Equals(_profile?.Role, "resident", StringComparison.OrdinalIgnoreCase);
    private bool IsAdmin => string.Equals(_profile?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    private bool IsSuperAdmin => string.Equals(_profile?.Role, "superadmin", StringComparison.OrdinalIgnoreCase);

    public MobileFeaturePage(MobileApiClient api, string section)
    {
        _api = api;
        _section = section;
        Title = GetTitle(section);
        BackgroundColor = Color.FromArgb("#F5F7F6");
        FlowDirection = MobileLocalization.Direction;
        Content = new ScrollView { Content = _content };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _content.Children.Clear();
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();
            _profile = await _api.GetMeAsync(_token);
            if (_profile is null) throw new UnauthorizedAccessException();
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? _token;
            AddHeader(GetTitle(_section));
            var refresh = AddButton(MobileLocalization.Get("refresh"), LoadAsync);
            refresh.BackgroundColor = Color.FromArgb("#E8F4F0");
            refresh.TextColor = Color.FromArgb("#176B5B");

            switch (_section)
            {
                case "notifications": await LoadNotificationsAsync(); break;
                case "announcements": await LoadAnnouncementsAsync(); break;
                case "maintenance": await LoadMaintenanceAsync(); break;
                case "wallet": await LoadWalletAsync(); break;
                case "polls": await LoadPollsAsync(); break;
                case "platform": await LoadPlatformAsync(); break;
                case "subscriptions": await LoadSubscriptionsAsync(); break;
                case "accounts": await LoadSuperAdminAccountsAsync(); break;
                case "buildings": await LoadSuperAdminBuildingsAsync(); break;
                case "demos": await LoadSuperAdminDemoRequestsAsync(); break;
                case "finance": await LoadFinanceAsync(); break;
                case "reports": await LoadFinancialReportsAsync(); break;
                case "qr": await LoadQrAsync(); break;
                case "building-management": await LoadBuildingManagementAsync(); break;
                case "residents": await LoadManagedResidentsAsync(); break;
                case "cameras": await LoadDvrManagementAsync(); break;
                case "resident-home": await LoadResidentHomeSummaryAsync(); break;
                case "backups": await LoadBackupsAsync(); break;
                case "languages": await LoadLanguageManagementAsync(); break;
                case "phone-corrections": await LoadPhoneCorrectionsAsync(); break;
                default: AddText("This section is not available.", 14); break;
            }
        }
        catch (UnauthorizedAccessException)
        {
            AddText(MobileLocalization.Get("sessionExpired"), 14, "#B42318");
        }
        catch (HttpRequestException ex)
        {
            System.Diagnostics.Debug.WriteLine($"Feature page {_section} failed: {ex}");
            AddText(MobileLocalization.Get("connectionUnavailable"), 14, "#B42318");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Feature page {_section} failed: {ex}");
            AddText(MobileLocalization.Get("loadError"), 14, "#B42318");
        }
    }


    private async Task LoadPlatformAdminPermissionsAsync(Guid adminId, string adminName)
    {
        if (!IsSuperAdmin)
        {
            AddText("إدارة الصلاحيات التفصيلية متاحة لمسؤول المنصة فقط.", 14, "#B42318");
            return;
        }

        var catalog = await _api.GetPlatformPermissionCatalogAsync(_token);
        if (catalog is null || !catalog.Value.TryGetProperty("permissions", out var permissionArray) ||
            permissionArray.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("تعذر تحميل دليل الصلاحيات.");

        var entries = permissionArray.EnumerateArray().Select(item => new
        {
            Key = item.TryGetProperty("key", out var key) ? key.GetString() ?? "" : "",
            Label = item.TryGetProperty("label", out var label) ? label.GetString() ?? "" : "",
            Description = item.TryGetProperty("description", out var description) ? description.GetString() ?? "" : "",
            Category = item.TryGetProperty("category", out var category) ? category.GetString() ?? "Other" : "Other"
        }).Where(item => !string.IsNullOrWhiteSpace(item.Key)).ToArray();

        var templates = catalog.Value.TryGetProperty("templates", out var templateArray) &&
            templateArray.ValueKind == JsonValueKind.Array ? templateArray.EnumerateArray().ToArray() : [];

        var current = await _api.GetPlatformAdminPermissionsAsync(_token, adminId);
        if (current is null || !current.Value.TryGetProperty("permissions", out var selectedArray) ||
            selectedArray.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("تعذر تحميل صلاحيات المسؤول.");
        var selected = selectedArray.EnumerateArray()
            .Select(item => item.GetString() ?? "")
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .ToHashSet(StringComparer.Ordinal);

        async Task RenderAsync()
        {
            _content.Children.Clear();
            AddHeader("صلاحيات مسؤول المبنى");
            AddCard(adminName, $"الصلاحيات المفعّلة حاليًا: {selected.Count} من {entries.Length}\nاختر صلاحيات المسؤول حسب مهامه الفعلية، ثم احفظ التغييرات.");
            AddButton("حفظ الصلاحيات الحالية", async () =>
            {
                if (!await DisplayAlertAsync("حفظ الصلاحيات", $"سيتم استبدال صلاحيات المسؤول الحالية بعدد {selected.Count} صلاحية. متابعة؟", "حفظ", "إلغاء")) return;
                if (!await _api.SavePlatformAdminPermissionsAsync(_token, adminId, selected))
                    throw new InvalidOperationException("تعذر حفظ الصلاحيات.");
                await DisplayAlertAsync("الصلاحيات", "تم حفظ الصلاحيات بنجاح.", "حسناً");
            });
            AddButton("تطبيق قالب جاهز", async () =>
            {
                var templateOptions = templates.Select(item =>
                {
                    var key = item.TryGetProperty("key", out var keyValue) ? keyValue.GetString() ?? "" : "";
                    var count = item.TryGetProperty("permissions", out var list) && list.ValueKind == JsonValueKind.Array ? list.GetArrayLength() : 0;
                    var label = key switch
                    {
                        "full" => "مسؤول كامل",
                        "super" => "مسؤول متقدم",
                        "financial" => "مسؤول مالي",
                        "maintenance" => "مسؤول صيانة",
                        _ => key
                    };
                    return (Key: key, Label: $"{label} ({count})");
                }).ToArray();
                if (templateOptions.Length == 0) return;
                var choice = await DisplayActionSheetAsync("قوالب الصلاحيات", "إلغاء", null, templateOptions.Select(item => item.Label).ToArray());
                var chosen = templateOptions.FirstOrDefault(item => item.Label == choice);
                if (string.IsNullOrWhiteSpace(chosen.Key)) return;
                if (!await DisplayAlertAsync("تطبيق القالب", "سيتم استبدال جميع الصلاحيات الحالية بالقالب المختار. متابعة؟", "تطبيق", "إلغاء")) return;
                var applied = await _api.ApplyPlatformPermissionTemplateAsync(_token, adminId, chosen.Key);
                if (applied is null) throw new InvalidOperationException("تعذر تطبيق قالب الصلاحيات.");
                if (!applied.Value.TryGetProperty("permissions", out var appliedPermissions) ||
                    appliedPermissions.ValueKind != JsonValueKind.Array)
                    throw new InvalidOperationException("لم يرجع الخادم قائمة الصلاحيات الجديدة.");
                selected.Clear();
                foreach (var item in appliedPermissions.EnumerateArray())
                {
                    var key = item.GetString();
                    if (!string.IsNullOrWhiteSpace(key)) selected.Add(key);
                }
                await RenderAsync();
            });
            AddButton("العودة إلى مسؤولي المباني", LoadSuperAdminAdminsAsync);

            foreach (var categoryGroup in entries.GroupBy(item => item.Category).OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase))
            {
                AddText(categoryGroup.Key, 16, "#12433C", true);
                foreach (var permission in categoryGroup.OrderBy(item => item.Label, StringComparer.OrdinalIgnoreCase))
                {
                    var isEnabled = selected.Contains(permission.Key);
                    var card = AddCard($"{(isEnabled ? "✓" : "○")} {permission.Label}",
                        permission.Description, permission.Key);
                    AddButton(isEnabled ? "إلغاء هذه الصلاحية" : "تفعيل هذه الصلاحية", async () =>
                    {
                        if (isEnabled) selected.Remove(permission.Key);
                        else selected.Add(permission.Key);
                        await RenderAsync();
                    }, card);
                }
            }
        }

        await RenderAsync();
    }

    private async Task LoadPhoneCorrectionsAsync()
    {
        if (IsResident)
        {
            AddCard("طلب تصحيح رقم الهاتف",
                "يمكنك إرسال رقم جديد بصيغة دولية مثل +201xxxxxxxxx. لن يتغير رقمك فورًا؛ يجب أن يراجعه مسؤول المبنى أو مسؤول المنصة.");
            AddButton("إرسال طلب تصحيح الرقم", async () =>
            {
                var phone = await DisplayPromptAsync("تصحيح رقم الهاتف",
                    "أدخل الرقم الجديد بصيغة دولية تبدأ بعلامة +.", keyboard: Keyboard.Telephone);
                if (string.IsNullOrWhiteSpace(phone)) return;
                phone = phone.Trim().Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "");
                if (phone.Length is < 9 or > 16 || phone[0] != '+' || phone.Skip(1).Any(ch => !char.IsDigit(ch)))
                {
                    await DisplayAlertAsync("رقم الهاتف", "أدخل رقمًا دوليًا صحيحًا مثل +201xxxxxxxxx.", "حسناً");
                    return;
                }
                if (!await DisplayAlertAsync("تأكيد الطلب",
                    $"سيتم إرسال الرقم {phone} للمراجعة، ولن يتغير رقم الحساب قبل الموافقة. متابعة؟",
                    "إرسال", "إلغاء")) return;
                var result = await _api.SubmitResidentPhoneCorrectionAsync(_token, phone);
                await DisplayAlertAsync("طلب تصحيح الرقم",
                    result?.ToString() ?? "تعذر إرسال الطلب. قد يكون هناك طلب سابق قيد المراجعة أو تعارض في رقم الهاتف.",
                    "حسناً");
            });
            return;
        }

        if ((!IsAdmin && !IsSuperAdmin) ||
            (IsAdmin && !_profile!.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase)))
        {
            AddText("مراجعة طلبات تصحيح الهاتف تتطلب صلاحية إدارة السكان.", 14, "#B42318");
            return;
        }

        AddText("طلبات تصحيح أرقام الهواتف قيد المراجعة", 16, "#12433C", true);
        AddText("تأكد من هوية الساكن والرقم الجديد قبل الموافقة. الموافقة تغيّر رقم الشخص وتدوّر Security Stamp للحساب المرتبط.", 13, "#66756D");
        var queue = await _api.GetPhoneCorrectionQueueAsync(_token);
        if (queue is null) throw new UnauthorizedAccessException();
        if (queue.Value.ValueKind != JsonValueKind.Array || queue.Value.GetArrayLength() == 0)
        {
            AddEmpty("لا توجد طلبات معلقة حاليًا.");
            return;
        }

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
            var card = AddCard(person ?? "ساكن",
                $"الرقم الحالي: {previous}\nالرقم المطلوب: {requested}\nالشقة: {apartment}\nالمبنى: {building}",
                $"تاريخ الطلب: {date}");
            AddButton("موافقة على تغيير الرقم", async () =>
            {
                var reason = await DisplayPromptAsync("موافقة على الطلب",
                    "اكتب سبب المراجعة أو مستند التحقق (مطلوب).", maxLength: 500);
                if (string.IsNullOrWhiteSpace(reason)) return;
                if (!await DisplayAlertAsync("تأكيد تغيير الهوية",
                    $"سيتم تغيير رقم {person} من {previous} إلى {requested}، وقد تُطلب إعادة تسجيل الدخول للحساب المرتبط. هل تحققت من ملكية الرقم؟",
                    "موافقة وتغيير", "إلغاء")) return;
                var reviewed = await _api.ReviewPhoneCorrectionAsync(_token, requestId, true, reason.Trim());
                await DisplayAlertAsync("مراجعة الطلب", reviewed?.ToString() ?? "تعذر اعتماد الطلب.", "حسناً");
                await LoadAsync();
            }, card);
            AddButton("رفض الطلب", async () =>
            {
                var reason = await DisplayPromptAsync("رفض طلب تصحيح الرقم", "سبب الرفض (مطلوب).", maxLength: 500);
                if (string.IsNullOrWhiteSpace(reason)) return;
                if (!await DisplayAlertAsync("تأكيد الرفض", "هل تريد رفض طلب تغيير رقم الهاتف؟", "رفض", "إلغاء")) return;
                var reviewed = await _api.ReviewPhoneCorrectionAsync(_token, requestId, false, reason.Trim());
                await DisplayAlertAsync("مراجعة الطلب", reviewed?.ToString() ?? "تعذر رفض الطلب.", "حسناً");
                await LoadAsync();
            }, card);
        }
    }

    private async Task LoadLanguageManagementAsync()
    {
        if (!IsSuperAdmin || !_profile!.Permissions.Contains("settings.manage.global", StringComparer.OrdinalIgnoreCase))
        {
            AddText("إدارة اللغات والترجمات متاحة لمسؤول المنصة بصلاحية إدارة الإعدادات العامة فقط.", 14, "#B42318");
            return;
        }

        string? selectedCulture = null;
        string? selectedCategory = null;
        string? searchText = null;
        var missingOnly = false;

        async Task RenderAsync()
        {
            var page = await _api.GetLanguageAdminPageAsync(_token, selectedCulture, selectedCategory, searchText, missingOnly);
            if (page is null) throw new UnauthorizedAccessException();
            _content.Children.Clear();
            AddHeader("إدارة اللغات والترجمات");
            var languages = page.Value.TryGetProperty("languages", out var languageArray) && languageArray.ValueKind == JsonValueKind.Array
                ? languageArray.EnumerateArray().ToArray() : [];
            var totalKeys = page.Value.TryGetProperty("totalKeys", out var totalValue) ? totalValue.ToString() : "0";
            var missingCount = page.Value.TryGetProperty("missingCount", out var missingValue) ? missingValue.ToString() : "0";
            AddCard("ملخص الترجمة", $"إجمالي المفاتيح: {totalKeys}\nالترجمات الناقصة أو غير الصالحة: {missingCount}\nاللغة الحالية: {selectedCulture ?? "الافتراضية"}");

            AddButton("اختيار اللغة", async () =>
            {
                var options = languages.Select(x =>
                {
                    var code = x.TryGetProperty("cultureCode", out var c) ? c.GetString() ?? "" : "";
                    var native = x.TryGetProperty("nativeName", out var n) ? n.GetString() ?? code : code;
                    var enabled = x.TryGetProperty("isEnabled", out var e) && e.ValueKind == JsonValueKind.True;
                    return (Code: code, Label: $"{native} ({code}){(enabled ? "" : " — متوقفة")}");
                }).ToArray();
                var choice = await DisplayActionSheetAsync("اختر لغة الترجمة", "إلغاء", null, options.Select(x => x.Label).ToArray());
                var match = options.FirstOrDefault(x => x.Label == choice);
                if (string.IsNullOrWhiteSpace(match.Code)) return;
                selectedCulture = match.Code;
                await RenderAsync();
            });

            AddButton("بحث في مفاتيح الترجمة", async () =>
            {
                var value = await DisplayPromptAsync("البحث", "ابحث باسم المفتاح أو مجموعة المصدر أو الوصف.", initialValue: searchText);
                if (value is null) return;
                searchText = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                await RenderAsync();
            });

            AddButton(missingOnly ? "عرض كل الترجمات" : "عرض الناقص وغير الصالح فقط", async () =>
            {
                missingOnly = !missingOnly;
                await RenderAsync();
            });

            if (page.Value.TryGetProperty("groups", out var groups) && groups.ValueKind == JsonValueKind.Array)
            {
                var categories = groups.EnumerateArray()
                    .Select(x => x.TryGetProperty("category", out var category) ? category.GetString() : null)
                    .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                AddButton("تصفية حسب القسم", async () =>
                {
                    var choices = new[] { "كل الأقسام" }.Concat(categories!).ToArray();
                    var selected = await DisplayActionSheetAsync("قسم الترجمة", "إلغاء", null, choices);
                    if (selected == "إلغاء" || string.IsNullOrWhiteSpace(selected)) return;
                    selectedCategory = selected == "كل الأقسام" ? null : selected;
                    await RenderAsync();
                });
            }

            AddText("إدارة اللغات", 16, "#12433C", true);
            AddButton("إضافة لغة جديدة", async () =>
            {
                var culture = await DisplayPromptAsync("لغة جديدة", "رمز الثقافة مثل fr أو de أو ar-SA");
                if (string.IsNullOrWhiteSpace(culture)) return;
                var english = await DisplayPromptAsync("لغة جديدة", "الاسم باللغة الإنجليزية");
                if (string.IsNullOrWhiteSpace(english)) return;
                var native = await DisplayPromptAsync("لغة جديدة", "الاسم المحلي");
                if (string.IsNullOrWhiteSpace(native)) return;
                var direction = await DisplayActionSheetAsync("اتجاه الكتابة", "إلغاء", null, "LTR", "RTL");
                if (direction is not ("LTR" or "RTL")) return;
                var fallback = await DisplayPromptAsync("لغة جديدة", "رمز لغة احتياطية (اختياري)");
                var flag = await DisplayPromptAsync("لغة جديدة", "رمز العلم أو Emoji (اختياري)");
                var enabled = await DisplayAlertAsync("تفعيل اللغة", "هل تريد تفعيل اللغة فورًا؟", "تفعيل", "حفظ كمتوقفة");
                var makeDefault = await DisplayAlertAsync("اللغة الافتراضية", "هل تريد جعلها اللغة الافتراضية للمنصة؟", "نعم", "لا");
                var result = await _api.SavePlatformLanguageAsync(_token, new
                {
                    culture = culture.Trim(), englishName = english.Trim(), nativeName = native.Trim(),
                    direction, fallbackCulture = string.IsNullOrWhiteSpace(fallback) ? null : fallback.Trim(),
                    flag = string.IsNullOrWhiteSpace(flag) ? null : flag.Trim(), enabled,
                    isDefault = makeDefault, sortOrder = languages.Length + 1
                });
                await DisplayAlertAsync("إدارة اللغات", result?.ToString() ?? "تعذر حفظ اللغة.", "حسناً");
                selectedCulture = culture.Trim();
                await RenderAsync();
            });

            foreach (var language in languages)
            {
                var code = language.TryGetProperty("cultureCode", out var c) ? c.GetString() ?? "" : "";
                var englishName = language.TryGetProperty("englishName", out var en) ? en.GetString() ?? "" : "";
                var nativeName = language.TryGetProperty("nativeName", out var nn) ? nn.GetString() ?? "" : "";
                var direction = language.TryGetProperty("direction", out var dir) ? dir.GetString() ?? "LTR" : "LTR";
                var fallback = language.TryGetProperty("fallbackCulture", out var fb) ? fb.GetString() : null;
                var flag = language.TryGetProperty("flag", out var fl) ? fl.GetString() : null;
                var enabled = language.TryGetProperty("isEnabled", out var enb) && enb.ValueKind == JsonValueKind.True;
                var isDefault = language.TryGetProperty("isDefault", out var def) && def.ValueKind == JsonValueKind.True;
                var sort = language.TryGetProperty("sortOrder", out var so) && so.TryGetInt32(out var sortValue) ? sortValue : 0;
                var card = AddCard($"{nativeName} ({code})",
                    $"{englishName}\nالاتجاه: {direction} • {(enabled ? "مفعّلة" : "متوقفة")} • {(isDefault ? "افتراضية" : "غير افتراضية")}",
                    $"Fallback: {fallback ?? "—"} • الترتيب: {sort} • {flag}");
                AddButton("تعديل إعدادات اللغة", async () =>
                {
                    var newEnglish = await DisplayPromptAsync("تعديل اللغة", "الاسم الإنجليزي", initialValue: englishName);
                    if (newEnglish is null) return;
                    var newNative = await DisplayPromptAsync("تعديل اللغة", "الاسم المحلي", initialValue: nativeName);
                    if (newNative is null) return;
                    var newDirection = await DisplayActionSheetAsync("اتجاه الكتابة", "إلغاء", null, "LTR", "RTL");
                    if (newDirection is not ("LTR" or "RTL")) newDirection = direction;
                    var newFallback = await DisplayPromptAsync("تعديل اللغة", "اللغة الاحتياطية (اتركه فارغًا للإلغاء)", initialValue: fallback ?? "");
                    if (newFallback is null) return;
                    var newFlag = await DisplayPromptAsync("تعديل اللغة", "العلم", initialValue: flag ?? "");
                    if (newFlag is null) return;
                    var enableChoice = await DisplayActionSheetAsync("حالة اللغة", "إلغاء", null, "مفعّلة", "متوقفة");
                    if (enableChoice == "إلغاء" || string.IsNullOrWhiteSpace(enableChoice)) return;
                    var defaultChoice = await DisplayAlertAsync("اللغة الافتراضية", "هل تجعل هذه اللغة الافتراضية؟", "نعم", "لا");
                    var updated = await _api.SavePlatformLanguageAsync(_token, new
                    {
                        culture = code, englishName = newEnglish.Trim(), nativeName = newNative.Trim(),
                        direction = newDirection, fallbackCulture = string.IsNullOrWhiteSpace(newFallback) ? null : newFallback.Trim(),
                        flag = string.IsNullOrWhiteSpace(newFlag) ? null : newFlag.Trim(),
                        enabled = enableChoice == "مفعّلة", isDefault = defaultChoice, sortOrder = sort
                    });
                    await DisplayAlertAsync("إدارة اللغات", updated?.ToString() ?? "تعذر تحديث اللغة.", "حسناً");
                    await RenderAsync();
                }, card);
            }

            AddText("تحرير الترجمات", 16, "#12433C", true);
            if (page.Value.TryGetProperty("translations", out var translations) && translations.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in translations.EnumerateArray())
                {
                    var key = entry.TryGetProperty("key", out var keyValue) ? keyValue.GetString() ?? "" : "";
                    var category = entry.TryGetProperty("category", out var cat) ? cat.GetString() ?? "Shared" : "Shared";
                    var sourceGroup = entry.TryGetProperty("sourceGroup", out var sg) ? sg.GetString() ?? "Shared" : "Shared";
                    var description = entry.TryGetProperty("description", out var desc) ? desc.GetString() : null;
                    var value = entry.TryGetProperty("value", out var val) ? val.GetString() ?? "" : "";
                    var isMissing = entry.TryGetProperty("isMissing", out var miss) && miss.ValueKind == JsonValueKind.True;
                    var isInvalid = entry.TryGetProperty("isInvalid", out var invalid) && invalid.ValueKind == JsonValueKind.True;
                    var languageCount = entry.TryGetProperty("languageCount", out var lc) ? lc.ToString() : "0";
                    var card = AddCard(key, string.IsNullOrWhiteSpace(value) ? "لا توجد ترجمة محفوظة أو مورد مطابق." : value,
                        $"{category} • {sourceGroup} • لغات مكتملة: {languageCount} • {(isInvalid ? "غير صالحة" : isMissing ? "ناقصة" : "متاحة")}");
                    AddButton("تعديل الترجمة", async () =>
                    {
                        var targetCulture = selectedCulture;
                        if (string.IsNullOrWhiteSpace(targetCulture))
                        {
                            await DisplayAlertAsync("الترجمة", "اختر اللغة أولاً.", "حسناً");
                            return;
                        }
                        var newValue = await DisplayPromptAsync("تعديل الترجمة", $"المفتاح: {key}", initialValue: value, maxLength: 4000);
                        if (newValue is null) return;
                        var saved = await _api.SavePlatformTranslationAsync(_token, new
                        {
                            key, category, sourceGroup, description, culture = targetCulture, value = newValue
                        });
                        await DisplayAlertAsync("الترجمة", saved?.ToString() ?? "تعذر حفظ الترجمة.", "حسناً");
                        await RenderAsync();
                    }, card);
                }
                if (!translations.EnumerateArray().Any()) AddEmpty("لا توجد مفاتيح مطابقة للفلاتر الحالية.");
            }

            AddText("الاستيراد والتصدير", 16, "#12433C", true);
            AddButton("تنزيل قالب Excel", async () =>
            {
                var file = await _api.DownloadTranslationFileAsync(_token, true);
                if (file is null || file.Bytes.Length == 0) throw new InvalidOperationException("تعذر تنزيل قالب Excel.");
                await ShareBackupAsync(file.Bytes, "translations-template.xlsx");
            });
            AddButton("تصدير الترجمات CSV", async () =>
            {
                var file = await _api.DownloadTranslationFileAsync(_token, false);
                if (file is null || file.Bytes.Length == 0) throw new InvalidOperationException("تعذر تصدير الترجمات.");
                await ShareBackupAsync(file.Bytes, "translations.csv");
            });
            AddButton("معاينة استيراد Excel", async () =>
            {
                var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "اختر ملف Excel للترجمات" });
                if (picked is null) return;
                if (!string.Equals(Path.GetExtension(picked.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("اختر ملف XLSX فقط.");
                await using var input = await picked.OpenReadAsync();
                using var memory = new MemoryStream();
                var buffer = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(buffer)) > 0)
                {
                    if (memory.Length + read > 5L * 1024 * 1024)
                        throw new InvalidOperationException("حجم ملف Excel يجب ألا يتجاوز 5 ميجابايت.");
                    await memory.WriteAsync(buffer.AsMemory(0, read));
                }
                var bytes = memory.ToArray();
                var preview = await _api.PreviewTranslationWorkbookAsync(_token, picked.FileName, bytes);
                if (preview is null) throw new UnauthorizedAccessException();
                var total = preview.Value.TryGetProperty("totalRows", out var tr) ? tr.ToString() : "0";
                var create = preview.Value.TryGetProperty("createCount", out var cr) ? cr.ToString() : "0";
                var update = preview.Value.TryGetProperty("updateCount", out var up) ? up.ToString() : "0";
                var unchanged = preview.Value.TryGetProperty("unchangedCount", out var un) ? un.ToString() : "0";
                var skipped = preview.Value.TryGetProperty("skippedCount", out var sk) ? sk.ToString() : "0";
                var invalid = preview.Value.TryGetProperty("invalidCount", out var iv) ? iv.ToString() : "0";
                var hash = preview.Value.TryGetProperty("sha256", out var sh) ? sh.GetString() : null;
                var summary = $"الصفوف: {total}\nجديد: {create} • تحديث: {update}\nبدون تغيير: {unchanged} • متخطى: {skipped}\nغير صالح: {invalid}";
                var confirm = await DisplayAlertAsync("معاينة الاستيراد", summary + "\n\nلن يتم حفظ أي شيء قبل التأكيد. هل تريد الاستيراد؟", "تأكيد الاستيراد", "إلغاء");
                if (!confirm) return;
                if (string.IsNullOrWhiteSpace(hash)) throw new InvalidOperationException("لم يرجع الخادم بصمة الملف المطلوبة للتأكيد.");
                if (int.TryParse(invalid, out var invalidCount) && invalidCount > 0)
                    throw new InvalidOperationException("الملف يحتوي على صفوف غير صالحة؛ أصلحها ثم أعد المعاينة.");
                var imported = await _api.ConfirmTranslationWorkbookImportAsync(_token, picked.FileName, bytes, hash);
                if (imported is null) throw new UnauthorizedAccessException();
                await DisplayAlertAsync("استيراد الترجمات", imported.Value.ToString(), "حسناً");
                await RenderAsync();
            });
            AddButton("فحص ملفات المشروع لاكتشاف مفاتيح جديدة", async () =>
            {
                if (!await DisplayAlertAsync("فحص مفاتيح الترجمة", "سيقوم الخادم بفحص ملفات المشروع وإضافة المفاتيح المكتشفة إلى كتالوج الترجمة. متابعة؟", "بدء الفحص", "إلغاء")) return;
                var result = await _api.ScanPlatformTranslationsAsync(_token);
                await DisplayAlertAsync("فحص الترجمة", result?.ToString() ?? "تعذر إتمام الفحص.", "حسناً");
                await RenderAsync();
            });
        }

        await RenderAsync();
    }

    private async Task LoadBackupsAsync()
    {
        if (!IsSuperAdmin)
        {
            AddText("إدارة النسخ الاحتياطي متاحة للسوبر أدمن فقط.", 14, "#B42318");
            return;
        }

        var permissions = _profile!.Permissions;
        var canCreate = permissions.Contains("backup.create", StringComparer.OrdinalIgnoreCase);
        var canRestore = permissions.Contains("backup.restore", StringComparer.OrdinalIgnoreCase);
        var inventory = await _api.GetBackupInventoryAsync(_token);
        if (inventory is null)
        {
            AddText("تعذر تحميل بيانات النسخ الاحتياطي.", 14, "#B42318");
            return;
        }

        if (inventory.Value.TryGetProperty("stats", out var stats))
            AddCard("حالة النسخ الاحتياطي", stats.ToString());

        var collections = new List<string>();
        if (inventory.Value.TryGetProperty("collections", out var known) && known.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in known.EnumerateArray())
                if (item.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String &&
                    !string.IsNullOrWhiteSpace(name.GetString()))
                    collections.Add(name.GetString()!);
        }

        if (canCreate && collections.Count > 0)
        {
            AddText($"مجموعات البيانات المتاحة: {collections.Count}", 13, "#66756D");
            AddButton("إنشاء نسخة احتياطية كاملة ومشاركتها", async () =>
            {
                var confirmed = await DisplayAlertAsync("إنشاء نسخة احتياطية",
                    "سيتم إنشاء ملف ZIP يحتوي على كل مجموعات البيانات المتاحة. هل تريد المتابعة؟", "إنشاء", "إلغاء");
                if (!confirmed) return;
                var backup = await _api.CreateFullBackupAsync(_token, collections);
                if (backup is null || backup.Bytes.Length == 0)
                    throw new InvalidOperationException("لم يتم إنشاء ملف النسخة الاحتياطية.");
                await ShareBackupAsync(backup.Bytes, "building-management-backup.zip");
                await DisplayAlertAsync("النسخ الاحتياطي", "تم إنشاء الملف وتجهيزه للمشاركة.", "حسناً");
            });

            if (inventory.Value.TryGetProperty("schedule", out var schedule) && schedule.ValueKind == JsonValueKind.Object)
            {
                var enabled = schedule.TryGetProperty("enabled", out var enabledValue) && enabledValue.ValueKind == JsonValueKind.True;
                var frequency = schedule.TryGetProperty("frequency", out var frequencyValue) ? frequencyValue.GetString() ?? "daily" : "daily";
                var hour = schedule.TryGetProperty("hour", out var hourValue) && hourValue.TryGetInt32(out var parsedHour) ? parsedHour : 2;
                var retention = schedule.TryGetProperty("maxBackupsToKeep", out var retentionValue) && retentionValue.TryGetInt32(out var parsedRetention) ? parsedRetention : 7;
                var currentCollections = schedule.TryGetProperty("collections", out var savedCollections) && savedCollections.ValueKind == JsonValueKind.Array
                    ? savedCollections.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
                    : new List<string>();
                if (currentCollections.Count == 0) currentCollections = collections.ToList();
                var dayOfWeek = schedule.TryGetProperty("dayOfWeek", out var dow) && dow.ValueKind == JsonValueKind.Number && dow.TryGetInt32(out var dowValue) ? dowValue : (int?)null;
                var dayOfMonth = schedule.TryGetProperty("dayOfMonth", out var dom) && dom.ValueKind == JsonValueKind.Number && dom.TryGetInt32(out var domValue) ? domValue : (int?)null;

                var scheduleCard = AddCard("النسخ الاحتياطي التلقائي",
                    $"الحالة: {(enabled ? "مفعّل" : "متوقف")}\nالتكرار: {frequency}\nالساعة UTC: {hour:00}:00\nالاحتفاظ: {retention} نسخة\nمجموعات البيانات: {currentCollections.Count}");
                AddButton("تعديل الجدولة", async () =>
                {
                    var enabledChoice = await DisplayActionSheetAsync("حالة الجدولة", "إلغاء", null, "مفعّل", "متوقف");
                    if (enabledChoice == "إلغاء" || string.IsNullOrWhiteSpace(enabledChoice)) return;
                    var frequencyChoice = await DisplayActionSheetAsync("تكرار النسخ", "إلغاء", null, "يومي", "أسبوعي", "شهري");
                    if (frequencyChoice == "إلغاء" || string.IsNullOrWhiteSpace(frequencyChoice)) return;
                    var frequencyValueText = frequencyChoice switch { "أسبوعي" => "weekly", "شهري" => "monthly", _ => "daily" };
                    var hourText = await DisplayPromptAsync("ساعة النسخ", "أدخل الساعة بتوقيت UTC من 0 إلى 23.", "حفظ", "إلغاء",
                        initialValue: hour.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
                    if (!int.TryParse(hourText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var newHour) || newHour is < 0 or > 23) return;
                    var retentionText = await DisplayPromptAsync("الاحتفاظ بالنسخ", "عدد النسخ المطلوب الاحتفاظ بها (1 إلى 30).", "حفظ", "إلغاء",
                        initialValue: retention.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
                    if (!int.TryParse(retentionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var newRetention) || newRetention is < 1 or > 30) return;

                    var newDayOfWeek = dayOfWeek;
                    var newDayOfMonth = dayOfMonth;
                    if (frequencyValueText == "weekly")
                    {
                        var dayText = await DisplayPromptAsync("يوم الأسبوع", "أدخل رقم اليوم: الأحد 0 إلى السبت 6.", "حفظ", "إلغاء",
                            initialValue: (dayOfWeek ?? 0).ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
                        if (!int.TryParse(dayText, out var parsedDay) || parsedDay is < 0 or > 6) return;
                        newDayOfWeek = parsedDay;
                    }
                    if (frequencyValueText == "monthly")
                    {
                        var dayText = await DisplayPromptAsync("يوم الشهر", "أدخل يوم الشهر من 1 إلى 31.", "حفظ", "إلغاء",
                            initialValue: (dayOfMonth ?? 1).ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
                        if (!int.TryParse(dayText, out var parsedDay) || parsedDay is < 1 or > 31) return;
                        newDayOfMonth = parsedDay;
                    }

                    var payload = JsonSerializer.SerializeToElement(new
                    {
                        enabled = enabledChoice == "مفعّل",
                        frequency = frequencyValueText,
                        hour = newHour,
                        dayOfWeek = newDayOfWeek,
                        dayOfMonth = newDayOfMonth,
                        collections = currentCollections,
                        maxBackupsToKeep = newRetention
                    });
                    await _api.SaveBackupScheduleAsync(_token, payload);
                    await DisplayAlertAsync("النسخ الاحتياطي", "تم حفظ إعدادات الجدولة.", "حسناً");
                    await LoadAsync();
                }, scheduleCard);

                AddButton("تشغيل النسخ المجدول الآن", async () =>
                {
                    var confirmed = await DisplayAlertAsync("تشغيل نسخة احتياطية",
                        "سيبدأ إنشاء نسخة باستخدام مجموعات البيانات المحفوظة في إعدادات الجدولة. متابعة؟", "تشغيل", "إلغاء");
                    if (!confirmed) return;
                    await _api.RunScheduledBackupNowAsync(_token);
                    await DisplayAlertAsync("النسخ الاحتياطي", "تم إرسال طلب تشغيل النسخة المجدولة.", "حسناً");
                    await LoadAsync();
                }, scheduleCard);
            }
        }

        if (canRestore)
        {
            AddText("استعادة نسخة احتياطية", 16, "#12433C", true);
            AddText("اختر ملف ZIP لمعاينته أولاً. لن يتم تعديل البيانات قبل اختيار المجموعات وتأكيد الاستعادة.", 13, "#66756D");
            AddButton("اختيار ملف ومعاينة محتوياته", async () =>
            {
                var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "اختر نسخة ZIP الاحتياطية" });
                if (picked is null) return;
                if (!string.Equals(Path.GetExtension(picked.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("يجب اختيار ملف ZIP.");
                await using var source = await picked.OpenReadAsync();
                using var memory = new MemoryStream();
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    if (memory.Length + read > 100L * 1024 * 1024)
                        throw new InvalidOperationException("حجم ملف النسخة يجب ألا يتجاوز 100 ميجابايت.");
                    await memory.WriteAsync(buffer.AsMemory(0, read));
                }
                var preview = await _api.PreviewBackupRestoreAsync(_token, picked.FileName, memory.ToArray());
                if (preview is null) throw new UnauthorizedAccessException();
                if (!preview.Value.TryGetProperty("restoreSessionId", out var sessionValue) ||
                    string.IsNullOrWhiteSpace(sessionValue.GetString()))
                    throw new InvalidOperationException("لم يرجع الخادم جلسة معاينة صالحة.");
                var sessionId = sessionValue.GetString()!;
                var selected = new List<(string Name, CheckBox Check)>();
                var previewName = preview.Value.TryGetProperty("fileName", out var nameValue) ? nameValue.GetString() : picked.FileName;
                var previewSize = preview.Value.TryGetProperty("fileSize", out var sizeValue) ? sizeValue.ToString() : "";
                var previewCard = AddCard("نتيجة المعاينة", $"{previewName}\nالحجم: {previewSize}\nلم يتم تنفيذ الاستعادة بعد.");
                if (preview.Value.TryGetProperty("collections", out var previewCollections) && previewCollections.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in previewCollections.EnumerateArray())
                    {
                        var collectionName = item.TryGetProperty("collection", out var collectionValue) ? collectionValue.GetString() : null;
                        if (string.IsNullOrWhiteSpace(collectionName)) continue;
                        var count = item.TryGetProperty("docCount", out var countValue) ? countValue.ToString() : "—";
                        var label = item.TryGetProperty("labelAr", out var labelValue) ? labelValue.GetString() : collectionName;
                        var isSelected = item.TryGetProperty("selected", out var selectedValue) && selectedValue.ValueKind == JsonValueKind.True;
                        var check = new CheckBox { IsChecked = isSelected, VerticalOptions = LayoutOptions.Center };
                        selected.Add((collectionName, check));
                        if (previewCard.Content is VerticalStackLayout stack)
                        {
                            stack.Children.Add(new HorizontalStackLayout
                            {
                                Spacing = 8,
                                Children =
                                {
                                    check,
                                    new Label { Text = $"{label} ({collectionName}) — {count} سجل", VerticalOptions = LayoutOptions.Center, FontSize = 13, TextColor = Color.FromArgb("#344740") }
                                }
                            });
                        }
                    }
                }
                if (selected.Count == 0) throw new InvalidOperationException("ملف النسخة لا يحتوي على مجموعات بيانات قابلة للاستعادة.");
                AddButton("تنفيذ الاستعادة للمجموعات المحددة", async () =>
                {
                    var chosen = selected.Where(x => x.Check.IsChecked).Select(x => x.Name).ToList();
                    if (chosen.Count == 0)
                    {
                        await DisplayAlertAsync("استعادة النسخة", "حدد مجموعة بيانات واحدة على الأقل.", "حسناً");
                        return;
                    }
                    var mode = await DisplayActionSheetAsync("طريقة الاستعادة", "إلغاء", null,
                        "دمج مع البيانات الحالية دون استبدال", "استبدال البيانات الموجودة");
                    if (mode == "إلغاء" || string.IsNullOrWhiteSpace(mode)) return;
                    var overwrite = mode == "استبدال البيانات الموجودة";
                    if (overwrite)
                    {
                        var destructiveConfirmed = await DisplayAlertAsync("تأكيد الاستبدال",
                            "تحذير: قد يؤدي الاستبدال إلى تغيير بيانات موجودة. هل راجعت المجموعات المحددة وتريد الاستمرار؟",
                            "نعم، استبدال", "إلغاء");
                        if (!destructiveConfirmed) return;
                    }
                    else
                    {
                        var mergeConfirmed = await DisplayAlertAsync("تأكيد الاستعادة",
                            $"سيتم استعادة {chosen.Count} مجموعة دون طلب استبدال البيانات الموجودة. هل تريد المتابعة؟",
                            "تنفيذ الاستعادة", "إلغاء");
                        if (!mergeConfirmed) return;
                    }

                    var result = await _api.ExecuteBackupRestoreAsync(_token, sessionId, chosen, overwrite);
                    if (result is null) throw new UnauthorizedAccessException();
                    var summary = result.Value.ToString();
                    await DisplayAlertAsync("نتيجة الاستعادة", summary, "حسناً");
                    await LoadAsync();
                }, previewCard);
            });
        }

        if (inventory.Value.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
        {
            AddText("النسخ المحفوظة على الخادم", 16, "#12433C", true);
            foreach (var file in files.EnumerateArray())
            {
                var fileName = file.TryGetProperty("fileName", out var fn) ? fn.GetString() : null;
                if (string.IsNullOrWhiteSpace(fileName)) continue;
                var size = file.TryGetProperty("fileSize", out var fs) ? fs.ToString() : "";
                var card = AddCard(fileName, $"الحجم: {size}");
                if (permissions.Contains("backup.download", StringComparer.OrdinalIgnoreCase))
                    AddButton("تنزيل ومشاركة", async () =>
                    {
                        var downloaded = await _api.DownloadBackupAsync(_token, fileName);
                        if (downloaded is null || downloaded.Bytes.Length == 0)
                            throw new InvalidOperationException("ملف النسخة غير متاح.");
                        await ShareBackupAsync(downloaded.Bytes, fileName);
                    }, card);
                if (permissions.Contains("backup.delete", StringComparer.OrdinalIgnoreCase))
                    AddButton("حذف النسخة", async () =>
                    {
                        var confirmed = await DisplayAlertAsync("حذف نسخة احتياطية", $"هل تريد حذف {fileName}؟", "حذف", "إلغاء");
                        if (!confirmed) return;
                        if (!await _api.DeleteBackupAsync(_token, fileName))
                            throw new InvalidOperationException("تعذر حذف النسخة الاحتياطية.");
                        await LoadAsync();
                    }, card);
            }
            if (!files.EnumerateArray().Any()) AddEmpty("لا توجد نسخ احتياطية محفوظة على الخادم.");
        }
    }

    private static async Task ShareBackupAsync(byte[] bytes, string suggestedName)
    {
        var safeName = string.Concat(suggestedName.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_'));
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "backup.zip";
        var path = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N") + "-" + safeName);
        await File.WriteAllBytesAsync(path, bytes);
        await Share.Default.RequestAsync(new ShareFileRequest("BuildingManagement backup", new ShareFile(path)));
    }

    private async Task LoadNotificationsAsync()
    {
        AddButton("تعليم الكل كمقروء", async () =>
        {
            var marked = await _api.MarkAllNotificationsReadAsync(_token);
            if (marked is null)
            {
                await DisplayAlertAsync("الإشعارات", "تعذر تحديث حالة الإشعارات.", "حسناً");
                return;
            }
            await DisplayAlertAsync("الإشعارات", $"تم تعليم {marked.Value} إشعار كمقروء.", "حسناً");
            await LoadAsync();
        });
        var page = await _api.GetNotificationsAsync(_token, 1, 50);
        if (page is null || page.Items.Count == 0) { AddEmpty(MobileLocalization.Get("noNotifications")); return; }
        AddText($"{MobileLocalization.Get("unread")}: {page.UnreadCount}   •   {MobileLocalization.Get("total")}: {page.TotalItems}", 13, "#66756D");
        foreach (var item in page.Items)
        {
            var card = AddCard(item.Title, item.Body, $"{item.CreatedAtUtc.ToLocalTime():g}  •  {(item.IsRead ? "مقروء" : "جديد")}");
            if (!item.IsRead)
                AddButton(MobileLocalization.Get("markRead"), async () =>
                {
                    await _api.MarkNotificationReadAsync(_token, item.Id);
                    await LoadAsync();
                }, card);
        }
    }

    private async Task LoadAnnouncementsAsync()
    {
        if (IsResident)
        {
            var page = await _api.GetAnnouncementsAsync(_token, 1, 50);
            if (page is null || page.Items.Count == 0)
            {
                AddEmpty("لا توجد إعلانات لهذا المبنى حاليًا.");
                return;
            }
            AddText($"غير مقروء: {page.UnreadCount} • الإجمالي: {page.TotalItems}", 13, "#66756D");
            foreach (var item in page.Items)
            {
                var card = AddCard(item.Title, item.Body,
                    $"{item.CreatedAtUtc.ToLocalTime():g} • {(item.IsRead ? "مقروء" : "جديد")}");
                if (!item.IsRead)
                    AddButton(MobileLocalization.Get("markRead"), async () =>
                    {
                        await _api.MarkNotificationReadAsync(_token, item.Id);
                        await LoadAsync();
                    }, card);
            }
            return;
        }
        if (!IsAdmin || !_profile!.Permissions.Contains("notification.dispatch", StringComparer.OrdinalIgnoreCase))
        {
            AddText("ليس لديك صلاحية نشر الإعلانات.", 14, "#B42318");
            return;
        }
        AddText("إرسال إعلان إلى جميع الشقق النشطة في المبنى.", 13, "#66756D");
        var title = new Entry { Placeholder = "عنوان الإعلان", BackgroundColor = Colors.White };
        var body = new Editor { Placeholder = "نص الإعلان", AutoSize = EditorAutoSizeOption.TextChanges, BackgroundColor = Colors.White, MinimumHeightRequest = 130 };
        _content.Children.Add(title);
        _content.Children.Add(body);
        AddButton("نشر الإعلان", async () =>
        {
            if (string.IsNullOrWhiteSpace(title.Text) || string.IsNullOrWhiteSpace(body.Text))
            {
                await DisplayAlertAsync("بيانات مطلوبة", "اكتب العنوان ومحتوى الإعلان.", "حسناً");
                return;
            }
            var result = await _api.CreateAnnouncementAsync(_token, new MobileAnnouncementCreateRequest(title.Text.Trim(), body.Text.Trim()));
            await DisplayAlertAsync("الإعلانات", result is null ? "تعذر نشر الإعلان." : $"تم إرسال الإعلان إلى {result.RecipientCount} شقة.", "حسناً");
            title.Text = body.Text = "";
        });
        return;
    }

    private async Task LoadMaintenanceAsync()
    {
        if (IsResident)
            AddButton("طلب صيانة جديد", async () =>
            {
                var title = await DisplayPromptAsync("طلب صيانة", "عنوان الطلب");
                if (string.IsNullOrWhiteSpace(title)) return;
                var description = await DisplayPromptAsync("طلب صيانة", "اشرح المشكلة");
                var category = await DisplayPromptAsync("طلب صيانة", "التصنيف (اختياري)");
                await _api.CreateMaintenanceRequestAsync(_token, new MobileMaintenanceCreateRequest(title.Trim(), description, category));
                await LoadAsync();
            });
        var page = await _api.GetMaintenanceAsync(_token, 1, 50);
        if (page is null || page.Items.Count == 0) { AddEmpty(MobileLocalization.Get("noMaintenance")); return; }
        foreach (var item in page.Items)
        {
            var card = AddCard(item.Title, item.Description, $"{item.Status}  •  {item.Date}");
            if (IsAdmin && _profile!.Permissions.Contains("maintenance.manage", StringComparer.OrdinalIgnoreCase))
            {
                AddButton(MobileLocalization.Get("startWork"), async () => { await _api.UpdateMaintenanceStatusAsync(_token, item.Id, "inprogress"); await LoadAsync(); }, card);
                AddButton(MobileLocalization.Get("completeWork"), async () => { await _api.UpdateMaintenanceStatusAsync(_token, item.Id, "done"); await LoadAsync(); }, card);
                if (!item.AddedToExpense && !string.Equals(item.Status, "cancelled", StringComparison.OrdinalIgnoreCase) &&
                    _profile!.Permissions.Contains("expense.post", StringComparer.OrdinalIgnoreCase))
                {
                    AddButton("إضافة التكلفة للمصروفات", async () =>
                    {
                        var amountText = await DisplayPromptAsync("تسجيل تكلفة الصيانة",
                            "أدخل التكلفة بالجنيه (حتى منزلتين عشريتين)", keyboard: Keyboard.Numeric);
                        if (!decimal.TryParse(amountText, System.Globalization.NumberStyles.Number,
                            System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount <= 0m)
                            return;
                        var confirm = await DisplayAlertAsync("تأكيد تسجيل المصروف",
                            $"سيتم ترحيل {amount:N2} إلى مصروفات شهر {item.Date[..7]} وإشعار السكان. هل تريد المتابعة؟",
                            "تسجيل", "إلغاء");
                        if (!confirm) return;
                        var posted = await _api.PostMaintenanceExpenseAsync(_token, item.Id, amount);
                        if (posted is null)
                        {
                            await DisplayAlertAsync("المصروفات",
                                "تعذر ترحيل التكلفة. راجع صلاحية expense.post وفئة المصروفات وحالة الطلب.",
                                "حسناً");
                            return;
                        }
                        await LoadAsync();
                    }, card);
                }
                AddButton("حذف الطلب", async () =>
                {
                    var confirm = await DisplayAlertAsync("حذف طلب الصيانة",
                        "سيُحذف الطلب فقط إذا لم يرتبط بحركة مالية مُرحّلة أو مرفقات محفوظة. هل تريد المتابعة؟",
                        "حذف", "إلغاء");
                    if (!confirm) return;
                    var result = await _api.DeleteMaintenanceRequestAsync(_token, item.Id);
                    if (result is null)
                    {
                        await DisplayAlertAsync("الصيانة", "تعذر حذف الطلب؛ قد يكون مرتبطًا بحركة مالية أو مرفقات.", "حسناً");
                        return;
                    }
                    await LoadAsync();
                }, card);
            }
        }
    }

    private async Task LoadWalletAsync()
    {
        if (IsResident)
        {
            string? fromMonth = null, toMonth = null, type = null, status = null;
            var currentPage = 1;
            MobileResidentWalletResponse? wallet = null;
            async Task LoadStatementPageAsync(int requestedPage, bool append)
            {
                wallet = await _api.GetResidentWalletAsync(_token, fromMonth, toMonth, type, status, requestedPage, 20);
                if (wallet is null) { if (!append) AddEmpty(MobileLocalization.Get("walletUnavailable")); return; }
                if (!append)
                {
                    AddMetric(MobileLocalization.Get("balance"), wallet.Balance.ToString("N2"));
                    AddMetric(MobileLocalization.Get("pendingDeposits"), wallet.PendingDeposits.Count.ToString());
                    AddText(MobileLocalization.Get("transactions"), 17, "#12433C", true);
                }
                foreach (var item in wallet.Transactions)
                    AddCard(item.Type, $"{item.Note}  •  {item.Status}", $"{item.Amount:N2}  •  {item.CreatedAt}");
                currentPage = wallet.Page;
                if (!append && wallet.TotalTransactions == 0) AddEmpty("لا توجد حركات مطابقة للفلاتر.");
                if (wallet.HasMore)
                    AddButton("عرض المزيد", async () => await LoadStatementPageAsync(currentPage + 1, true));
            }
            AddButton("تصفية كشف الحساب", async () =>
            {
                var from = await DisplayPromptAsync("كشف الحساب", "من شهر YYYY-MM (اتركه فارغاً للكل)", initialValue: fromMonth ?? "");
                if (from is null) return;
                var to = await DisplayPromptAsync("كشف الحساب", "إلى شهر YYYY-MM (اتركه فارغاً للكل)", initialValue: toMonth ?? "");
                if (to is null) return;
                var selectedType = await DisplayPromptAsync("نوع الحركة", "deposit / expense / revenue / adjustment / carry_over / monthly_fee_due", initialValue: type ?? "");
                if (selectedType is null) return;
                var selectedStatus = await DisplayPromptAsync("حالة الحركة", "confirmed / pending / cancelled / reversed", initialValue: status ?? "");
                if (selectedStatus is null) return;
                fromMonth = string.IsNullOrWhiteSpace(from) ? null : from.Trim();
                toMonth = string.IsNullOrWhiteSpace(to) ? null : to.Trim();
                type = string.IsNullOrWhiteSpace(selectedType) ? null : selectedType.Trim();
                status = string.IsNullOrWhiteSpace(selectedStatus) ? null : selectedStatus.Trim();
                await LoadStatementPageAsync(1, false);
            });
            AddButton("مسح التصفية", async () =>
            {
                fromMonth = toMonth = type = status = null;
                await LoadStatementPageAsync(1, false);
            });
            await LoadStatementPageAsync(1, false);
            AddButton("تسجيل إيداع", async () =>
            {
                var amountText = await DisplayPromptAsync("إيداع جديد", "المبلغ", keyboard: Keyboard.Numeric);
                if (!decimal.TryParse(amountText, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var amount) || amount <= 0) return;
                var month = await DisplayPromptAsync("إيداع جديد", "الشهر بصيغة YYYY-MM", initialValue: DateTime.Now.ToString("yyyy-MM"));
                if (string.IsNullOrWhiteSpace(month)) return;
                var note = await DisplayPromptAsync("إيداع جديد", "ملاحظة (اختياري)");
                var deposit = await _api.CreateDepositAsync(_token, new MobileDepositCreateRequest(amount, note, month, Guid.NewGuid().ToString("N")));
                if (deposit is null) throw new InvalidOperationException("Deposit was not created.");
                var attachReceipt = await DisplayAlertAsync("إيصال الدفع", "هل تريد إرفاق صورة إيصال الآن؟", "إرفاق", "لاحقاً");
                if (attachReceipt)
                {
                    var file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "اختر صورة الإيصال" });
                    if (file is not null)
                    {
                        await using var stream = await file.OpenReadAsync();
                        var uploaded = await _api.UploadDepositReceiptAsync(_token, deposit.Id, stream, file.FileName);
                        if (!uploaded) await DisplayAlertAsync("إيصال الدفع", "تم تسجيل الإيداع لكن تعذر رفع الإيصال.", "حسناً");
                    }
                }
                await LoadAsync();
            });
            AddButton("إصدار فاتورة الشهر", async () =>
            {
                var month = await DisplayPromptAsync("الفاتورة", "الشهر بصيغة YYYY-MM", initialValue: DateTime.Now.ToString("yyyy-MM"));
                if (string.IsNullOrWhiteSpace(month)) return;
                var invoice = await _api.IssueInvoiceAsync(_token, month);
                if (invoice is null) { await DisplayAlertAsync("الفاتورة", "تعذر إصدار الفاتورة.", "حسناً"); return; }
                var pdf = await _api.DownloadInvoicePdfAsync(_token, invoice.Month);
                if (pdf is null || pdf.Length == 0) { await DisplayAlertAsync("الفاتورة", $"رقم الفاتورة: {invoice.InvoiceNumber}", "حسناً"); return; }
                var path = System.IO.Path.Combine(FileSystem.CacheDirectory, $"invoice-{invoice.InvoiceNumber}.pdf");
                await File.WriteAllBytesAsync(path, pdf);
                await Share.Default.RequestAsync(new ShareFileRequest("فاتورة المبنى", new ShareFile(path, "application/pdf")));
            });
        }
        else if (IsAdmin)
        {
            var wallet = await _api.GetAdminWalletAsync(_token);
            if (wallet is null) { AddEmpty(MobileLocalization.Get("walletUnavailable")); return; }
            AddMetric("إجمالي المحافظ", wallet.TotalWallet.ToString("N2"));
            AddMetric(MobileLocalization.Get("collected"), wallet.Collected.ToString("N2"));
            AddMetric(MobileLocalization.Get("expenses"), wallet.Expenses.ToString("N2"));
            AddMetric("الإيرادات", wallet.Revenues.ToString("N2"));
            AddMetric(MobileLocalization.Get("pendingDeposits"), wallet.PendingDeposits.ToString());
            var canReviewDeposits = _profile!.Permissions.Contains("deposit.read", StringComparer.OrdinalIgnoreCase) ||
                _profile.Permissions.Contains("deposit.confirm", StringComparer.OrdinalIgnoreCase) ||
                _profile.Permissions.Contains("deposit.cancel", StringComparer.OrdinalIgnoreCase);
            if (canReviewDeposits)
            {
                try
                {
                    var pending = await _api.GetPendingDepositsAsync(_token);
                    if (pending is not null)
                    {
                        AddText("الإيداعات المعلقة", 17, "#12433C", true);
                        foreach (var item in pending.Items)
                        {
                            var card = AddCard(item.ApartmentLabel, item.Note, $"{item.Amount:N2} {item.CurrencyCode}  •  {item.Month}");
                            if (_profile.Permissions.Contains("deposit.confirm", StringComparer.OrdinalIgnoreCase))
                                AddButton("تأكيد الإيداع", async () => { await _api.ConfirmDepositAsync(_token, item.Id); await LoadAsync(); }, card);
                            if (_profile.Permissions.Contains("deposit.cancel", StringComparer.OrdinalIgnoreCase))
                                AddButton("إلغاء الإيداع", async () =>
                                {
                                    var reason = await DisplayPromptAsync("إلغاء الإيداع", "سبب الإلغاء");
                                    if (!string.IsNullOrWhiteSpace(reason)) { await _api.CancelDepositAsync(_token, item.Id, reason); await LoadAsync(); }
                                }, card);
                        }
                    }
                }
                catch (HttpRequestException ex) { System.Diagnostics.Debug.WriteLine($"Deposit review unavailable: {ex}"); }
            }
        }
        else AddText("هذه المحفظة غير متاحة لهذا الدور.", 14);
    }

    private async Task LoadPollsAsync()
    {
        var page = await _api.GetPollsAsync(_token);
        if (page is null || page.Items.Count == 0) { AddEmpty(MobileLocalization.Get("noPolls")); return; }
        var canManage = IsAdmin && _profile!.Permissions.Contains("polls.manage", StringComparer.OrdinalIgnoreCase);
        if (canManage)
            AddButton("إنشاء استطلاع", async () =>
            {
                var question = await DisplayPromptAsync("استطلاع جديد", "السؤال");
                if (string.IsNullOrWhiteSpace(question)) return;
                var optionsText = await DisplayPromptAsync("استطلاع جديد", "الاختيارات مفصولة بفواصل");
                var options = (optionsText ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (options.Length < 2) return;
                var description = await DisplayPromptAsync("استطلاع جديد", "وصف (اختياري)");
                await _api.CreatePollAsync(_token, new MobilePollCreateRequest(question, description, options, null));
                await LoadAsync();
            });
        foreach (var poll in page.Items)
        {
            var card = AddCard(poll.Question, poll.Description, $"الأصوات: {poll.TotalVotes}  •  {(poll.Closed ? "مغلق" : "مفتوح")}");
            foreach (var option in poll.Options)
            {
                AddText($"{option.Text} ({option.VoteCount})", 13, "#344740", false, card);
                if (IsResident && !poll.HasVoted && !poll.Closed)
                    AddButton(MobileLocalization.Get("vote"), async () => { await _api.VoteAsync(_token, poll.Id, option.Id); await LoadAsync(); }, card);
            }
            if (canManage)
                AddButton(poll.Closed ? MobileLocalization.Get("reopenPoll") : MobileLocalization.Get("closePoll"),
                    async () => { await _api.SetPollClosedAsync(_token, poll.Id, !poll.Closed); await LoadAsync(); }, card);
            if (canManage && poll.TotalVotes == 0)
                AddButton("حذف الاستطلاع", async () =>
                {
                    var confirm = await DisplayAlertAsync("حذف الاستطلاع",
                        "يمكن حذف الاستطلاع فقط قبل تسجيل أي تصويت أو إجراء دورة حياة عليه. هل تريد المتابعة؟",
                        "حذف", "إلغاء");
                    if (!confirm) return;
                    var result = await _api.DeletePollAsync(_token, poll.Id);
                    if (result is null)
                    {
                        await DisplayAlertAsync("الاستطلاعات", "تعذر حذف الاستطلاع؛ قد يكون عليه تصويت أو سجل سابق.", "حسناً");
                        return;
                    }
                    await LoadAsync();
                }, card);
        }
    }

    private async Task LoadFinanceAsync()
    {
        if (!IsAdmin)
        {
            AddText("هذه الصفحة لمسؤول المبنى فقط.", 14, "#B42318");
            return;
        }

        var canReadExpenses = _profile!.Permissions.Contains("expense.read", StringComparer.OrdinalIgnoreCase);
        var canReadRevenues = _profile.Permissions.Contains("revenue.read", StringComparer.OrdinalIgnoreCase);
        if (!canReadExpenses && !canReadRevenues)
        {
            AddText("لا توجد صلاحية لعرض المصروفات أو الإيرادات.", 14, "#B42318");
            return;
        }

        if (canReadExpenses) await LoadFinanceKindAsync("expense");
        if (canReadRevenues) await LoadFinanceKindAsync("revenue");
    }

    private async Task LoadFinanceKindAsync(string kind)
    {
        var isExpense = kind == "expense";
        var title = isExpense ? MobileLocalization.Get("expenses") : "الإيرادات";
        AddText(title, 18, "#12433C", true);
        var page = isExpense
            ? await _api.GetFinanceExpensesAsync(_token)
            : await _api.GetFinanceRevenuesAsync(_token);
        if (page is null)
        {
            AddText($"تعذر تحميل {title}.", 13, "#B42318");
            return;
        }

        if (_profile!.Permissions.Contains("categories.manage", StringComparer.OrdinalIgnoreCase))
            AddButton($"إدارة فئات {title}", () => LoadFinanceCategoriesAsync(isExpense));

        AddMetric($"إجمالي {title} • {page.Month}", page.Total.ToString("N2", CultureInfo.CurrentCulture));
        var canPost = _profile!.Permissions.Contains(isExpense ? "expense.post" : "revenue.post", StringComparer.OrdinalIgnoreCase);
        var canReverse = _profile.Permissions.Contains(isExpense ? "expense.reverse" : "revenue.reverse", StringComparer.OrdinalIgnoreCase);
        if (canPost)
        {
            AddButton(isExpense ? "إضافة مصروف" : "إضافة إيراد", async () =>
            {
                var activeCategories = page.Categories.Where(category => category.Active).ToArray();
                if (activeCategories.Length == 0)
                {
                    await DisplayAlertAsync(title, "لا توجد فئات مالية نشطة لهذا النوع.", "حسناً");
                    return;
                }
                var categoryNames = activeCategories.Select(category => category.Name).ToArray();
                var selectedName = await DisplayActionSheetAsync("اختر الفئة", "إلغاء", null, categoryNames);
                var selectedCategory = activeCategories.FirstOrDefault(category => category.Name == selectedName);
                if (selectedCategory is null) return;
                var note = await DisplayPromptAsync(title, "وصف العملية");
                if (string.IsNullOrWhiteSpace(note)) return;
                var amountText = await DisplayPromptAsync(title, "المبلغ", keyboard: Keyboard.Numeric);
                if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
                {
                    await DisplayAlertAsync(title, "أدخل مبلغاً صحيحاً أكبر من صفر.", "حسناً");
                    return;
                }
                var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var date = await DisplayPromptAsync(title, "التاريخ YYYY-MM-DD", initialValue: today);
                if (string.IsNullOrWhiteSpace(date)) return;
                var request = new MobileFinanceRecordCreateRequest(page.Month, selectedCategory.Id, note.Trim(), amount, date.Trim(), Guid.NewGuid().ToString("D"));
                var result = isExpense
                    ? await _api.CreateFinanceExpenseAsync(_token, request)
                    : await _api.CreateFinanceRevenueAsync(_token, request);
                if (result is null) await DisplayAlertAsync(title, "تعذر حفظ العملية.", "حسناً");
                await LoadAsync();
            });
        }

        if (page.Items.Count == 0) AddEmpty($"لا توجد {title} مسجلة في هذه الفترة.");
        foreach (var item in page.Items)
        {
            var categoryName = page.Categories.FirstOrDefault(category => category.Id == item.CategoryId)?.Name ?? "بدون تصنيف";
            var card = AddCard(item.Note, categoryName, $"{item.Amount:N2}  •  {item.Date}");
            if (canReverse)
                AddButton("عكس القيد", async () =>
                {
                    var reason = await DisplayPromptAsync("عكس القيد", "سبب العكس");
                    if (string.IsNullOrWhiteSpace(reason)) return;
                    var request = new MobileFinanceRecordReverseRequest(reason.Trim(), Guid.NewGuid().ToString("D"));
                    var result = isExpense
                        ? await _api.ReverseFinanceExpenseAsync(_token, item.Id, request)
                        : await _api.ReverseFinanceRevenueAsync(_token, item.Id, request);
                    if (result is null) await DisplayAlertAsync("عكس القيد", "تعذر عكس القيد.", "حسناً");
                    await LoadAsync();
                }, card);
        }
    }
    private async Task LoadFinanceCategoriesAsync(bool isExpense)
    {
        if (!IsAdmin || !_profile!.Permissions.Contains("categories.manage", StringComparer.OrdinalIgnoreCase))
        {
            await DisplayAlertAsync("الفئات المالية", "لا تملك صلاحية إدارة الفئات المالية.", "حسناً");
            return;
        }

        var result = await _api.GetFinanceCategoriesAsync(_token);
        if (result is null) throw new UnauthorizedAccessException();
        var propertyName = isExpense ? "expenses" : "revenues";
        if (!result.Value.TryGetProperty(propertyName, out var categoryArray) || categoryArray.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("تعذر قراءة فئات المبنى.");

        var categories = categoryArray.EnumerateArray().Select(item => new
        {
            Id = item.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
            Name = item.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
            Color = item.TryGetProperty("color", out var color) ? color.GetString() ?? "#888888" : "#888888",
            Active = item.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.True,
            Order = item.TryGetProperty("order", out var order) && order.TryGetInt32(out var orderValue) ? orderValue : 0
        }).Where(item => !string.IsNullOrWhiteSpace(item.Id)).OrderBy(item => item.Order).ToArray();

        var title = isExpense ? "فئات المصروفات" : "فئات الإيرادات";
        var panel = AddCard(title, $"عدد الفئات: {categories.Length} • النشطة: {categories.Count(item => item.Active)}");
        AddButton("إضافة فئة جديدة", async () =>
        {
            var name = await DisplayPromptAsync(title, "اسم الفئة");
            if (string.IsNullOrWhiteSpace(name)) return;
            var color = await DisplayPromptAsync(title, "لون الفئة بصيغة #RRGGBB (اختياري)", initialValue: "#888888");
            if (color is null) return;
            var created = await _api.CreateFinanceCategoryAsync(_token, isExpense, name.Trim(), color);
            if (created is null) throw new InvalidOperationException("تعذر إنشاء الفئة.");
            await DisplayAlertAsync(title, "تم إنشاء الفئة.", "حسناً");
            await LoadAsync();
        }, panel);

        foreach (var category in categories)
        {
            var card = AddCard(category.Name,
                $"{(category.Active ? "نشطة" : "متوقفة")} • الترتيب: {category.Order}",
                $"ID: {category.Id} • اللون: {category.Color}");
            AddButton("تعديل الاسم واللون والحالة", async () =>
            {
                var name = await DisplayPromptAsync("تعديل الفئة", "اسم الفئة", initialValue: category.Name);
                if (name is null) return;
                if (string.IsNullOrWhiteSpace(name))
                {
                    await DisplayAlertAsync("تعديل الفئة", "اسم الفئة مطلوب.", "حسناً");
                    return;
                }
                var color = await DisplayPromptAsync("تعديل الفئة", "اللون بصيغة #RRGGBB", initialValue: category.Color);
                if (color is null) return;
                var state = await DisplayActionSheetAsync("حالة الفئة", "إلغاء", null, "نشطة", "متوقفة");
                if (state == "إلغاء" || string.IsNullOrWhiteSpace(state)) return;
                var updated = await _api.UpdateFinanceCategoryAsync(_token, category.Id, isExpense,
                    name.Trim(), color, state == "نشطة");
                if (!updated) throw new InvalidOperationException("تعذر تحديث الفئة.");
                await LoadAsync();
            }, card);

            AddButton("حذف أو إيقاف الفئة", async () =>
            {
                var confirmed = await DisplayAlertAsync("حذف الفئة",
                    "إذا كانت الفئة مستخدمة في عمليات سابقة فسيتم إيقافها مع الاحتفاظ بالسجلات التاريخية. إذا لم تكن مستخدمة فسيتم حذفها. متابعة؟",
                    "متابعة", "إلغاء");
                if (!confirmed) return;
                if (!await _api.DeleteFinanceCategoryAsync(_token, category.Id, isExpense))
                    throw new InvalidOperationException("تعذر حذف أو إيقاف الفئة.");
                await DisplayAlertAsync("الفئات المالية", "تم تنفيذ الإجراء مع الحفاظ على العمليات التاريخية.", "حسناً");
                await LoadAsync();
            }, card);

            var categoryIndex = Array.FindIndex(categories, item => item.Id == category.Id);
            if (categoryIndex > 0)
            {
                AddButton("تحريك الفئة لأعلى", async () =>
                {
                    var ids = categories.Select(item => item.Id).ToArray();
                    (ids[categoryIndex - 1], ids[categoryIndex]) = (ids[categoryIndex], ids[categoryIndex - 1]);
                    if (!await _api.ReorderFinanceCategoriesAsync(_token, isExpense, ids))
                        throw new InvalidOperationException("تعذر تغيير ترتيب الفئات.");
                    await LoadAsync();
                }, card);
            }
            if (categoryIndex >= 0 && categoryIndex < categories.Length - 1)
            {
                AddButton("تحريك الفئة لأسفل", async () =>
                {
                    var ids = categories.Select(item => item.Id).ToArray();
                    (ids[categoryIndex + 1], ids[categoryIndex]) = (ids[categoryIndex], ids[categoryIndex + 1]);
                    if (!await _api.ReorderFinanceCategoriesAsync(_token, isExpense, ids))
                        throw new InvalidOperationException("تعذر تغيير ترتيب الفئات.");
                    await LoadAsync();
                }, card);
            }
        }
    }

    private async Task LoadFinancialReportsAsync(string range = "6m")
    {
        if (!IsAdmin || !_profile!.Permissions.Contains("reports.view", StringComparer.OrdinalIgnoreCase))
        {
            AddText("التقارير المالية متاحة لمسؤول المبنى المصرح له فقط.", 14, "#B42318");
            return;
        }

        AddText("التقارير المالية", 18, "#12433C", true);
        AddText("اختر الفترة الزمنية لعرض مؤشرات المبنى والملخص الشهري.", 13, "#66756D");
        AddButton($"الفترة الحالية: {RangeLabel(range)}", async () =>
        {
            var selected = await DisplayActionSheetAsync("الفترة الزمنية", "إلغاء", null,
                "آخر 6 أشهر", "آخر 12 شهرًا", "السنة الحالية", "كل الفترات");
            var nextRange = selected switch
            {
                "آخر 6 أشهر" => "6m",
                "آخر 12 شهرًا" => "12m",
                "السنة الحالية" => "year",
                "كل الفترات" => "all",
                _ => null
            };
            if (nextRange is not null) await LoadFinancialReportsAsync(nextRange);
        });

        using var document = await _api.GetFinancialReportAsync(_token, range);
        if (document is null)
        {
            AddText("تعذر تحميل التقرير. تحقق من صلاحية التقارير واشتراك المبنى.", 13, "#B42318");
            return;
        }

        var root = document.RootElement;
        if (root.TryGetProperty("building", out var building) &&
            building.TryGetProperty("name", out var buildingName))
            AddText(buildingName.GetString() ?? "", 13, "#66756D");

        if (!root.TryGetProperty("summary", out var summary))
        {
            AddText("استجابة التقرير غير مكتملة.", 13, "#B42318");
            return;
        }

        AddMetric("إجمالي التحصيلات", ReadMoney(summary, "collected"));
        AddMetric("إجمالي الإيرادات", ReadMoney(summary, "revenues"));
        AddMetric("إجمالي المصروفات", ReadMoney(summary, "expenses"));
        AddMetric("صافي الرصيد", ReadMoney(summary, "netBalance"));

        AddButton("تصدير التقرير CSV ومشاركته", async () =>
        {
            var file = await _api.DownloadFinancialReportCsvAsync(_token, range);
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync("التقارير", "تعذر تنزيل ملف التقرير.", "حسنًا");
                return;
            }
            var path = Path.Combine(FileSystem.CacheDirectory, $"building-report-{range}-{DateTime.UtcNow:yyyyMMddHHmmss}.csv");
            await File.WriteAllBytesAsync(path, file.Bytes);
            await Share.Default.RequestAsync(new ShareFileRequest("التقرير المالي", new ShareFile(path, file.ContentType)));
        });

        if (root.TryGetProperty("monthly", out var monthly) && monthly.ValueKind == JsonValueKind.Array)
        {
            AddText("الأداء الشهري", 16, "#12433C", true);
            foreach (var item in monthly.EnumerateArray())
            {
                var label = item.TryGetProperty("label", out var monthLabel)
                    ? monthLabel.GetString() ?? "" : "";
                var details = $"تحصيل: {ReadMoney(item, "collected")} • إيرادات: {ReadMoney(item, "revenues")} • مصروفات: {ReadMoney(item, "expenses")}";
                AddCard(label, details, $"الصافي: {ReadMoney(item, "net")}");
            }
        }

        if (root.TryGetProperty("expenseCategories", out var categories) && categories.ValueKind == JsonValueKind.Array)
        {
            AddText("توزيع المصروفات حسب الفئة", 16, "#12433C", true);
            foreach (var item in categories.EnumerateArray())
            {
                var name = item.TryGetProperty("name", out var categoryName) ? categoryName.GetString() ?? "" : "";
                AddMetric(name, ReadMoney(item, "total"));
            }
        }

        if (root.TryGetProperty("debtors", out var debtors) && debtors.ValueKind == JsonValueKind.Array)
        {
            AddText("الشقق المدينة", 16, "#12433C", true);
            foreach (var item in debtors.EnumerateArray())
            {
                var apartment = item.TryGetProperty("apartmentNumber", out var number) ? number.ToString() : "";
                var owner = item.TryGetProperty("owner", out var ownerValue) ? ownerValue.GetString() ?? "" : "";
                AddCard($"شقة {apartment}", owner, ReadMoney(item, "balance"));
            }
        }
        if (root.TryGetProperty("creditors", out var creditors) && creditors.ValueKind == JsonValueKind.Array && creditors.GetArrayLength() > 0)
        {
            AddText("الأرصدة الدائنة", 16, "#12433C", true);
            foreach (var item in creditors.EnumerateArray())
            {
                var apartment = item.TryGetProperty("apartmentNumber", out var number) ? number.ToString() : "";
                var owner = item.TryGetProperty("owner", out var ownerValue) ? ownerValue.GetString() ?? "" : "";
                AddCard($"شقة {apartment}", owner, ReadMoney(item, "balance"));
            }
        }
    }

    private static string RangeLabel(string range) => range switch
    {
        "12m" => "آخر 12 شهرًا",
        "year" => "السنة الحالية",
        "all" => "كل الفترات",
        _ => "آخر 6 أشهر"
    };

    private static string ReadMoney(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value)) return "—";
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var amount))
            return amount.ToString("N2", CultureInfo.CurrentCulture);
        return value.ToString();
    }

    private async Task LoadResidentHomeSummaryAsync()
    {
        if (!IsResident)
        {
            AddText("هذا الملخص متاح للساكن فقط.", 14, "#B42318");
            return;
        }
        var summary = await _api.GetResidentHomeSummaryAsync(_token);
        if (summary is null)
        {
            AddText("تعذر تحميل ملخص الشقة. تحقق من اتصالك وصلاحية الحساب.", 14, "#B42318");
            return;
        }
        AddText($"{summary.BuildingName} • شقة {summary.ApartmentLabel} • {summary.CurrentMonth}", 13, "#66756D");
        AddMetric(MobileLocalization.Get("balance"), summary.Balance.ToString("N2", CultureInfo.CurrentCulture));
        AddMetric("مدفوعات الشهر", summary.PaidThisMonth.ToString("N2", CultureInfo.CurrentCulture));
        AddMetric("المطلوب شهريًا", summary.ExpectedMonthly.ToString("N2", CultureInfo.CurrentCulture));
        AddMetric("نسبة السداد", $"{summary.ProgressPercent}%");
        AddMetric(MobileLocalization.Get("unread"), summary.UnreadCount.ToString(CultureInfo.InvariantCulture));
        AddMetric("استطلاعات نشطة", summary.ActivePollsCount.ToString(CultureInfo.InvariantCulture));
        AddMetric("طلبات صيانة مفتوحة", summary.OpenMaintenanceCount.ToString(CultureInfo.InvariantCulture));
        AddMetric("إجمالي المدفوعات", summary.TotalPaidAllTime.ToString("N2", CultureInfo.CurrentCulture));
        AddMetric(MobileLocalization.Get("expenses"), summary.TotalExpenses.ToString("N2", CultureInfo.CurrentCulture));
        AddMetric("الإيرادات", summary.TotalRevenue.ToString("N2", CultureInfo.CurrentCulture));
        AddMetric("عدد الفترات المالية", summary.MonthsCount.ToString(CultureInfo.InvariantCulture));
        if (summary.LastDepositAmount > 0)
            AddText($"آخر دفعة: {summary.LastDepositAmount:N2} • {summary.LastDepositDate}", 12, "#66756D");
        AddText("آخر الحركات المالية", 17, "#12433C", true);
        if (summary.RecentActivity.Count == 0) AddEmpty("لا توجد حركات مالية حديثة.");
        foreach (var item in summary.RecentActivity)
            AddCard(item.Type, $"{item.Note} • {item.Status}", $"{item.Amount:N2} • {item.CreatedAt}");
    }

    private async Task LoadSuperAdminBuildingsAsync(int pageNumber = 1)
    {
        _content.Children.Clear();
        AddHeader(GetTitle(_section));
        AddButton("إنشاء عمارة جديدة", async () =>
        {
            if (!IsSuperAdmin) return;
            var name = await DisplayPromptAsync("إنشاء عمارة", "اسم العمارة");
            if (string.IsNullOrWhiteSpace(name)) return;
            var number = await DisplayPromptAsync("رقم العمارة", "اختياري بصيغة BLD-001");
            var whatsapp = await DisplayPromptAsync("واتساب الإدارة", "رقم دولي بالأرقام مع + اختياري");
            if (string.IsNullOrWhiteSpace(whatsapp)) return;
            var logo = await DisplayPromptAsync("شعار العمارة", "رابط صورة اختياري");
            var expenses = await DisplayAlertAsync("التصنيفات الافتراضية", "إنشاء تصنيفات المصروفات الافتراضية؟", "نعم", "لا");
            var revenues = await DisplayAlertAsync("التصنيفات الافتراضية", "إنشاء تصنيفات الإيرادات الافتراضية؟", "نعم", "لا");
            var created = await _api.CreateSuperAdminBuildingAsync(_token,
                new MobileSuperAdminBuildingCreateRequest(name.Trim(), number, whatsapp.Trim(), logo, expenses, revenues));
            if (created is null)
            {
                await DisplayAlertAsync("إنشاء العمارة", "تعذر إنشاء العمارة. راجع الاسم ورقم العمارة وواتساب الإدارة.", "حسناً");
                return;
            }
            await DisplayAlertAsync("تم إنشاء العمارة", $"{created.Name}\nرقم العمارة: {created.BuildingNumber}\n\nيتم إنشاء حساب مسؤول العمارة وإسناد صلاحياته من إدارة الحسابات بشكل منفصل.", "حسناً");
            await LoadSuperAdminBuildingsAsync();
        });        AddButton(MobileLocalization.Get("refresh"), () => LoadSuperAdminBuildingsAsync(pageNumber));
        if (!IsSuperAdmin) { AddText("هذه الوظيفة متاحة لمسؤول المنصة فقط.", 14, "#B42318"); return; }
        var result = await _api.GetSuperAdminBuildingsAsync(_token, pageNumber, 25);
        if (result is null) { AddEmpty("تعذر تحميل قائمة العمارات."); return; }
        AddCard("إجمالي العمارات", $"{result.Total} عمارة • الصفحة {result.Page} من {Math.Max(1, result.TotalPages)}");
        if (result.Items.Count == 0) { AddEmpty("لا توجد عمارات مسجلة."); return; }
        foreach (var building in result.Items)
        {
            var card = AddCard(building.Name, $"رقم العمارة: {building.BuildingNumber}\nالأدوار: {building.FloorsCount} • الشقق: {building.ApartmentsCount}",
                string.IsNullOrWhiteSpace(building.AdminWhatsapp) ? null : $"واتساب الإدارة: {building.AdminWhatsapp}");
            AddButton("إدارة العمارة والأدوار والشقق", () => LoadSuperAdminBuildingDetailsAsync(building.Id), card);
        }
        if (result.Page > 1) AddButton("الصفحة السابقة", () => LoadSuperAdminBuildingsAsync(result.Page - 1));
        if (result.Page < result.TotalPages) AddButton("الصفحة التالية", () => LoadSuperAdminBuildingsAsync(result.Page + 1));
    }

    private async Task LoadSuperAdminBuildingDetailsAsync(string buildingId)
    {
        _content.Children.Clear();
        AddHeader("إدارة العمارة");
        AddButton("العودة لقائمة العمارات", () => LoadSuperAdminBuildingsAsync());
        AddButton(MobileLocalization.Get("refresh"), () => LoadSuperAdminBuildingDetailsAsync(buildingId));
        if (!IsSuperAdmin) { AddText("هذه الوظيفة متاحة لمسؤول المنصة فقط.", 14, "#B42318"); return; }
        var building = await _api.GetSuperAdminBuildingAsync(_token, buildingId);
        if (building is null) { AddEmpty("العمارة غير موجودة أو تعذر تحميلها."); return; }
        AddCard(building.BuildingName, $"رقم العمارة: {building.BuildingNumber}\nالأدوار: {building.Floors.Count} • الشقق: {building.Apartments.Count}");
        AddButton("إضافة دور", async () =>
        {
            var label = await DisplayPromptAsync("إضافة دور", "اسم أو وصف الدور");
            if (string.IsNullOrWhiteSpace(label)) return;
            var result = await _api.CreateSuperAdminFloorAsync(_token, buildingId, new MobileSuperAdminFloorCreateRequest(label.Trim()));
            if (result is null) await DisplayAlertAsync("إضافة دور", "تعذر إضافة الدور.", "حسناً");
            await LoadSuperAdminBuildingDetailsAsync(buildingId);
        });
        AddButton("إضافة شقة", async () =>
        {
            if (building.Floors.Count == 0) { await DisplayAlertAsync("إضافة شقة", "أضف دوراً أولاً.", "حسناً"); return; }
            var floors = building.Floors.OrderBy(floor => floor.Order).ToArray();
            var choices = floors.Select(floor => $"{floor.Label} • {floor.ApartmentCount} شقة").ToArray();
            var selected = await DisplayActionSheetAsync("اختر الدور", "إلغاء", null, choices);
            var index = Array.IndexOf(choices, selected);
            if (index < 0) return;
            var result = await _api.CreateSuperAdminApartmentAsync(_token, buildingId,
                new MobileSuperAdminApartmentCreateRequest(floors[index].Id));
            if (result is null) await DisplayAlertAsync("إضافة شقة", "تعذر إضافة الشقة.", "حسناً");
            await LoadSuperAdminBuildingDetailsAsync(buildingId);
        });

        foreach (var floor in building.Floors.OrderBy(item => item.Order))
        {
            var floorCard = AddCard(floor.Label, $"الدور رقم {floor.Order + 1} • {floor.ApartmentCount} شقة");
            var apartments = building.Apartments.Where(item => item.FloorId == floor.Id).OrderBy(item => item.Number).ToArray();
            foreach (var apartment in apartments)
            {
                var card = AddCard($"شقة {apartment.Number}",
                    $"{apartment.Owner}\n{(apartment.IsClosed ? "مغلقة" : "مفتوحة")} • {(apartment.IsDisabled ? "الحساب معطل" : "الحساب متاح")}\nالرسوم الشهرية: {apartment.MonthlyFee:N2}",
                    string.IsNullOrWhiteSpace(apartment.Label) ? null : apartment.Label);
                AddButton("تعديل بيانات الشقة", async () =>
                {
                    var owner = await DisplayPromptAsync("تعديل الشقة", "اسم المالك أو المسؤول", initialValue: apartment.Owner);
                    if (string.IsNullOrWhiteSpace(owner)) return;
                    var label = await DisplayPromptAsync("تعديل الشقة", "وصف الشقة (اختياري)", initialValue: apartment.Label);
                    var feeText = await DisplayPromptAsync("الرسوم الشهرية", "المبلغ", initialValue: apartment.MonthlyFee.ToString(CultureInfo.CurrentCulture));
                    if (!decimal.TryParse(feeText, NumberStyles.Number, CultureInfo.CurrentCulture, out var fee) || fee < 0)
                    {
                        await DisplayAlertAsync("الرسوم الشهرية", "أدخل مبلغاً صحيحاً غير سالب.", "حسناً");
                        return;
                    }
                    var notes = await DisplayPromptAsync("ملاحظات", "ملاحظات الشقة (اختياري)");
                    var email = await DisplayPromptAsync("البريد الإلكتروني", "بريد المالك أو المسؤول (اختياري)");
                    var updated = await _api.UpdateSuperAdminApartmentAsync(_token, buildingId, apartment.Id,
                        new MobileSuperAdminApartmentUpdateRequest(owner.Trim(), label ?? "", fee, notes, email));
                    if (updated is null) await DisplayAlertAsync("تعديل الشقة", "تعذر حفظ التعديلات.", "حسناً");
                    await LoadSuperAdminBuildingDetailsAsync(buildingId);
                }, card);
            }
            if (apartments.Length == 0) AddText("لا توجد شقق في هذا الدور بعد.", 12, "#66756D", parent: floorCard);
        }
        AddText("إضافة الشقة لا تنشئ حساب ساكن أو PIN. تتم إدارة السكان وبيانات دخولهم من شاشة إدارة السكان والحسابات.", 12, "#66756D");
    }
    private async Task LoadSuperAdminDemoRequestsAsync(int pageNumber = 1)
    {
        _content.Children.Clear();
        AddHeader("طلبات العروض التجريبية");
        AddButton(MobileLocalization.Get("refresh"), () => LoadSuperAdminDemoRequestsAsync(pageNumber));
        if (!IsSuperAdmin) { AddText("هذه الوظيفة متاحة لمسؤول المنصة فقط.", 14, "#B42318"); return; }
        var result = await _api.GetSuperAdminDemoRequestsAsync(_token, page: pageNumber, pageSize: 25);
        if (result is null) { AddEmpty("تعذر تحميل طلبات العروض."); return; }
        AddCard("إجمالي الطلبات", $"{result.Total} طلب • الصفحة {result.Page}");
        if (result.Items.Count == 0) { AddEmpty("لا توجد طلبات في هذه الصفحة."); return; }
        foreach (var item in result.Items)
        {
            var status = item.Status switch { 0 => "جديد", 1 => "تم التواصل", 2 => "مؤهل", 3 => "مغلق", 4 => "غير مرغوب", _ => "غير معروف" };
            var details = $"{item.Organization}\n{item.Email}\n{item.Phone}\nعدد العمارات: {item.BuildingCountRange}\nالحالة: {status}\nتاريخ الطلب: {item.SubmittedAtUtc.ToLocalTime():g}";
            var card = AddCard(item.Name, details, item.Message);
            AddButton("تحديث حالة الطلب", async () =>
            {
                var choices = new[] { "جديد", "تم التواصل", "مؤهل", "مغلق", "غير مرغوب" };
                var selected = await DisplayActionSheetAsync("حالة الطلب", "إلغاء", null, choices);
                var index = Array.IndexOf(choices, selected);
                if (index < 0) return;
                var updated = await _api.UpdateSuperAdminDemoRequestStatusAsync(_token, item.Id,
                    new MobileDemoRequestStatusRequest((byte)index));
                if (updated is null) await DisplayAlertAsync("طلبات العروض", "تعذر تحديث حالة الطلب.", "حسناً");
                await LoadSuperAdminDemoRequestsAsync(pageNumber);
            }, card);
        }
        if (result.Page > 1) AddButton("الصفحة السابقة", () => LoadSuperAdminDemoRequestsAsync(result.Page - 1));
        if (result.Page * result.PageSize < result.Total) AddButton("الصفحة التالية", () => LoadSuperAdminDemoRequestsAsync(result.Page + 1));
    }
    private async Task LoadSuperAdminAccountsAsync(int pageNumber = 1, string? search = null)
    {
        if (!IsSuperAdmin)
        {
            AddText("هذه الوظيفة متاحة لمسؤول المنصة فقط.", 14, "#B42318");
            return;
        }
        var result = await _api.GetSuperAdminAccountsAsync(_token, search, page: pageNumber, pageSize: 25);
        if (result is null) { AddEmpty("تعذر تحميل الحسابات."); return; }
        AddCard("ملخص الحسابات", $"الإجمالي: {result.TotalAccounts} • نشط: {result.ActiveAccounts} • غير نشط: {result.InactiveAccounts}\nأرقام مكررة: {result.DuplicatePhoneAccounts} • بلا دور نشط: {result.AccountsWithoutActiveRole}");
        AddButton("إدارة مسؤولي المباني", async () => await LoadSuperAdminAdminsAsync());
        AddButton("بحث عن حساب", async () =>
        {
            var term = await DisplayPromptAsync("بحث الحسابات", "الاسم أو الهاتف أو البريد أو Account ID", initialValue: search);
            if (term is null) return;
            await LoadAsync();
            await LoadSuperAdminAccountsAsync(1, term);
        });
        foreach (var account in result.Items)
        {
            var phone = string.IsNullOrWhiteSpace(account.Phone) ? "—" : account.Phone;
            var loginState = account.MustChangePin ? " • يجب تغيير PIN عند الدخول" : "";
            var duplicate = account.IsDuplicatePhone ? " • رقم هاتف مكرر" : "";
            var archived = account.IsArchived ? " • شخص مؤرشف" : "";
            var card = AddCard(account.Name,
                $"{account.Roles} • {account.StatusLabel}{loginState}{duplicate}{archived}\nالهاتف: {phone}\n{account.RoleContexts}",
                string.IsNullOrWhiteSpace(account.Email) ? $"Account: {account.AccountId:D}" : account.Email);
            var roles = account.Roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var isResident = roles.Contains("resident", StringComparer.OrdinalIgnoreCase);
            var isManagedAdmin = roles.Any(role => role is "admin" or "building-admin");
            if (account.CanChangeStatus && account.AccountStatus is 0 or 1)
            {
                var activate = account.AccountStatus == 0;
                AddButton(activate ? "تفعيل الحساب" : "إيقاف الحساب", async () =>
                {
                    var identityVerified = false;
                    if (activate && isResident)
                    {
                        identityVerified = await DisplayAlertAsync("تأكيد التحقق", "أؤكد أنني تحققت من هوية الساكن وملكيته لرقم الهاتف قبل تفعيل الحساب.", "تم التحقق", "إلغاء");
                        if (!identityVerified) return;
                    }
                    if (!await DisplayAlertAsync("تأكيد الإجراء", activate ? "تفعيل هذا الحساب؟" : "إيقاف هذا الحساب؟", "تأكيد", "إلغاء")) return;
                    var mutation = await _api.SetSuperAdminManagedAccountStatusAsync(_token, account.AccountId,
                        new MobileAccountStatusRequest(activate, identityVerified));
                    await DisplayAlertAsync("إدارة الحساب", mutation?.Message ?? "تعذر تنفيذ العملية.", "حسناً");
                    await LoadAsync();
                }, card);
            }

            var canResetPin = account.CanManagePin && (account.AccountStatus == 1 ||
                (account.AccountStatus == 0 && isResident && !isManagedAdmin && roles.Length == 1));
            if (canResetPin)
            {
                AddButton("إصدار PIN مؤقت", async () =>
                {
                    var identityVerified = false;
                    if (account.RequiresIdentityVerificationForPin)
                    {
                        identityVerified = await DisplayAlertAsync("تأكيد هوية الساكن", "أؤكد أنني تحققت من هوية الساكن وملكيته لرقم الهاتف قبل إصدار PIN جديد.", "تم التحقق", "إلغاء");
                        if (!identityVerified) return;
                    }
                    if (!await DisplayAlertAsync("إصدار PIN", "سيتم إلغاء PIN السابق وإظهار PIN مؤقت مرة واحدة فقط. هل تريد المتابعة؟", "إصدار", "إلغاء")) return;
                    var mutation = await _api.ResetSuperAdminManagedAccountPinAsync(_token, account.AccountId,
                        new MobileAccountPinResetRequest(identityVerified));
                    if (mutation?.Success == true && !string.IsNullOrWhiteSpace(mutation.TemporaryPin))
                        await DisplayAlertAsync("PIN مؤقت — يُعرض مرة واحدة", $"{mutation.Message}\n\nPIN: {mutation.TemporaryPin}\n\nلا تحفظه داخل التطبيق، وسلّمه لصاحب الحساب بعد التحقق.", "تم");
                    else
                        await DisplayAlertAsync("إدارة PIN", mutation?.Message ?? "تعذر إصدار PIN.", "حسناً");
                    await LoadAsync();
                }, card);
            }
        }
        if (result.Page > 1)
            AddButton("الصفحة السابقة", () => LoadSuperAdminAccountsAsync(result.Page - 1, search));
        if (result.Page < result.TotalPages)
            AddButton("الصفحة التالية", () => LoadSuperAdminAccountsAsync(result.Page + 1, search));
    }

    private async Task LoadSuperAdminAdminsAsync()
    {
        if (!IsSuperAdmin) { AddText("هذه الوظيفة متاحة لمسؤول المنصة فقط.", 14, "#B42318"); return; }
        var buildings = await _api.GetSuperAdminBuildingsAsync(_token, 1, 50);
        var result = await _api.GetSuperAdminManagedAdminsAsync(_token);
        if (result is null) { AddEmpty("تعذر تحميل مسؤولي المباني."); return; }
        AddText($"مسؤولو المباني: {result.Total}", 13, "#66756D");
        var permissionKeys = new[]
        {
            "buildings.manage","admins.manage","residents.manage","apartment.disable",
            "dvrs.manage","cameras.view","cameras.manage","template.import",
            "wallet.manage","expenses.manage","revenues.manage","categories.manage","reports.view",
            "polls.manage","maintenance.manage","notifications.send","whatsapp.use",
            "audit.view.all","audit.view.building","audit.view.own","system.logs.view","system.health.view",
            "settings.manage.global","settings.manage.building","settings.manage.own",
            "tools.manage","backup.manage","backup.view","backup.create","backup.download","backup.restore","backup.delete","sync.manage"
        };
        AddButton("إنشاء مسؤول مبنى", async () =>
        {
            if (buildings?.Items is null || buildings.Items.Count == 0)
            { await DisplayAlertAsync("إدارة المسؤولين", "أنشئ مبنى أولاً من شاشة إدارة المباني.", "حسناً"); return; }
            var options = buildings.Items.Select(item => $"{item.Name} ({item.BuildingNumber})").ToArray();
            var selected = await DisplayActionSheetAsync("اختر المبنى", "إلغاء", null, options);
            var selectedIndex = Array.IndexOf(options, selected);
            if (selectedIndex < 0) return;
            var name = await DisplayPromptAsync("مسؤول جديد", "الاسم الكامل");
            if (string.IsNullOrWhiteSpace(name)) return;
            var phone = await DisplayPromptAsync("مسؤول جديد", "رقم الهاتف بصيغة دولية");
            if (string.IsNullOrWhiteSpace(phone)) return;
            var pin = await DisplayPromptAsync("PIN", "أدخل PIN من 6 إلى 12 رقمًا", keyboard: Keyboard.Numeric);
            if (string.IsNullOrWhiteSpace(pin)) return;
            var permissionsText = await DisplayPromptAsync("الصلاحيات", "اكتب مفاتيح الصلاحيات مفصولة بفاصلة. اتركها فارغة لأقل صلاحيات.", initialValue: "");
            if (permissionsText is null) return;
            var permissions = permissionsText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(permission => permissionKeys.Contains(permission, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
            var request = new MobileManagedAdminCreateRequest(name.Trim(), phone.Trim(),
                buildings.Items[selectedIndex].Id, pin, permissions);
            var created = await _api.CreateSuperAdminManagedAdminAsync(_token, request);
            await DisplayAlertAsync("إدارة المسؤولين", created?.Message ?? "تعذر إنشاء المسؤول.", "حسناً");
            await LoadAsync();
        });
        foreach (var admin in result.Items)
        {
            var card = AddCard(admin.Name, $"{admin.Phone}\nالمباني: {string.Join(", ", admin.BuildingIds)}\nالحالة: {(admin.IsActive ? "نشط" : "متوقف")}\nالصلاحيات: {string.Join(", ", admin.Permissions)}",
                $"Account: {admin.AccountId}");
            AddButton("تعديل البيانات والصلاحيات", async () =>
            {
                var name = await DisplayPromptAsync("تعديل المسؤول", "الاسم", initialValue: admin.Name);
                if (name is null) return;
                var phone = await DisplayPromptAsync("تعديل المسؤول", "الهاتف", initialValue: admin.Phone);
                if (phone is null) return;
                var currentPermissions = string.Join(",", admin.Permissions);
                var permissionText = await DisplayPromptAsync("الصلاحيات", "مفاتيح الصلاحيات مفصولة بفاصلة", initialValue: currentPermissions);
                if (permissionText is null) return;
                var selected = permissionText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(permission => permissionKeys.Contains(permission, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
                var updated = await _api.UpdateSuperAdminManagedAdminAsync(_token, Guid.Parse(admin.AccountId),
                    new MobileManagedAdminUpdateRequest(name, phone, selected, admin.IsActive));
                await DisplayAlertAsync("إدارة المسؤولين", updated?.Message ?? "تعذر تحديث البيانات.", "حسناً");
                await LoadAsync();
            }, card);

            if (Guid.TryParse(admin.AccountId, out var permissionAdminId))
            {
                AddButton("إدارة الصلاحيات التفصيلية", () => LoadPlatformAdminPermissionsAsync(permissionAdminId, admin.Name), card);
            }
            AddButton(admin.IsActive ? "إيقاف المسؤول" : "تفعيل المسؤول", async () =>
            {
                if (!await DisplayAlertAsync("تأكيد", admin.IsActive ? "إيقاف دخول المسؤول؟" : "إعادة تفعيل المسؤول؟", "تأكيد", "إلغاء")) return;
                var updated = await _api.SetSuperAdminManagedAdminStatusAsync(_token, Guid.Parse(admin.AccountId),
                    new MobileManagedAdminStatusRequest(!admin.IsActive));
                await DisplayAlertAsync("إدارة المسؤولين", updated?.Message ?? "تعذر تغيير الحالة.", "حسناً");
                await LoadAsync();
            }, card);
            AddButton("تغيير PIN", async () =>
            {
                var pin = await DisplayPromptAsync("تغيير PIN", "PIN جديد من 6 إلى 12 رقمًا", keyboard: Keyboard.Numeric);
                if (string.IsNullOrWhiteSpace(pin)) return;
                if (!await DisplayAlertAsync("تأكيد PIN", "سيتم إلغاء PIN السابق فورًا. متابعة؟", "تأكيد", "إلغاء")) return;
                var updated = await _api.ChangeSuperAdminManagedAdminPinAsync(_token, Guid.Parse(admin.AccountId),
                    new MobileManagedAdminPinRequest(pin));
                await DisplayAlertAsync("إدارة PIN", updated?.Message ?? "تعذر تغيير PIN.", "حسناً");
            }, card);
            AddButton("إلغاء إسناد المسؤول", async () =>
            {
                if (!await DisplayAlertAsync("تأكيد الإلغاء", "سيتم سحب صلاحيات المسؤول وإلغاء وصوله دون حذف بيانات الهوية. متابعة؟", "سحب الوصول", "إلغاء")) return;
                var deleted = await _api.DeleteSuperAdminManagedAdminAsync(_token, Guid.Parse(admin.AccountId));
                await DisplayAlertAsync("إدارة المسؤولين", deleted ? "تم سحب وصول المسؤول." : "تعذر سحب الوصول.", "حسناً");
                await LoadAsync();
            }, card);
        }
    }

    private async Task LoadManagedResidentsAsync()
    {
        if (!IsAdmin || !_profile!.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase))
        {
            AddText("لا تملك صلاحية إدارة السكان.", 14, "#B42318");
            return;
        }
        var residents = await _api.GetManagedResidentsAsync(_token);
        if (residents is null) { AddEmpty("تعذر تحميل قائمة السكان."); return; }
        var building = await _api.GetBuildingManagementAsync(_token);
        var apartments = building?.Apartments ?? [];
        var apartmentNames = apartments.ToDictionary(item => item.Id, item => $"شقة {item.Number} • {item.FloorLabel}", StringComparer.Ordinal);
        AddCard("إدارة السكان", $"عدد السجلات: {residents.Residents.Count}");
        AddButton("إضافة ساكن", async () =>
        {
            if (apartments.Count == 0) { await DisplayAlertAsync("السكان", "يجب إضافة الشقق أولاً.", "حسناً"); return; }
            var choices = apartments.Select(item => $"{item.Number} - {item.FloorLabel}").ToArray();
            var selected = await DisplayActionSheetAsync("اختر الشقة", "إلغاء", null, choices);
            var index = Array.IndexOf(choices, selected);
            if (index < 0) return;
            var name = await DisplayPromptAsync("إضافة ساكن", "اسم الساكن");
            if (string.IsNullOrWhiteSpace(name)) return;
            var phone = await DisplayPromptAsync("بيانات الساكن", "رقم الهاتف (يمكن تركه فارغاً)");
            var whatsapp = await DisplayPromptAsync("بيانات الساكن", "واتساب (اختياري)");
            var email = await DisplayPromptAsync("بيانات الساكن", "البريد الإلكتروني (اختياري)");
            var primary = await DisplayAlertAsync("الساكن الرئيسي", "هل هذا هو الساكن الرئيسي للشقة؟", "نعم", "لا");
            var owner = await DisplayAlertAsync("صفة الساكن", "هل الساكن مالك الشقة؟", "مالك", "مستأجر");
            var created = await _api.CreateManagedResidentAsync(_token, new MobileResidentCreateRequest(apartments[index].Id,
                name.Trim(), phone ?? "", whatsapp, email, primary, owner));
            if (created is null) await DisplayAlertAsync("السكان", "تعذر إضافة الساكن. راجع البيانات أو صلاحيات الباقة.", "حسناً");
            await LoadAsync();
        });
        if (residents.Residents.Count == 0) { AddEmpty("لا يوجد سكان مسجلون لهذا المبنى."); return; }
        foreach (var resident in residents.Residents)
        {
            var apartment = apartmentNames.TryGetValue(resident.ApartmentId, out var label) ? label : resident.ApartmentId;
            var status = resident.AccountStatus == 0 ? "حساب بانتظار PIN" : resident.AccountStatus == 1 ? (resident.IsActive ? "نشط" : "صلاحية معطلة") : resident.AccountStatus is 2 or 3 ? "حساب موقوف" : "حساب غير مُنشأ";
            var card = AddCard(resident.Name, $"{apartment} • {resident.Phone}\n{(resident.IsOwner ? "مالك" : "مقيم")} • {(resident.IsPrimary ? "رئيسي" : "تابع")} • {status}",
                string.IsNullOrWhiteSpace(resident.Email) ? resident.Whatsapp : resident.Email);
            AddButton("تعديل البيانات", async () =>
            {
                var name = await DisplayPromptAsync("تعديل الساكن", "الاسم", initialValue: resident.Name);
                if (string.IsNullOrWhiteSpace(name)) return;
                var phone = await DisplayPromptAsync("تعديل الساكن", "الهاتف", initialValue: resident.Phone);
                var whatsapp = await DisplayPromptAsync("تعديل الساكن", "واتساب", initialValue: resident.Whatsapp);
                var email = await DisplayPromptAsync("تعديل الساكن", "البريد الإلكتروني", initialValue: resident.Email);
                var primary = await DisplayAlertAsync("الساكن الرئيسي", "هل هذا هو الساكن الرئيسي؟", "نعم", "لا");
                var owner = await DisplayAlertAsync("صفة الساكن", "هل هو مالك؟", "مالك", "مستأجر");
                await _api.UpdateManagedResidentAsync(_token, resident.Id, new MobileResidentUpdateRequest(name.Trim(), phone ?? "", whatsapp, email, primary, owner));
                await LoadAsync();
            }, card);
            AddButton("نقل إلى شقة أخرى", async () =>
            {
                var targets = apartments.Where(item => item.Id != resident.ApartmentId).ToArray();
                if (targets.Length == 0) { await DisplayAlertAsync("نقل الساكن", "لا توجد شقق أخرى.", "حسناً"); return; }
                var choices = targets.Select(item => $"{item.Number} - {item.FloorLabel}").ToArray();
                var selected = await DisplayActionSheetAsync("اختر الشقة الجديدة", "إلغاء", null, choices);
                var index = Array.IndexOf(choices, selected);
                if (index < 0) return;
                if (!await DisplayAlertAsync("تأكيد النقل", $"نقل {resident.Name} إلى {choices[index]}؟", "نقل", "إلغاء")) return;
                await _api.MoveManagedResidentAsync(_token, resident.Id, new MobileResidentMoveRequest(targets[index].Id));
                await LoadAsync();
            }, card);
            if (resident.AccountStatus == 1)
                AddButton(resident.IsDisabled ? "إعادة تفعيل الصلاحية" : "تعطيل الساكن", async () =>
                {
                    var reason = await DisplayPromptAsync(resident.IsDisabled ? "إعادة التفعيل" : "تعطيل الساكن", "السبب (اختياري)");
                    if (reason is null) return;
                    await _api.SetManagedResidentStatusAsync(_token, resident.Id, new MobileResidentStatusRequest(resident.IsDisabled ? "enable" : "disable", reason));
                    await LoadAsync();
                }, card);
            else if (resident.AccountStatus == 0)
                AddText("الحساب في انتظار التسجيل الفردي وإصدار PIN بعد التحقق من الهوية ورقم الهاتف.", 12, "#9A6700");
            else if (resident.AccountStatus is 2 or 3)
                AddText("الحساب موقوف أو مقيد؛ يحتاج مراجعة إدارة الحسابات، ولا يمكن تفعيله من ملف الساكن.", 12, "#B42318");
        }
        AddText("ملاحظة: إصدار أو تغيير PIN لا يتم من ملف الساكن؛ يتم عبر التسجيل الفردي والتحقق الأمني.", 12, "#66756D");
    }
    private async Task LoadBuildingManagementAsync()
    {
        if (!IsAdmin || !_profile!.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase))
        {
            AddText("You do not have permission to manage building apartments.", 14, "#B42318");
            return;
        }

        var building = await _api.GetBuildingManagementAsync(_token);
        if (building is null)
        {
            AddEmpty("Building information is unavailable.");
            return;
        }

        AddCard(building.BuildingName, $"{building.BuildingNumber}  •  {building.Apartments.Count} apartments  •  {building.Floors.Count} floors");
        AddMetric("Active apartments", building.Apartments.Count(apartment => !apartment.IsClosed && !apartment.IsDisabled).ToString(CultureInfo.InvariantCulture));
        AddMetric("Closed / disabled", building.Apartments.Count(apartment => apartment.IsClosed || apartment.IsDisabled).ToString(CultureInfo.InvariantCulture));

        AddText("Floors", 17, "#12433C", true);
        if (building.Floors.Count == 0) AddEmpty("No floors have been configured.");
        foreach (var floor in building.Floors)
            AddCard(floor.Label, $"{floor.ApartmentCount} apartments");

        AddText("Apartments", 17, "#12433C", true);
        if (building.Apartments.Count == 0) AddEmpty("No apartments have been configured.");
        foreach (var apartment in building.Apartments)
        {
            var state = apartment.IsDisabled ? "Disabled" : apartment.IsClosed ? "Closed" : "Active";
            var details = string.Join("  •  ", new[]
            {
                string.IsNullOrWhiteSpace(apartment.FloorLabel) ? "Floor not assigned" : apartment.FloorLabel,
                string.IsNullOrWhiteSpace(apartment.Owner) ? "Owner not set" : apartment.Owner,
                string.IsNullOrWhiteSpace(apartment.Phone) ? "Phone not set" : apartment.Phone,
                $"Monthly fee: {apartment.MonthlyFee.ToString("N2", CultureInfo.CurrentCulture)}",
                state
            });
            var card = AddCard($"Apartment {apartment.Number}{(string.IsNullOrWhiteSpace(apartment.Label) ? "" : " — " + apartment.Label)}", details,
                string.IsNullOrWhiteSpace(apartment.DisabledReason) ? null : apartment.DisabledReason);
            AddButton("تعديل بيانات الشقة", async () =>
            {
                var owner = await DisplayPromptAsync("تعديل الشقة", "اسم المالك أو المسؤول", initialValue: apartment.Owner);
                if (string.IsNullOrWhiteSpace(owner)) return;
                var label = await DisplayPromptAsync("تعديل الشقة", "وصف الشقة (اختياري)", initialValue: apartment.Label);
                var feeText = await DisplayPromptAsync("الرسوم الشهرية", "المبلغ", initialValue: apartment.MonthlyFee.ToString(CultureInfo.CurrentCulture));
                if (!decimal.TryParse(feeText, NumberStyles.Number, CultureInfo.CurrentCulture, out var fee) || fee < 0)
                {
                    await DisplayAlertAsync("الرسوم الشهرية", "أدخل مبلغاً صحيحاً غير سالب.", "حسناً");
                    return;
                }
                var notes = await DisplayPromptAsync("ملاحظات الشقة", "ملاحظات (اختياري)", initialValue: apartment.Notes);
                var email = await DisplayPromptAsync("البريد الإلكتروني", "بريد المالك أو المسؤول (اختياري)", initialValue: apartment.Email);
                var updated = await _api.UpdateApartmentDetailsAsync(_token, apartment.Id,
                    new MobileApartmentUpdateRequest(owner.Trim(), label ?? "", fee, notes, email));
                if (updated is null) await DisplayAlertAsync("تعديل الشقة", "تعذر حفظ التعديلات.", "حسناً");
                await LoadAsync();
            }, card);
            AddButton(apartment.IsClosed ? "فتح الشقة" : "إغلاق الشقة", async () =>
            {
                var reason = apartment.IsClosed ? null : await DisplayPromptAsync("إغلاق الشقة", "سبب الإغلاق (اختياري)");
                if (!apartment.IsClosed && reason is null) return;
                await _api.SetApartmentStatusAsync(_token, apartment.Id, apartment.IsClosed ? "open" : "close", reason);
                await LoadAsync();
            }, card);
            AddButton(apartment.IsDisabled ? "إعادة تفعيل الحساب" : "تعطيل الحساب", async () =>
            {
                var reason = await DisplayPromptAsync(apartment.IsDisabled ? "إعادة التفعيل" : "تعطيل الحساب", "السبب (اختياري)");
                if (reason is null) return;
                await _api.SetApartmentStatusAsync(_token, apartment.Id, apartment.IsDisabled ? "enable" : "disable", reason);
                await LoadAsync();
            }, card);
        }
    }
    private async Task LoadDvrManagementAsync()
    {
        if (!IsAdmin || !_profile!.Permissions.Contains("dvrs.manage", StringComparer.OrdinalIgnoreCase))
        {
            AddText("ليس لديك صلاحية إدارة أجهزة DVR والكاميرات.", 14, "#B42318");
            return;
        }

        AddText("إدارة أجهزة التسجيل والكاميرات المرتبطة بالمبنى. بيانات كلمات المرور لا تُعرض بعد حفظها.", 13, "#66756D");
        AddButton("إضافة جهاز DVR", async () =>
        {
            var name = await DisplayPromptAsync("جهاز DVR جديد", "اسم الجهاز");
            if (string.IsNullOrWhiteSpace(name)) return;
            var ip = await DisplayPromptAsync("اتصال DVR", "عنوان IP داخلي (مثل 192.168.1.20)");
            if (string.IsNullOrWhiteSpace(ip)) return;
            var portText = await DisplayPromptAsync("اتصال DVR", "المنفذ", initialValue: "554", keyboard: Keyboard.Numeric);
            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            {
                await DisplayAlertAsync("اتصال DVR", "أدخل رقم منفذ صحيحاً.", "حسناً");
                return;
            }
            var brand = await DisplayPromptAsync("نوع الجهاز", "الشركة (Hikvision / Dahua / ONVIF / Other)", initialValue: "Other");
            var username = await DisplayPromptAsync("بيانات الدخول", "اسم المستخدم (اختياري)");
            var password = await PromptSecureTextAsync("بيانات الدخول", "كلمة المرور (اختياري)");
            if (password is null) return;
            var created = await _api.CreateDvrAsync(_token, new MobileDvrCreateRequest(
                name.Trim(), ip.Trim(), port, brand?.Trim() ?? "Other", username?.Trim() ?? "", password ?? ""));
            await DisplayAlertAsync("أجهزة DVR", created is null ? "تعذر إضافة الجهاز. تحقق من العنوان والصلاحيات." : "تمت إضافة جهاز DVR.", "حسناً");
            await LoadAsync();
        });

        var response = await _api.GetDvrDevicesAsync(_token);
        if (response is null || response.Items.Count == 0)
        {
            AddEmpty("لا توجد أجهزة DVR مسجلة لهذا المبنى.");
            return;
        }

        var canManageCameras = _profile.Permissions.Contains("cameras.manage", StringComparer.OrdinalIgnoreCase);
        foreach (var device in response.Items)
        {
            var state = device.IsActive ? "نشط" : "معطل";
            var card = AddCard(device.Name, $"{device.Brand} • {device.IpAddress}:{device.Port} • {state}",
                $"{device.Cameras.Count(camera => camera.IsActive)} كاميرا نشطة من {device.Cameras.Count}");
            AddButton("تعديل إعدادات الجهاز", async () =>
            {
                var name = await DisplayPromptAsync("تعديل DVR", "اسم الجهاز", initialValue: device.Name);
                if (string.IsNullOrWhiteSpace(name)) return;
                var ip = await DisplayPromptAsync("تعديل DVR", "عنوان IP الداخلي", initialValue: device.IpAddress);
                if (string.IsNullOrWhiteSpace(ip)) return;
                var portText = await DisplayPromptAsync("تعديل DVR", "المنفذ", initialValue: device.Port.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
                if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
                {
                    await DisplayAlertAsync("تعديل DVR", "أدخل رقم منفذ صحيحاً.", "حسناً");
                    return;
                }
                var brand = await DisplayPromptAsync("تعديل DVR", "الشركة", initialValue: device.Brand);
                var username = await DisplayPromptAsync("تعديل DVR", "اسم المستخدم", initialValue: device.Username);
                var newPassword = await PromptSecureTextAsync("تغيير كلمة المرور", "اتركه فارغاً للاحتفاظ بكلمة المرور الحالية.");
                if (newPassword is null) return;
                var result = await _api.UpdateDvrAsync(_token, device.Id, new MobileDvrUpdateRequest(
                    name.Trim(), ip.Trim(), port, brand?.Trim() ?? device.Brand,
                    username?.Trim() ?? device.Username, string.IsNullOrEmpty(newPassword) ? null : newPassword, device.IsActive));
                if (result is null || !result.Success)
                    await DisplayAlertAsync("تحديث DVR", "تم حفظ بيانات الجهاز أو جزء منها، لكن مزامنة البث لم تكتمل. راجع اتصال MediaMTX.", "حسناً");
                else
                    await DisplayAlertAsync("تحديث DVR", "تم تحديث الجهاز ومزامنة مسارات الكاميرات.", "حسناً");
                await LoadAsync();
            }, card);

            AddButton(device.IsActive ? "تعطيل جهاز DVR" : "تفعيل جهاز DVR", async () =>
            {
                var confirm = await DisplayAlertAsync("تأكيد", device.IsActive
                    ? "سيتم إيقاف مسارات كاميرات هذا الجهاز. هل تريد المتابعة؟"
                    : "هل تريد إعادة تفعيل الجهاز؟", "متابعة", "إلغاء");
                if (!confirm) return;
                var result = await _api.UpdateDvrAsync(_token, device.Id, new MobileDvrUpdateRequest(
                    device.Name, device.IpAddress, device.Port, device.Brand, device.Username, null, !device.IsActive));
                if (result is null || !result.Success)
                    await DisplayAlertAsync("أجهزة DVR", "تم حفظ الحالة، لكن مزامنة مسارات البث تحتاج مراجعة.", "حسناً");
                await LoadAsync();
            }, card);

            if (canManageCameras && device.IsActive)
                AddButton("إضافة كاميرا", async () =>
                {
                    var name = await DisplayPromptAsync("كاميرا جديدة", "اسم الكاميرا");
                    if (string.IsNullOrWhiteSpace(name)) return;
                    var channelText = await DisplayPromptAsync("رقم القناة", "رقم القناة من 1 إلى 256", keyboard: Keyboard.Numeric);
                    if (!int.TryParse(channelText, NumberStyles.None, CultureInfo.InvariantCulture, out var channel) || channel is < 1 or > 256)
                    {
                        await DisplayAlertAsync("رقم القناة", "أدخل رقم قناة صحيحاً.", "حسناً");
                        return;
                    }
                    var path = await DisplayPromptAsync("مسار RTSP", "اختياري؛ اتركه فارغاً لاستخدام المسار الافتراضي للشركة.");
                    var result = await _api.AddCameraAsync(_token, device.Id,
                        new MobileCameraCreateRequest(name.Trim(), channel, path?.Trim()));
                    if (result is null || !result.Success)
                        await DisplayAlertAsync("الكاميرات", "تم تسجيل الكاميرا، لكن تعذرت مزامنة مسار البث. راجع إعدادات MediaMTX.", "حسناً");
                    else
                        await DisplayAlertAsync("الكاميرات", "تمت إضافة الكاميرا.", "حسناً");
                    await LoadAsync();
                }, card);

            foreach (var camera in device.Cameras)
            {
                var cameraCard = AddCard($"CH {camera.Channel} — {camera.Name}",
                    string.IsNullOrWhiteSpace(camera.RtspPath) ? "المسار الافتراضي للشركة" : camera.RtspPath,
                    camera.IsActive ? "نشطة" : "معطلة");
                if (canManageCameras)
                {
                    AddButton("تعديل بيانات الكاميرا وحالتها", async () =>
                    {
                        var name = await DisplayPromptAsync("تعديل الكاميرا", "اسم الكاميرا", initialValue: camera.Name);
                        if (string.IsNullOrWhiteSpace(name)) return;
                        var channelText = await DisplayPromptAsync("رقم القناة", "رقم القناة من 1 إلى 256",
                            initialValue: camera.Channel.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
                        if (!int.TryParse(channelText, NumberStyles.None, CultureInfo.InvariantCulture, out var channel) ||
                            channel is < 1 or > 256)
                        {
                            await DisplayAlertAsync("رقم القناة", "أدخل رقم قناة صحيحاً.", "حسناً");
                            return;
                        }
                        var path = await DisplayPromptAsync("مسار RTSP", "اتركه فارغاً لاستخدام المسار الافتراضي للشركة.",
                            initialValue: camera.RtspPath);
                        var status = await DisplayActionSheetAsync("حالة الكاميرا", "إلغاء", null, "نشطة", "معطلة");
                        if (status is not ("نشطة" or "معطلة")) return;
                        var result = await _api.UpdateCameraAsync(_token, device.Id, camera.Id,
                            new MobileCameraUpdateRequest(name.Trim(), channel, path?.Trim(),
                                string.Equals(status, "نشطة", StringComparison.Ordinal)));
                        if (result is null || !result.Success)
                            await DisplayAlertAsync("الكاميرات", "تم حفظ بيانات الكاميرا، لكن مزامنة البث لم تكتمل. راجع MediaMTX.", "حسناً");
                        else
                            await DisplayAlertAsync("الكاميرات", "تم تحديث الكاميرا.", "حسناً");
                        await LoadAsync();
                    }, cameraCard);
                }
            }
        }
    }

    private async Task<string?> PromptSecureTextAsync(string title, string message)
    {
        var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entry = new Entry
        {
            IsPassword = true,
            Placeholder = "••••••••",
            BackgroundColor = Colors.White,
            ClearButtonVisibility = ClearButtonVisibility.WhileEditing
        };
        var save = new Button { Text = "حفظ", BackgroundColor = Color.FromArgb("#176B5B"), TextColor = Colors.White };
        var cancel = new Button { Text = "إلغاء", BackgroundColor = Color.FromArgb("#E8ECEA"), TextColor = Color.FromArgb("#344740") };
        var modal = new ContentPage
        {
            Title = title,
            BackgroundColor = Color.FromArgb("#F3F6F4"),
            FlowDirection = MobileLocalization.Direction,
            Content = new VerticalStackLayout
            {
                Padding = 24,
                Spacing = 16,
                VerticalOptions = LayoutOptions.Center,
                Children =
                {
                    new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#12433C") },
                    new Label { Text = message, FontSize = 14, TextColor = Color.FromArgb("#66756D") },
                    entry,
                    new HorizontalStackLayout { Spacing = 10, Children = { cancel, save } }
                }
            }
        };
        save.Clicked += async (_, _) =>
        {
            completion.TrySetResult(entry.Text ?? "");
            await Navigation.PopModalAsync();
        };
        cancel.Clicked += async (_, _) =>
        {
            completion.TrySetResult(null);
            await Navigation.PopModalAsync();
        };
        modal.Disappearing += (_, _) => completion.TrySetResult(null);
        await Navigation.PushModalAsync(modal);
        return await completion.Task;
    }

    private async Task LoadQrAsync()
    {
        if (IsResident)
        {
            AddText("رمز QR الثابت للشقة المرتبطة بحسابك.", 13, "#66756D");
            var png = await _api.DownloadApartmentBadgeAsync(_token);
            if (png is null || png.Length == 0)
            {
                AddText("خدمة QR غير متاحة لهذا المبنى أو لم يتم تفعيلها في الباقة.", 14, "#B42318");
                return;
            }
            _content.Children.Add(new Border
            {
                BackgroundColor = Colors.White,
                Stroke = Color.FromArgb("#E1E9E4"),
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
                Padding = 16,
                Content = new Image { Source = ImageSource.FromStream(() => new MemoryStream(png)), HeightRequest = 260, Aspect = Aspect.AspectFit }
            });
            AddButton("مشاركة رمز QR", async () =>
            {
                var path = System.IO.Path.Combine(FileSystem.CacheDirectory, "apartment-access-qr.png");
                await File.WriteAllBytesAsync(path, png);
                await Share.Default.RequestAsync(new ShareFileRequest("رمز دخول الشقة", new ShareFile(path, "image/png")));
            });
            return;
        }

        if (!IsAdmin || !_profile!.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase))
        {
            AddText("إدارة رموز QR متاحة لمسؤول المبنى المصرح له فقط.", 14, "#B42318");
            return;
        }

        AddText("إنشاء رابط دخول مؤقت لشقة نشطة. الرابط سري وينتهي تلقائيًا.", 13, "#66756D");
        var apartments = await _api.GetQrApartmentsAsync(_token);
        if (apartments is null || apartments.Count == 0)
        {
            AddEmpty("لا توجد شقق نشطة متاحة لرموز QR.");
            return;
        }
        var picker = new Picker
        {
            Title = "اختر الشقة",
            ItemsSource = apartments.ToList(),
            ItemDisplayBinding = new Binding(nameof(MobileQrApartmentOption.DisplayLabel)),
            BackgroundColor = Colors.White
        };
        picker.SelectedIndex = 0;
        _content.Children.Add(picker);
        AddButton("إنشاء رابط دخول مؤقت", async () =>
        {
            if (picker.SelectedItem is not MobileQrApartmentOption apartment) return;
            var minutesText = await DisplayPromptAsync("مدة الرابط", "المدة بالدقائق (1 إلى 60)", initialValue: "10", keyboard: Keyboard.Numeric);
            if (!int.TryParse(minutesText, out var minutes) || minutes is < 1 or > 60)
            {
                await DisplayAlertAsync("مدة غير صحيحة", "اختر مدة من دقيقة إلى 60 دقيقة.", "حسنًا");
                return;
            }
            var oneTime = await DisplayAlertAsync("عدد الاستخدامات", "هل تريد أن يعمل الرابط مرة واحدة فقط؟", "مرة واحدة", "متعدد الاستخدامات");
            var result = await _api.CreateQrAccessLinkAsync(_token,
                new MobileQrAccessLinkRequest(apartment.ApartmentId, minutes, oneTime));
            if (result is null)
            {
                await DisplayAlertAsync("رمز الدخول", "تعذر إنشاء الرابط. تحقق من صلاحية إدارة السكان وتفعيل ميزة QR.", "حسنًا");
                return;
            }
            AddCard($"رابط الشقة {result.ApartmentNumber}", result.Url,
                $"ينتهي: {result.ExpiresAtUtc.ToLocalTime():g} • {(result.OneTime ? "استخدام واحد" : "متعدد الاستخدامات")}");
            AddButton("نسخ الرابط", () => Clipboard.Default.SetTextAsync(result.Url));
            AddButton("مشاركة الرابط", () => Share.Default.RequestAsync(new ShareTextRequest(result.Url, "رابط دخول الشقة")));
        });
        AddButton("تحميل QR ثابت للشقة المختارة", async () =>
        {
            if (picker.SelectedItem is not MobileQrApartmentOption apartment) return;
            var png = await _api.DownloadApartmentBadgeAsync(_token, apartment.ApartmentId);
            if (png is null || png.Length == 0)
            {
                await DisplayAlertAsync("رمز QR", "تعذر إنشاء الرمز لهذه الشقة.", "حسنًا");
                return;
            }
            var path = System.IO.Path.Combine(FileSystem.CacheDirectory, $"apartment-{apartment.ApartmentNumber}-qr.png");
            await File.WriteAllBytesAsync(path, png);
            await Share.Default.RequestAsync(new ShareFileRequest("رمز QR للشقة", new ShareFile(path, "image/png")));
        });
    }

    private async Task LoadPlatformAsync()
    {
        if (!IsSuperAdmin) { AddText("هذه الصفحة لمسؤول المنصة فقط.", 14, "#B42318"); return; }
        var overview = await _api.GetSuperAdminOverviewAsync(_token);
        if (overview is null) { AddEmpty("تعذر تحميل مؤشرات المنصة."); return; }
        AddMetric("إجمالي العملاء", overview.TotalTenants.ToString());
        AddMetric("العملاء النشطون", overview.ActiveTenants.ToString());
        AddMetric("العملاء التجريبيون", overview.DemoTenants.ToString());
        AddMetric("الاشتراكات", overview.TotalSubscriptions.ToString());
        AddMetric("الاشتراكات النشطة", overview.ActiveSubscriptions.ToString());
        AddMetric("الاشتراكات التجريبية", overview.TrialSubscriptions.ToString());
        AddButton("عرض الاشتراكات", async () => await Navigation.PushAsync(new MobileFeaturePage(_api, "subscriptions")));
    }

    private async Task LoadSubscriptionsAsync()
    {
        if (!IsSuperAdmin) { AddText("هذه الصفحة لمسؤول المنصة فقط.", 14, "#B42318"); return; }
        var result = await _api.GetSuperAdminSubscriptionsAsync(_token);
        if (result is null || result.Items.Count == 0) { AddEmpty("لا توجد اشتراكات."); return; }
        foreach (var item in result.Items)
            AddCard(item.TenantName, $"{item.PlanName}  •  {item.SubscriptionStatus}  •  {item.BillingCycle}",
                $"{item.PriceAmount:N2} {item.CurrencyCode}  •  ينتهي: {item.CurrentPeriodEndUtc.ToLocalTime():d}");
    }

    private string GetReadableProfileName()
    {
        if (_profile is null) return "";
        if (!string.IsNullOrWhiteSpace(_profile.DisplayName) && !Guid.TryParse(_profile.DisplayName.Trim(), out _))
            return _profile.DisplayName.Trim();
        if (IsResident)
        {
            var apartment = !string.IsNullOrWhiteSpace(_profile.ApartmentLabel) && !Guid.TryParse(_profile.ApartmentLabel.Trim(), out _)
                ? _profile.ApartmentLabel.Trim()
                : _profile.ApartmentNumber?.ToString() ?? "";
            return string.IsNullOrWhiteSpace(apartment) ? "الشقة" : $"شقة {apartment}";
        }
        return IsSuperAdmin ? "مسؤول المنصة" : "مسؤول المبنى";
    }

    private void AddHeader(string title)
    {
        var frame = new Border
        {
            BackgroundColor = Color.FromArgb("#123F36"),
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(22) },
            Padding = new Thickness(20, 20),
            Margin = new Thickness(0, 0, 0, 4),
            Shadow = new Shadow
            {
                Brush = Color.FromArgb("#173B32"),
                Opacity = 0.12f,
                Radius = 18,
                Offset = new Point(0, 6)
            },
            Content = new VerticalStackLayout
            {
                Spacing = 7,
                Children =
                {
                    new Label { Text = title, FontSize = 21, FontAttributes = FontAttributes.Bold, TextColor = Colors.White, LineBreakMode = LineBreakMode.WordWrap },
                    new Label { Text = GetReadableProfileName(), FontSize = 12, TextColor = Color.FromArgb("#D5E6E1") }
                }
            }
        };
        _content.Children.Add(frame);
    }

    private Border AddCard(string title, string body, string? meta = null)
    {
        var stack = new VerticalStackLayout { Spacing = 8 };
        stack.Children.Add(new Label
        {
            Text = title,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#173F35"),
            LineBreakMode = LineBreakMode.WordWrap
        });
        if (!string.IsNullOrWhiteSpace(body))
            stack.Children.Add(new Label
            {
                Text = body,
                FontSize = 13,
                TextColor = Color.FromArgb("#43534C"),
                LineBreakMode = LineBreakMode.WordWrap,
                LineHeight = 1.15
            });
        if (!string.IsNullOrWhiteSpace(meta))
            stack.Children.Add(new Label
            {
                Text = meta,
                FontSize = 11,
                TextColor = Color.FromArgb("#7A8981"),
                LineBreakMode = LineBreakMode.WordWrap
            });

        var card = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = Color.FromArgb("#E4ECE7"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(18) },
            Padding = new Thickness(17, 15),
            Margin = new Thickness(0, 1, 0, 3),
            Content = stack,
            Shadow = new Shadow
            {
                Brush = Color.FromArgb("#183B31"),
                Opacity = 0.045f,
                Radius = 14,
                Offset = new Point(0, 4)
            }
        };
        _content.Children.Add(card);
        return card;
    }

    private void AddMetric(string label, string value) => AddCard(label, value);

    private void AddText(string text, double size, string color = "#344740", bool bold = false, Border? parent = null)
    {
        var label = new Label
        {
            Text = text,
            FontSize = size,
            TextColor = Color.FromArgb(color),
            FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None,
            LineBreakMode = LineBreakMode.WordWrap,
            Margin = new Thickness(1, 2, 1, 4)
        };
        if (parent?.Content is VerticalStackLayout stack) stack.Children.Add(label);
        else _content.Children.Add(label);
    }

    private void AddEmpty(string text) => AddCard(
        MobileLocalization.CurrentLanguage switch
        {
            "ar" => "\u0644\u0627 \u062a\u0648\u062c\u062f \u0628\u064a\u0627\u0646\u0627\u062a",
            "fr" => "Aucune donnée",
            "de" => "Keine Daten",
            _ => "No data"
        }, text);

    private Button AddButton(string text, Func<Task> action, Border? parent = null)
    {
        var button = new Button
        {
            Text = text,
            BackgroundColor = Color.FromArgb("#176B5B"),
            TextColor = Colors.White,
            CornerRadius = 14,
            HeightRequest = 48,
            FontSize = 13,
            FontAttributes = FontAttributes.Bold,
            Padding = new Thickness(16, 10),
            Margin = new Thickness(0, 2, 0, 4)
        };
        button.Clicked += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await action(); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Feature action failed: {ex}");
                var arabic = MobileLocalization.CurrentLanguage == "ar";
                var title = arabic ? "\u062a\u0639\u0630\u0631 \u0627\u0644\u062a\u0646\u0641\u064a\u0630" : "Action failed";
                var message = arabic ? "\u062a\u062d\u0642\u0642 \u0645\u0646 \u0627\u0644\u0628\u064a\u0627\u0646\u0627\u062a \u0648\u0627\u0644\u0635\u0644\u0627\u062d\u064a\u0627\u062a \u062b\u0645 \u062d\u0627\u0648\u0644 \u0645\u0631\u0629 \u0623\u062e\u0631\u0649." : "Check the information and permissions, then try again.";
                await DisplayAlertAsync(title, message, "OK");
            }
            finally { button.IsEnabled = true; }
        };
        if (parent?.Content is VerticalStackLayout stack) stack.Children.Add(button);
        else _content.Children.Add(button);
        return button;
    }

    private static string GetTitle(string section) => section switch
    {
        "notifications" => MobileLocalization.Get("notifications"),
        "announcements" => MobileLocalization.Get("announcements"),
        "maintenance" => MobileLocalization.Get("maintenance"),
        "wallet" => MobileLocalization.Get("wallet"),
        "polls" => MobileLocalization.Get("polls"),
        "platform" => MobileLocalization.Get("platformOverview"),
        "subscriptions" => MobileLocalization.Get("customerSubscriptions"),
        "accounts" => "Account management",
        "buildings" => "Buildings",
        "demos" => "Demo requests",
        "finance" => MobileLocalization.Get("expenses"),
        "reports" => "Financial reports",
        "qr" => "QR access",
        "building-management" => "Building management",
        "residents" => MobileLocalization.Get("resident"),
        "cameras" => "DVR & Cameras",
        "backups" => "Backups & Restore",
        "languages" => "Languages",
        "phone-corrections" => "Phone updates",
        "resident-home" => "Home summary",
        "settings" => MobileLocalization.Get("settings"),
        _ => "BuildingManagement"
    };
}
