using System.Globalization;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;
using Microsoft.Maui.Controls.Shapes;
using Path = System.IO.Path;

namespace BuildingManagement.Mobile.Pages;

public partial class BackupsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;

    public BackupsPage(MobileApiClient api)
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
            Sections.Children.Clear();
            if (!string.Equals(_profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                SummaryLabel.Text = "إدارة النسخ الاحتياطي متاحة لمسؤول المنصة فقط.";
                return;
            }

            SummaryLabel.Text = "إدارة نسخ البيانات والاستعادة";
            var permissions = _profile.Permissions;
            var canCreate = permissions.Contains("backup.create", StringComparer.OrdinalIgnoreCase);
            var canRestore = permissions.Contains("backup.restore", StringComparer.OrdinalIgnoreCase);
            var inventory = await Task.Run(() => _api.GetBackupInventoryAsync(_token));
            if (inventory is null)
            {
                SummaryLabel.Text = "تعذر تحميل بيانات النسخ الاحتياطي.";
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
                AddSection($"مجموعات البيانات المتاحة: {collections.Count}");
                AddButton("إنشاء نسخة احتياطية كاملة ومشاركتها", async () =>
                {
                    var confirmed = await DisplayAlertAsync("إنشاء نسخة احتياطية",
                        "سيتم إنشاء ملف ZIP يحتوي على كل مجموعات البيانات المتاحة. هل تريد المتابعة؟", "إنشاء", "إلغاء");
                    if (!confirmed) return;
                    var backup = await Task.Run(() => _api.CreateFullBackupAsync(_token, collections));
                    if (backup is null || backup.Bytes.Length == 0)
                        throw new InvalidOperationException("لم يتم إنشاء ملف النسخة الاحتياطية.");
                    await ShareBackupAsync(backup.Bytes, "building-management-backup.zip");
                    await DisplayAlertAsync(MobileStrings.T("النسخ الاحتياطي"), MobileStrings.T("تم إنشاء الملف وتجهيزه للمشاركة."), "حسناً");
                });

                if (inventory.Value.TryGetProperty("schedule", out var schedule) && schedule.ValueKind == JsonValueKind.Object)
                    AddScheduleSection(schedule, collections);
            }

            if (canRestore) AddRestoreSection();
            await AddSavedFilesAsync(inventory.Value, permissions);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Backups load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات النسخ الاحتياطي.";
        }
    }

    private void AddScheduleSection(JsonElement schedule, List<string> collections)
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

        var card = AddCard("النسخ الاحتياطي التلقائي",
            $"الحالة: {(enabled ? "مفعّل" : "متوقف")}\nالتكرار: {frequency}\nالساعة UTC: {hour:00}:00\nالاحتفاظ: {retention} نسخة\nمجموعات البيانات: {currentCollections.Count}");
        AddButton("تعديل الجدولة", async () =>
        {
            var enabledChoice = await DisplayActionSheetAsync(MobileStrings.T("حالة الجدولة"), "إلغاء", null, "مفعّل", "متوقف");
            if (enabledChoice is not ("مفعّل" or "متوقف")) return;
            var frequencyChoice = await DisplayActionSheetAsync(MobileStrings.T("تكرار النسخ"), "إلغاء", null, "يومي", "أسبوعي", "شهري");
            if (frequencyChoice is not ("يومي" or "أسبوعي" or "شهري")) return;
            var frequencyValueText = frequencyChoice switch { "أسبوعي" => "weekly", "شهري" => "monthly", _ => "daily" };
            var hourText = await DisplayPromptAsync(MobileStrings.T("ساعة النسخ"), MobileStrings.T("أدخل الساعة بتوقيت UTC من 0 إلى 23."), "حفظ", "إلغاء",
                initialValue: hour.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
            if (!int.TryParse(hourText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var newHour) || newHour is < 0 or > 23) return;
            var retentionText = await DisplayPromptAsync(MobileStrings.T("الاحتفاظ بالنسخ"), MobileStrings.T("عدد النسخ المطلوب الاحتفاظ بها (1 إلى 30)."), "حفظ", "إلغاء",
                initialValue: retention.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
            if (!int.TryParse(retentionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var newRetention) || newRetention is < 1 or > 30) return;

            var newDayOfWeek = dayOfWeek;
            var newDayOfMonth = dayOfMonth;
            if (frequencyValueText == "weekly")
            {
                var dayText = await DisplayPromptAsync(MobileStrings.T("يوم الأسبوع"), MobileStrings.T("أدخل رقم اليوم: الأحد 0 إلى السبت 6."), "حفظ", "إلغاء",
                    initialValue: (dayOfWeek ?? 0).ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
                if (!int.TryParse(dayText, out var parsedDay) || parsedDay is < 0 or > 6) return;
                newDayOfWeek = parsedDay;
            }
            if (frequencyValueText == "monthly")
            {
                var dayText = await DisplayPromptAsync(MobileStrings.T("يوم الشهر"), MobileStrings.T("أدخل يوم الشهر من 1 إلى 31."), "حفظ", "إلغاء",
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
            await Task.Run(() => _api.SaveBackupScheduleAsync(_token, payload));
            await DisplayAlertAsync(MobileStrings.T("النسخ الاحتياطي"), MobileStrings.T("تم حفظ إعدادات الجدولة."), "حسناً");
            await LoadAsync();
        }, card);

        AddButton("تشغيل النسخ المجدول الآن", async () =>
        {
            var confirmed = await DisplayAlertAsync("تشغيل نسخة احتياطية",
                "سيبدأ إنشاء نسخة باستخدام مجموعات البيانات المحفوظة في إعدادات الجدولة. متابعة؟", "تشغيل", "إلغاء");
            if (!confirmed) return;
            await Task.Run(() => _api.RunScheduledBackupNowAsync(_token));
            await DisplayAlertAsync(MobileStrings.T("النسخ الاحتياطي"), MobileStrings.T("تم إرسال طلب تشغيل النسخة المجدولة."), "حسناً");
            await LoadAsync();
        }, card);
    }

    private void AddRestoreSection()
    {
        AddSection("استعادة نسخة احتياطية");
        AddText("اختر ملف ZIP لمعاينته أولاً. لن يتم تعديل البيانات قبل اختيار المجموعات وتأكيد الاستعادة.");
        AddButton("اختيار ملف ومعاينة محتوياته", async () =>
        {
            var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "اختر نسخة ZIP الاحتياطية" });
            if (picked is null) return;
            if (!string.Equals(Path.GetExtension(picked.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                await DisplayAlertAsync(MobileStrings.T("الاستعادة"), MobileStrings.T("يجب اختيار ملف ZIP."), "حسناً");
                return;
            }
            await using var source = await picked.OpenReadAsync();
            using var memory = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                if (memory.Length + read > 100L * 1024 * 1024)
                {
                    await DisplayAlertAsync(MobileStrings.T("الاستعادة"), MobileStrings.T("حجم ملف النسخة يجب ألا يتجاوز 100 ميجابايت."), "حسناً");
                    return;
                }
                await memory.WriteAsync(buffer.AsMemory(0, read));
            }
            var bytes = memory.ToArray();
            var preview = await Task.Run(() => _api.PreviewBackupRestoreAsync(_token, picked.FileName, bytes));
            if (preview is null) throw new UnauthorizedAccessException();
            if (!preview.Value.TryGetProperty("restoreSessionId", out var sessionValue) ||
                string.IsNullOrWhiteSpace(sessionValue.GetString()))
            {
                await DisplayAlertAsync(MobileStrings.T("الاستعادة"), MobileStrings.T("لم يرجع الخادم جلسة معاينة صالحة."), "حسناً");
                return;
            }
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
                                new Label
                                {
                                    Text = $"{label} ({collectionName}) — {count} سجل",
                                    VerticalOptions = LayoutOptions.Center,
                                    FontSize = 13,
                                    TextColor = Color.FromArgb("#344740")
                                }
                            }
                        });
                    }
                }
            }
            if (selected.Count == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("الاستعادة"), MobileStrings.T("ملف النسخة لا يحتوي على مجموعات بيانات قابلة للاستعادة."), "حسناً");
                return;
            }
            AddButton("تنفيذ الاستعادة للمجموعات المحددة", async () =>
            {
                var chosen = selected.Where(x => x.Check.IsChecked).Select(x => x.Name).ToList();
                if (chosen.Count == 0)
                {
                    await DisplayAlertAsync(MobileStrings.T("استعادة النسخة"), MobileStrings.T("حدد مجموعة بيانات واحدة على الأقل."), "حسناً");
                    return;
                }
                var mode = await DisplayActionSheetAsync(MobileStrings.T("طريقة الاستعادة"), "إلغاء", null,
                    "دمج مع البيانات الحالية دون استبدال", "استبدال البيانات الموجودة");
                if (mode is not ("دمج مع البيانات الحالية دون استبدال" or "استبدال البيانات الموجودة")) return;
                var overwrite = mode == "استبدال البيانات الموجودة";
                var confirmed = overwrite
                    ? await DisplayAlertAsync("تأكيد الاستبدال",
                        "تحذير: قد يؤدي الاستبدال إلى تغيير بيانات موجودة. هل راجعت المجموعات المحددة وتريد الاستمرار؟",
                        "نعم، استبدال", "إلغاء")
                    : await DisplayAlertAsync("تأكيد الاستعادة",
                        $"سيتم استعادة {chosen.Count} مجموعة دون طلب استبدال البيانات الموجودة. هل تريد المتابعة؟",
                        "تنفيذ الاستعادة", "إلغاء");
                if (!confirmed) return;

                var result = await Task.Run(() => _api.ExecuteBackupRestoreAsync(_token, sessionId, chosen, overwrite));
                if (result is null) throw new UnauthorizedAccessException();
                await DisplayAlertAsync("نتيجة الاستعادة", result.Value.ToString(), "حسناً");
                await LoadAsync();
            }, previewCard);
        });
    }

    private async Task AddSavedFilesAsync(JsonElement inventory, IReadOnlyList<string> permissions)
    {
        if (!inventory.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array) return;
        AddSection("النسخ المحفوظة على الخادم");
        var any = false;
        foreach (var file in files.EnumerateArray())
        {
            var fileName = file.TryGetProperty("fileName", out var fn) ? fn.GetString() : null;
            if (string.IsNullOrWhiteSpace(fileName)) continue;
            any = true;
            var size = file.TryGetProperty("fileSize", out var fs) ? fs.ToString() : "";
            var card = AddCard(fileName, $"الحجم: {size}");
            if (permissions.Contains("backup.download", StringComparer.OrdinalIgnoreCase))
                AddButton("تنزيل ومشاركة", async () =>
                {
                    var downloaded = await Task.Run(() => _api.DownloadBackupAsync(_token, fileName));
                    if (downloaded is null || downloaded.Bytes.Length == 0)
                    {
                        await DisplayAlertAsync(MobileStrings.T("النسخ الاحتياطي"), MobileStrings.T("ملف النسخة غير متاح."), "حسناً");
                        return;
                    }
                    await ShareBackupAsync(downloaded.Bytes, fileName);
                }, card);
            if (permissions.Contains("backup.delete", StringComparer.OrdinalIgnoreCase))
                AddButton("حذف النسخة", async () =>
                {
                    var confirmed = await DisplayAlertAsync("حذف نسخة احتياطية", $"هل تريد حذف {fileName}؟", "حذف", "إلغاء");
                    if (!confirmed) return;
                    if (!await Task.Run(() => _api.DeleteBackupAsync(_token, fileName)))
                    {
                        await DisplayAlertAsync(MobileStrings.T("النسخ الاحتياطي"), MobileStrings.T("تعذر حذف النسخة الاحتياطية."), "حسناً");
                        return;
                    }
                    await LoadAsync();
                }, card);
        }
        if (!any) AddText("لا توجد نسخ احتياطية محفوظة على الخادم.");
    }

    // ---------------- layout helpers ----------------
    private void AddSection(string text) => Sections.Children.Add(new Label
    {
        Text = text,
        FontSize = 16,
        FontAttributes = FontAttributes.Bold,
        TextColor = Color.FromArgb("#12433C"),
        Margin = new Thickness(1, 8, 1, 0)
    });

    private void AddText(string text) => Sections.Children.Add(new Label
    {
        Text = text,
        FontSize = 12,
        TextColor = Color.FromArgb("#66756D"),
        LineBreakMode = LineBreakMode.WordWrap
    });

    private Border AddCard(string title, string body)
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
                System.Diagnostics.Debug.WriteLine($"Backup action failed: {ex}");
                await DisplayAlertAsync(MobileStrings.T("النسخ الاحتياطي"), MobileStrings.T("تعذر تنفيذ العملية. راجع السجلات وحاول مرة أخرى."), "حسناً");
            }
            finally { button.IsEnabled = true; }
        };
        if (parent?.Content is VerticalStackLayout stack) stack.Children.Add(button);
        else Sections.Children.Add(button);
        return button;
    }

    private static async Task ShareBackupAsync(byte[] bytes, string suggestedName)
    {
        var safeName = string.Concat(suggestedName.Where(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_'));
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "backup.zip";
        var path = Path.Combine(FileSystem.CacheDirectory, Guid.NewGuid().ToString("N") + "-" + safeName);
        await File.WriteAllBytesAsync(path, bytes);
        await Share.Default.RequestAsync(new ShareFileRequest("BuildingManagement backup", new ShareFile(path)));
    }
}
