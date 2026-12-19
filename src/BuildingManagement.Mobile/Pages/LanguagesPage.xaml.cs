using System.Text.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;
using Path = System.IO.Path;

namespace BuildingManagement.Mobile.Pages;

public partial class LanguagesPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private string? _selectedCulture;
    private string? _selectedCategory;
    private string? _searchText;
    private bool _missingOnly;

    public LanguagesPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
    }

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
            if (!string.Equals(_profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase)
                || !_profile.Permissions.Contains("settings.manage.global", StringComparer.OrdinalIgnoreCase))
            {
                SummaryLabel.Text = "إدارة اللغات متاحة لمسؤول المنصة بصلاحية إدارة الإعدادات العامة فقط.";
                Sections.Children.Clear();
                return;
            }
            SummaryLabel.Text = "اللغات والترجمات";
            await RenderAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Languages load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل اللغات.";
        }
    }

    private async Task RenderAsync()
    {
        var page = await Task.Run(() => _api.GetLanguageAdminPageAsync(
            _token, _selectedCulture, _selectedCategory, _searchText, _missingOnly));
        if (page is null) throw new UnauthorizedAccessException();
        Sections.Children.Clear();

        var languages = page.Value.TryGetProperty("languages", out var languageArray) && languageArray.ValueKind == JsonValueKind.Array
            ? languageArray.EnumerateArray().ToArray() : [];
        var totalKeys = page.Value.TryGetProperty("totalKeys", out var totalValue) ? totalValue.ToString() : "0";
        var missingCount = page.Value.TryGetProperty("missingCount", out var missingValue) ? missingValue.ToString() : "0";
        AddCard("ملخص الترجمة",
            $"إجمالي المفاتيح: {totalKeys}\nالترجمات الناقصة أو غير الصالحة: {missingCount}\nاللغة الحالية: {_selectedCulture ?? "الافتراضية"}");

        AddButton("اختيار اللغة", async () =>
        {
            var options = languages.Select(x =>
            {
                var code = x.TryGetProperty("cultureCode", out var c) ? c.GetString() ?? "" : "";
                var native = x.TryGetProperty("nativeName", out var n) ? n.GetString() ?? code : code;
                var enabled = x.TryGetProperty("isEnabled", out var e) && e.ValueKind == JsonValueKind.True;
                return (Code: code, Label: $"{native} ({code}){(enabled ? "" : " — متوقفة")}");
            }).ToArray();
            var choice = await DisplayActionSheetAsync(MobileStrings.T("اختر لغة الترجمة"), "إلغاء", null, options.Select(x => x.Label).ToArray());
            var match = options.FirstOrDefault(x => x.Label == choice);
            if (string.IsNullOrWhiteSpace(match.Code)) return;
            _selectedCulture = match.Code;
            await RenderAsync();
        });

        AddButton("بحث في مفاتيح الترجمة", async () =>
        {
            var value = await DisplayPromptAsync(MobileStrings.T("البحث"), MobileStrings.T("ابحث باسم المفتاح أو مجموعة المصدر أو الوصف"), initialValue: _searchText);
            if (value is null) return;
            _searchText = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            await RenderAsync();
        });

        AddButton(_missingOnly ? "عرض كل الترجمات" : "عرض الناقص وغير الصالح فقط", async () =>
        {
            _missingOnly = !_missingOnly;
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
                var selected = await DisplayActionSheetAsync(MobileStrings.T("قسم الترجمة"), "إلغاء", null, choices);
                if (selected is not "كل الأقسام" && string.IsNullOrWhiteSpace(selected)) return;
                if (selected == "إلغاء") return;
                _selectedCategory = selected == "كل الأقسام" ? null : selected;
                await RenderAsync();
            });
        }

        AddSection("إدارة اللغات");
        AddButton("إضافة لغة جديدة", async () =>
        {
            var culture = await DisplayPromptAsync(MobileStrings.T("لغة جديدة"), MobileStrings.T("رمز الثقافة مثل fr أو de أو ar-SA"));
            if (string.IsNullOrWhiteSpace(culture)) return;
            var english = await DisplayPromptAsync(MobileStrings.T("لغة جديدة"), MobileStrings.T("الاسم باللغة الإنجليزية"));
            if (string.IsNullOrWhiteSpace(english)) return;
            var native = await DisplayPromptAsync(MobileStrings.T("لغة جديدة"), MobileStrings.T("الاسم المحلي"));
            if (string.IsNullOrWhiteSpace(native)) return;
            var direction = await DisplayActionSheetAsync(MobileStrings.T("اتجاه الكتابة"), "إلغاء", null, "LTR", "RTL");
            if (direction is not ("LTR" or "RTL")) return;
            var fallback = await DisplayPromptAsync(MobileStrings.T("لغة جديدة"), MobileStrings.T("رمز لغة احتياطية (اختياري)"));
            var flag = await DisplayPromptAsync(MobileStrings.T("لغة جديدة"), MobileStrings.T("رمز العلم أو Emoji (اختياري)"));
            var enabled = await DisplayAlertAsync(MobileStrings.T("تفعيل اللغة"), MobileStrings.T("هل تريد تفعيل اللغة فورًا؟"), "تفعيل", "حفظ كمتوقفة");
            var makeDefault = await DisplayAlertAsync(MobileStrings.T("اللغة الافتراضية"), MobileStrings.T("هل تريد جعلها اللغة الافتراضية للمنصة؟"), "نعم", "لا");
            var result = await Task.Run(() => _api.SavePlatformLanguageAsync(_token, new
            {
                culture = culture.Trim(),
                englishName = english.Trim(),
                nativeName = native.Trim(),
                direction,
                fallbackCulture = string.IsNullOrWhiteSpace(fallback) ? null : fallback.Trim(),
                flag = string.IsNullOrWhiteSpace(flag) ? null : flag.Trim(),
                enabled,
                isDefault = makeDefault,
                sortOrder = languages.Length + 1
            }));
            await DisplayAlertAsync("إدارة اللغات", result?.ToString() ?? "تعذر حفظ اللغة.", "حسناً");
            _selectedCulture = culture.Trim();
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
                var newEnglish = await DisplayPromptAsync(MobileStrings.T("تعديل اللغة"), MobileStrings.T("الاسم الإنجليزي"), initialValue: englishName);
                if (newEnglish is null) return;
                var newNative = await DisplayPromptAsync(MobileStrings.T("تعديل اللغة"), MobileStrings.T("الاسم المحلي"), initialValue: nativeName);
                if (newNative is null) return;
                var newDirection = await DisplayActionSheetAsync(MobileStrings.T("اتجاه الكتابة"), "إلغاء", null, "LTR", "RTL");
                if (newDirection is not ("LTR" or "RTL")) newDirection = direction;
                var newFallback = await DisplayPromptAsync(MobileStrings.T("تعديل اللغة"), MobileStrings.T("اللغة الاحتياطية (اتركه فارغًا للإلغاء)"), initialValue: fallback ?? "");
                if (newFallback is null) return;
                var newFlag = await DisplayPromptAsync(MobileStrings.T("تعديل اللغة"), MobileStrings.T("العلم"), initialValue: flag ?? "");
                if (newFlag is null) return;
                var enableChoice = await DisplayActionSheetAsync(MobileStrings.T("حالة اللغة"), "إلغاء", null, "مفعّلة", "متوقفة");
                if (enableChoice is not ("مفعّلة" or "متوقفة")) return;
                var defaultChoice = await DisplayAlertAsync(MobileStrings.T("اللغة الافتراضية"), MobileStrings.T("هل تجعل هذه اللغة الافتراضية؟"), "نعم", "لا");
                var updated = await Task.Run(() => _api.SavePlatformLanguageAsync(_token, new
                {
                    culture = code,
                    englishName = newEnglish.Trim(),
                    nativeName = newNative.Trim(),
                    direction = newDirection,
                    fallbackCulture = string.IsNullOrWhiteSpace(newFallback) ? null : newFallback.Trim(),
                    flag = string.IsNullOrWhiteSpace(newFlag) ? null : newFlag.Trim(),
                    enabled = enableChoice == "مفعّلة",
                    isDefault = defaultChoice,
                    sortOrder = sort
                }));
                await DisplayAlertAsync("إدارة اللغات", updated?.ToString() ?? "تعذر تحديث اللغة.", "حسناً");
                await RenderAsync();
            }, card);
        }

        AddSection("تحرير الترجمات");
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
                var card = AddCard(key,
                    string.IsNullOrWhiteSpace(value) ? "لا توجد ترجمة محفوظة أو مورد مطابق." : value,
                    $"{category} • {sourceGroup} • لغات مكتملة: {languageCount} • {(isInvalid ? "غير صالحة" : isMissing ? "ناقصة" : "متاحة")}");
                AddButton("تعديل الترجمة", async () =>
                {
                    if (string.IsNullOrWhiteSpace(_selectedCulture))
                    {
                        await DisplayAlertAsync(MobileStrings.T("الترجمة"), MobileStrings.T("اختر اللغة أولاً."), "حسناً");
                        return;
                    }
                    var newValue = await DisplayPromptAsync("تعديل الترجمة", $"المفتاح: {key}", initialValue: value, maxLength: 4000);
                    if (newValue is null) return;
                    var saved = await Task.Run(() => _api.SavePlatformTranslationAsync(_token, new
                    {
                        key,
                        category,
                        sourceGroup,
                        description,
                        culture = _selectedCulture,
                        value = newValue
                    }));
                    await DisplayAlertAsync("الترجمة", saved?.ToString() ?? "تعذر حفظ الترجمة.", "حسناً");
                    await RenderAsync();
                }, card);
            }
            if (!translations.EnumerateArray().Any()) AddText("لا توجد مفاتيح مطابقة للفلاتر الحالية.");
        }

        AddSection("الاستيراد والتصدير");
        AddButton("تنزيل قالب Excel", async () =>
        {
            var file = await Task.Run(() => _api.DownloadTranslationFileAsync(_token, true));
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("الترجمة"), MobileStrings.T("تعذر تنزيل قالب Excel."), "حسناً");
                return;
            }
            await ShareFileAsync(file.Bytes, "translations-template.xlsx");
        });
        AddButton("تصدير الترجمات CSV", async () =>
        {
            var file = await Task.Run(() => _api.DownloadTranslationFileAsync(_token, false));
            if (file is null || file.Bytes.Length == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("الترجمة"), MobileStrings.T("تعذر تصدير الترجمات."), "حسناً");
                return;
            }
            await ShareFileAsync(file.Bytes, "translations.csv");
        });
        AddButton("معاينة استيراد Excel", async () =>
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "اختر ملف Excel للترجمات" });
            if (picked is null) return;
            if (!string.Equals(Path.GetExtension(picked.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            {
                await DisplayAlertAsync(MobileStrings.T("الترجمة"), MobileStrings.T("اختر ملف XLSX فقط."), "حسناً");
                return;
            }
            await using var input = await picked.OpenReadAsync();
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await input.ReadAsync(buffer)) > 0)
            {
                if (memory.Length + read > 5L * 1024 * 1024)
                {
                    await DisplayAlertAsync(MobileStrings.T("الترجمة"), MobileStrings.T("حجم ملف Excel يجب ألا يتجاوز 5 ميجابايت."), "حسناً");
                    return;
                }
                await memory.WriteAsync(buffer.AsMemory(0, read));
            }
            var bytes = memory.ToArray();
            var preview = await Task.Run(() => _api.PreviewTranslationWorkbookAsync(_token, picked.FileName, bytes));
            if (preview is null) throw new UnauthorizedAccessException();
            var total = preview.Value.TryGetProperty("totalRows", out var tr) ? tr.ToString() : "0";
            var create = preview.Value.TryGetProperty("createCount", out var cr) ? cr.ToString() : "0";
            var update = preview.Value.TryGetProperty("updateCount", out var up) ? up.ToString() : "0";
            var unchanged = preview.Value.TryGetProperty("unchangedCount", out var un) ? un.ToString() : "0";
            var skipped = preview.Value.TryGetProperty("skippedCount", out var sk) ? sk.ToString() : "0";
            var invalid = preview.Value.TryGetProperty("invalidCount", out var iv) ? iv.ToString() : "0";
            var hash = preview.Value.TryGetProperty("sha256", out var sh) ? sh.GetString() : null;
            var summary = $"الصفوف: {total}\nجديد: {create} • تحديث: {update}\nبدون تغيير: {unchanged} • متخطى: {skipped}\nغير صالح: {invalid}";
            var confirm = await DisplayAlertAsync("معاينة الاستيراد",
                summary + "\n\nلن يتم حفظ أي شيء قبل التأكيد. هل تريد الاستيراد؟", "تأكيد الاستيراد", "إلغاء");
            if (!confirm) return;
            if (string.IsNullOrWhiteSpace(hash))
            {
                await DisplayAlertAsync(MobileStrings.T("الترجمة"), MobileStrings.T("لم يرجع الخادم بصمة الملف المطلوبة للتأكيد."), "حسناً");
                return;
            }
            if (int.TryParse(invalid, out var invalidCount) && invalidCount > 0)
            {
                await DisplayAlertAsync(MobileStrings.T("الترجمة"), MobileStrings.T("الملف يحتوي على صفوف غير صالحة؛ أصلحها ثم أعد المعاينة."), "حسناً");
                return;
            }
            var imported = await Task.Run(() => _api.ConfirmTranslationWorkbookImportAsync(_token, picked.FileName, bytes, hash));
            if (imported is null) throw new UnauthorizedAccessException();
            await DisplayAlertAsync("استيراد الترجمات", imported.Value.ToString(), "حسناً");
            await RenderAsync();
        });
        AddButton("فحص ملفات المشروع لاكتشاف مفاتيح جديدة", async () =>
        {
            if (!await DisplayAlertAsync("فحص مفاتيح الترجمة",
                "سيقوم الخادم بفحص ملفات المشروع وإضافة المفاتيح المكتشفة إلى كتالوج الترجمة. متابعة؟", "بدء الفحص", "إلغاء"))
                return;
            var result = await Task.Run(() => _api.ScanPlatformTranslationsAsync(_token));
            await DisplayAlertAsync("فحص الترجمة", result?.ToString() ?? "تعذر إتمام الفحص.", "حسناً");
            await RenderAsync();
        });
    }

    // ---------------- layout helpers ----------------
    private void AddSection(string text)
    {
        Sections.Children.Add(new Label
        {
            Text = text,
            FontSize = 16,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#12433C"),
            Margin = new Thickness(1, 8, 1, 0)
        });
    }

    private void AddText(string text)
    {
        Sections.Children.Add(new Label
        {
            Text = text,
            FontSize = 12,
            TextColor = Color.FromArgb("#66756D"),
            LineBreakMode = LineBreakMode.WordWrap
        });
    }

    private Border AddCard(string title, string body, string? meta = null)
    {
        var stack = new VerticalStackLayout { Spacing = 6 };
        stack.Children.Add(new Label
        {
            Text = title,
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#12433C"),
            LineBreakMode = LineBreakMode.WordWrap
        });
        if (!string.IsNullOrWhiteSpace(body))
            stack.Children.Add(new Label
            {
                Text = body,
                FontSize = 12,
                TextColor = Color.FromArgb("#344740"),
                LineBreakMode = LineBreakMode.WordWrap
            });
        if (!string.IsNullOrWhiteSpace(meta))
            stack.Children.Add(new Label
            {
                Text = meta,
                FontSize = 11,
                TextColor = Color.FromArgb("#71808A"),
                LineBreakMode = LineBreakMode.WordWrap
            });
        var card = new Border
        {
            BackgroundColor = Colors.White,
            Stroke = Color.FromArgb("#E3EBE7"),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 16 },
            Padding = new Thickness(14),
            Content = stack
        };
        Sections.Children.Add(card);
        return card;
    }

    private Button AddButton(string text, Func<Task> action, Border? parent = null)
    {
        var button = new Button
        {
            Text = text,
            BackgroundColor = Color.FromArgb("#176B5B"),
            TextColor = Colors.White,
            CornerRadius = 12,
            HeightRequest = 42,
            FontSize = 12,
            Padding = new Thickness(12, 8),
            Margin = new Thickness(0, 2, 0, 2)
        };
        button.Clicked += async (_, _) =>
        {
            button.IsEnabled = false;
            try { await action(); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Language action failed: {ex}");
                await DisplayAlertAsync(MobileStrings.T("اللغات"), MobileStrings.T("تعذر تنفيذ العملية. راجع السجلات وحاول مرة أخرى."), "حسناً");
            }
            finally { button.IsEnabled = true; }
        };
        if (parent?.Content is VerticalStackLayout stack) stack.Children.Add(button);
        else Sections.Children.Add(button);
        return button;
    }

    private static async Task ShareFileAsync(byte[] bytes, string suggestedName)
    {
        var safeName = string.Concat(suggestedName.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_'));
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "translations.xlsx";
        var path = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N") + "-" + safeName);
        await File.WriteAllBytesAsync(path, bytes);
        await Share.Default.RequestAsync(new ShareFileRequest("BuildingManagement translations", new ShareFile(path)));
    }
}
