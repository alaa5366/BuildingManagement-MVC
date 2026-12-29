using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class BuildingManagementPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;

    public BuildingManagementPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<BuildingRow> Rows { get; } = new();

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
            var canManage = string.Equals(_profile.Role, "admin", StringComparison.OrdinalIgnoreCase)
                && _profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase);
            AddFloorButton.IsVisible = canManage;

            var building = await Task.Run(() => _api.GetBuildingManagementAsync(_token));
            Rows.Clear();
            if (building is null)
            {
                SummaryLabel.Text = "بيانات العمارة غير متاحة.";
                return;
            }
            BuildingLabel.Text = building.BuildingName;
            var activeApartments = building.Apartments.Where(item => !item.IsDeleted).ToList();
            var activeFloors = building.Floors.Where(item => !item.IsDeleted).ToList();
            var active = activeApartments.Count(apartment => !apartment.IsClosed && !apartment.IsDisabled);
            var inactive = activeApartments.Count(apartment => apartment.IsClosed || apartment.IsDisabled);
            var deleted = building.Apartments.Count(item => item.IsDeleted) + building.Floors.Count(item => item.IsDeleted);
            SummaryLabel.Text =
                $"{building.BuildingNumber} • {activeApartments.Count} شقة • {activeFloors.Count} دور • نشطة: {active} • مغلقة/معطلة: {inactive}"
                + (deleted > 0 ? $" • محذوفة: {deleted}" : "")
                + (canManage ? "" : " • عرض فقط");

            foreach (var floor in building.Floors
                .OrderBy(item => item.IsDeleted)
                .ThenBy(item => item.Order))
            {
                Rows.Add(BuildingRow.ForFloor(floor, canManage));
                foreach (var apartment in building.Apartments
                    .Where(item => item.FloorId == floor.Id)
                    .OrderBy(item => item.IsDeleted)
                    .ThenBy(item => item.Number))
                    Rows.Add(BuildingRow.ForApartment(apartment, canManage));
            }
            if (Rows.Count == 0) EmptyLabel.Text = "لا توجد شقق في هذه العمارة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Building management load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات العمارة.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnQuickQrClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var minutesText = await DisplayPromptAsync(MobileStrings.T("QR دخول سريع"), MobileStrings.T("مدة الصلاحية بالدقائق (1 إلى 60)"), initialValue: "10", keyboard: Keyboard.Numeric);
        if (!int.TryParse(minutesText, out var minutes) || minutes is < 1 or > 60) return;
        var oneTime = await DisplayAlertAsync(MobileStrings.T("عدد مرات الاستخدام"), MobileStrings.T("هل يكون الرمز لمرة واحدة فقط؟"), MobileStrings.T("مرة واحدة"), MobileStrings.T("متعدد الاستخدام"));
        var maxUses = 1;
        if (!oneTime)
        {
            var usesText = await DisplayPromptAsync(MobileStrings.T("عدد مرات الاستخدام"), MobileStrings.T("أدخل العدد من 1 إلى 100"), initialValue: "5", keyboard: Keyboard.Numeric);
            if (!int.TryParse(usesText, out maxUses) || maxUses is < 1 or > 100) return;
        }
        try
        {
            var result = await _api.GenerateApartmentQuickQrAsync(_token, row.Apartment.Id, new MobileQuickQrRequest(minutes, oneTime, maxUses));
            if (result is null) throw new InvalidOperationException("QR generation failed.");
            await ShowQrAsync(MobileStrings.T("QR دخول سريع"), result.Url, result.QrBase64, null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Quick QR failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("QR دخول سريع"), MobileStrings.T("تعذر إنشاء رمز الدخول. تحقق من صلاحية الشقة وإعدادات رابط الموقع."), "حسناً");
        }
    }

    private async void OnRecoveryQrClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        if (!await DisplayAlertAsync(MobileStrings.T("استعادة دخول الساكن"), MobileStrings.T("سيتم إنشاء QR لمرة واحدة صالح لمدة 5 دقائق بعد التحقق من رقم الهاتف. هل تريد المتابعة؟"), MobileStrings.T("إنشاء"), "إلغاء")) return;
        try
        {
            var result = await _api.IssueApartmentRecoveryQrAsync(_token, row.Apartment.Id);
            if (result is null) throw new InvalidOperationException("Recovery QR failed.");
            await ShowQrAsync(MobileStrings.T("QR استعادة PIN"), result.QuickUrl, result.QrBase64, result.WhatsAppLink);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Recovery QR failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("استعادة دخول الساكن"), MobileStrings.T("تعذر إصدار QR. راجع رقم هاتف الشقة وتطابقه مع حساب الساكن الأساسي وعدم تكراره."), "حسناً");
        }
    }

    private async void OnCancelRecoveryQrClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        if (!await DisplayAlertAsync(MobileStrings.T("إلغاء QR الاستعادة"), MobileStrings.T("هل تريد إلغاء رمز الاستعادة النشط لهذه الشقة؟"), MobileStrings.T("إلغاء الرمز"), MobileStrings.T("رجوع"))) return;
        try
        {
            var result = await _api.CancelApartmentRecoveryQrAsync(_token, row.Apartment.Id);
            var revoked = result.HasValue && result.Value.TryGetProperty("revoked", out var value) && value.ValueKind == System.Text.Json.JsonValueKind.True;
            await DisplayAlertAsync(MobileStrings.T("إلغاء QR الاستعادة"), revoked ? MobileStrings.T("تم إلغاء الرمز النشط.") : MobileStrings.T("لا يوجد رمز استعادة نشط."), "حسناً");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Cancel recovery QR failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إلغاء QR الاستعادة"), MobileStrings.T("تعذر إلغاء الرمز."), "حسناً");
        }
    }

    private async void OnWelcomeClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var hoursText = await DisplayPromptAsync(MobileStrings.T("رسالة ترحيب"), MobileStrings.T("مدة صلاحية الروابط بالساعات (1 إلى 72)"), initialValue: "24", keyboard: Keyboard.Numeric);
        if (!int.TryParse(hoursText, out var hours) || hours is < 1 or > 72) return;
        try
        {
            var result = await _api.GenerateApartmentWelcomeAsync(_token, row.Apartment.Id, new MobileApartmentWelcomeRequest(hours));
            if (result is null) throw new InvalidOperationException("Welcome generation failed.");
            await DisplayAlertAsync("رسالة الترحيب", result.MessageText, "حسناً");
            if (await DisplayAlertAsync(MobileStrings.T("إرسال رسالة الترحيب"), MobileStrings.T("تم تجهيز مسودة الرسالة. هل تريد فتح WhatsApp لمراجعتها وإرسالها؟"), MobileStrings.T("فتح WhatsApp"), MobileStrings.T("لاحقاً")))
                await Launcher.Default.OpenAsync(new Uri(result.WhatsAppLink));
            await ShowQrAsync(MobileStrings.T("QR الترحيب"), result.QuickUrl, result.QrBase64, null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Welcome message failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("رسالة ترحيب"), MobileStrings.T("تعذر إنشاء رسالة الترحيب."), "حسناً");
        }
    }

    private async Task ShowQrAsync(string title, string url, string qrBase64, string? shareUrl)
    {
        var bytes = Convert.FromBase64String(qrBase64);
        var image = new Image { Source = ImageSource.FromStream(() => new MemoryStream(bytes)), Aspect = Aspect.AspectFit, HeightRequest = 260 };
        var link = new Label { Text = url, FontSize = 11, LineBreakMode = LineBreakMode.CharacterWrap, TextColor = Color.FromArgb("#344740") };
        var copy = new Button { Text = MobileStrings.T("نسخ الرابط"), BackgroundColor = Color.FromArgb("#176B5B"), TextColor = Colors.White };
        var share = new Button { Text = MobileStrings.T("مشاركة عبر WhatsApp"), BackgroundColor = Color.FromArgb("#E7F4ED"), TextColor = Color.FromArgb("#176B5B"), IsVisible = !string.IsNullOrWhiteSpace(shareUrl) };
        var close = new Button { Text = MobileStrings.T("إغلاق"), BackgroundColor = Color.FromArgb("#E8ECEA"), TextColor = Color.FromArgb("#344740") };
        var modal = new ContentPage { Title = title, FlowDirection = MobileLocalization.Direction, Content = new ScrollView { Content = new VerticalStackLayout { Padding = 20, Spacing = 12, Children = { new Label { Text = title, FontSize = 20, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center }, image, link, copy, share, close } } } };
        copy.Clicked += async (_, _) => { await Clipboard.Default.SetTextAsync(url); await DisplayAlertAsync(title, MobileStrings.T("تم نسخ الرابط."), "حسناً"); };
        share.Clicked += async (_, _) => { if (!string.IsNullOrWhiteSpace(shareUrl)) await Launcher.Default.OpenAsync(new Uri(shareUrl)); };
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();
        await Navigation.PushModalAsync(modal);
    }
    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnAddFloorClicked(object? sender, EventArgs e)
    {
        var label = await DisplayPromptAsync(MobileStrings.T("إضافة دور"), MobileStrings.T("اسم أو وصف الدور"));
        if (string.IsNullOrWhiteSpace(label)) return;
        try
        {
            var result = await Task.Run(() => _api.CreateAdminFloorAsync(_token,
                new MobileSuperAdminFloorCreateRequest(label.Trim())));
            if (result is null) await DisplayAlertAsync(MobileStrings.T("إضافة دور"), MobileStrings.T("تعذر إضافة الدور."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Add floor failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إضافة دور"), MobileStrings.T("تعذر إضافة الدور."), "حسناً");
        }
    }

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var apartment = row.Apartment;
        var owner = await DisplayPromptAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("اسم المالك أو المسؤول"), initialValue: apartment.Owner);
        if (string.IsNullOrWhiteSpace(owner)) return;
        var label = await DisplayPromptAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("وصف الشقة (اختياري)"), initialValue: apartment.Label);
        var feeText = await DisplayPromptAsync(MobileStrings.T("الرسوم الشهرية"), MobileStrings.T("المبلغ"),
            initialValue: apartment.MonthlyFee.ToString(CultureInfo.InvariantCulture));
        if (!decimal.TryParse(feeText, NumberStyles.Number, CultureInfo.InvariantCulture, out var fee) || fee < 0)
        {
            await DisplayAlertAsync(MobileStrings.T("الرسوم الشهرية"), MobileStrings.T("أدخل مبلغاً صحيحاً غير سالب."), "حسناً");
            return;
        }
        var notes = await DisplayPromptAsync(MobileStrings.T("ملاحظات الشقة"), MobileStrings.T("ملاحظات (اختياري)"), initialValue: apartment.Notes);
        var email = await DisplayPromptAsync(MobileStrings.T("البريد الإلكتروني"), MobileStrings.T("بريد المالك أو المسؤول (اختياري)"), initialValue: apartment.Email);
        try
        {
            var updated = await Task.Run(() => _api.UpdateApartmentDetailsAsync(_token, apartment.Id,
                new MobileApartmentUpdateRequest(owner.Trim(), label ?? "", fee, notes, email)));
            if (updated is null) await DisplayAlertAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update apartment failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تعديل الشقة"), MobileStrings.T("تعذر حفظ التعديلات."), "حسناً");
        }
    }

    private async void OnToggleClosedClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var apartment = row.Apartment;
        var closing = !apartment.IsClosed;
        string? reason = null;
        if (closing)
        {
            reason = await DisplayPromptAsync(MobileStrings.T("إغلاق الشقة"), MobileStrings.T("سبب الإغلاق (اختياري)"));
            if (reason is null) return;
        }
        try
        {
            await Task.Run(() => _api.SetApartmentStatusAsync(_token, apartment.Id, closing ? "close" : "open", reason));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Apartment status failed: {ex}");
        }
    }

    private async void OnToggleDisabledClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row } || row.Apartment is null) return;
        var apartment = row.Apartment;
        var disabling = !apartment.IsDisabled;
        var reason = await DisplayPromptAsync(disabling ? "تعطيل الحساب" : "إعادة التفعيل", "السبب (اختياري)");
        if (reason is null) return;
        try
        {
            await Task.Run(() => _api.SetApartmentStatusAsync(_token, apartment.Id, disabling ? "disable" : "enable", reason));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Apartment disabled toggle failed: {ex}");
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row }) return;
        var isFloor = row.Floor is not null;
        var name = isFloor ? row.Floor!.Label : "شقة " + row.Apartment!.Number;
        if (!await DisplayAlertAsync("مسح",
            $"مسح {(isFloor ? "الدور" : "الشقة")} «{name}»؟ يمكن استرجاعها لاحقاً، وسيتم إلغاء دخول سكانها.",
            "مسح", "إلغاء")) return;
        try
        {
            if (isFloor) await Task.Run(() => _api.DeleteAdminFloorAsync(_token, row.Floor!.Id));
            else await Task.Run(() => _api.DeleteAdminApartmentAsync(_token, row.Apartment!.Id));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("مسح"), MobileStrings.T("تعذر المسح. حاول مرة أخرى."), "حسناً");
        }
    }

    private async void OnRestoreClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: BuildingRow row }) return;
        var isFloor = row.Floor is not null;
        try
        {
            if (isFloor) await Task.Run(() => _api.RestoreAdminFloorAsync(_token, row.Floor!.Id));
            else await Task.Run(() => _api.RestoreAdminApartmentAsync(_token, row.Apartment!.Id));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Restore failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("استرجاع"), MobileStrings.T("تعذر الاسترجاع. حاول مرة أخرى."), "حسناً");
        }
    }
}

/// <summary>One floor or apartment line of the managed building.</summary>
public sealed class BuildingRow
{
    public MobileFloorManagementDto? Floor { get; private init; }
    public MobileApartmentManagementDto? Apartment { get; private init; }
    public string Title { get; private init; } = "";
    public string Details { get; private init; } = "";
    public string DisabledReason { get; private init; } = "";
    public string State { get; private init; } = "";
    public string StateColor { get; private init; } = "#067647";
    public string ToggleClosedText { get; private init; } = "";
    public string ToggleDisabledText { get; private init; } = "";
    public Color TitleColor { get; private init; } = Color.FromArgb("#12433C");
    public bool CanEdit { get; private init; }
    public bool CanManageAccess { get; private init; }
    public bool CanToggleClosed { get; private init; }
    public bool CanToggleDisabled { get; private init; }
    public bool CanDelete { get; private init; }
    public bool CanRestore { get; private init; }
    public bool HasState => !string.IsNullOrWhiteSpace(State);
    public bool HasDetails => !string.IsNullOrWhiteSpace(Details);
    public bool HasDisabledReason => !string.IsNullOrWhiteSpace(DisabledReason);
    public bool HasActions => CanEdit || CanToggleClosed || CanToggleDisabled || CanDelete || CanRestore;

    public static BuildingRow ForFloor(MobileFloorManagementDto floor, bool canManage) => new()
    {
        Floor = floor,
        Title = "🏢 " + floor.Label,
        Details = $"الدور رقم {floor.Order + 1} • {floor.ApartmentCount} شقة",
        State = floor.IsDeleted ? "محذوف" : "",
        StateColor = "#B42318",
        TitleColor = floor.IsDeleted ? Color.FromArgb("#B42318") : Color.FromArgb("#176B5B"),
        CanDelete = canManage && !floor.IsDeleted,
        CanRestore = canManage && floor.IsDeleted
    };

    public static BuildingRow ForApartment(MobileApartmentManagementDto apartment, bool canManage)
    {
        var state = apartment.IsDeleted ? "محذوفة"
            : apartment.IsDisabled ? "معطلة"
            : apartment.IsClosed ? "مغلقة" : "نشطة";
        return new BuildingRow
        {
            Apartment = apartment,
            Title = "شقة " + apartment.Number + (string.IsNullOrWhiteSpace(apartment.Label) ? "" : " — " + apartment.Label),
            Details = $"{(string.IsNullOrWhiteSpace(apartment.FloorLabel) ? "بدون دور" : apartment.FloorLabel)} • {(string.IsNullOrWhiteSpace(apartment.Owner) ? "لا مالك" : apartment.Owner)} • {(string.IsNullOrWhiteSpace(apartment.Phone) ? "لا هاتف" : apartment.Phone)} • رسوم: {apartment.MonthlyFee.ToString("N2", CultureInfo.InvariantCulture)}",
            DisabledReason = apartment.DisabledReason,
            State = state,
            StateColor = apartment.IsDeleted ? "#71808A" : apartment.IsDisabled ? "#B42318" : apartment.IsClosed ? "#B54708" : "#067647",
            TitleColor = apartment.IsDeleted ? Color.FromArgb("#71808A") : Color.FromArgb("#12433C"),
            ToggleClosedText = apartment.IsClosed ? "فتح الشقة" : "إغلاق الشقة",
            ToggleDisabledText = apartment.IsDisabled ? "إعادة تفعيل" : "تعطيل الحساب",
            CanEdit = canManage && !apartment.IsDeleted,
            CanManageAccess = canManage && !apartment.IsDeleted && !apartment.IsClosed && !apartment.IsDisabled,
            CanToggleClosed = canManage && !apartment.IsDeleted,
            CanToggleDisabled = canManage && !apartment.IsDeleted,
            CanDelete = canManage && !apartment.IsDeleted,
            CanRestore = canManage && apartment.IsDeleted
        };
    }
}
