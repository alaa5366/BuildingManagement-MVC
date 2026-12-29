using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class CamerasPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private bool _canManageCameras;

    public CamerasPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<MediaRow> Rows { get; } = new();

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
            var isAdmin = string.Equals(_profile.Role, "admin", StringComparison.OrdinalIgnoreCase);
            var canManageDvr = isAdmin && _profile.Permissions.Contains("dvrs.manage", StringComparer.OrdinalIgnoreCase);
            _canManageCameras = isAdmin && _profile.Permissions.Contains("cameras.manage", StringComparer.OrdinalIgnoreCase);
            AddDvrButton.IsVisible = canManageDvr;
            Rows.Clear();
            if (!isAdmin)
            {
                SummaryLabel.Text = "هذه الصفحة لمسؤول المبنى فقط.";
                return;
            }

            var response = await Task.Run(() => _api.GetDvrDevicesAsync(_token));
            if (response is null)
            {
                SummaryLabel.Text = "تعذر تحميل بيانات الكاميرات.";
                return;
            }
            foreach (var device in response.Items)
            {
                Rows.Add(new MediaRow
                {
                    Kind = "dvr",
                    Id = device.Id,
                    Title = device.Name,
                    Details = $"{device.Brand} • {device.IpAddress}:{device.Port}",
                    Meta = $"{device.Cameras.Count(camera => camera.IsActive)} كاميرا نشطة من {device.Cameras.Count}",
                    State = device.IsActive ? "نشط" : "معطل",
                    StateColor = device.IsActive ? "#067647" : "#B42318",
                    CanEdit = canManageDvr,
                    CanToggle = canManageDvr,
                    CanAddCamera = _canManageCameras && device.IsActive,
                    CanDelete = canManageDvr,
                    ToggleText = device.IsActive ? "تعطيل الجهاز" : "تفعيل الجهاز"
                });
                foreach (var camera in device.Cameras)
                {
                    Rows.Add(new MediaRow
                    {
                        Kind = "camera",
                        Id = device.Id,
                        CameraId = camera.Id,
                        Title = $"CH {camera.Channel} — {camera.Name}",
                        Details = string.IsNullOrWhiteSpace(camera.RtspPath) ? "المسار الافتراضي للشركة" : camera.RtspPath,
                        State = camera.IsActive ? "نشطة" : "معطلة",
                        StateColor = camera.IsActive ? "#067647" : "#B42318",
                        CanEdit = _canManageCameras,
                        CanDelete = _canManageCameras
                    });
                }
            }
            SummaryLabel.Text = $"أجهزة DVR: {response.Items.Count} • الكاميرات: {response.Items.Sum(item => item.Cameras.Count)}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Cameras load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات الكاميرات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MediaRow row } || !row.CanDelete) return;
        var isCamera = row.Kind == "camera";
        var prompt = isCamera
            ? string.Format(MobileStrings.T("هل تريد تعطيل/حذف الكاميرا {0}؟ سيتم إبطال جلسات البث المرتبطة بها."), row.Title)
            : string.Format(MobileStrings.T("هل تريد تعطيل جهاز DVR {0} وإلغاء بيانات اعتماده وإيقاف كل كاميراته؟"), row.Title);
        if (!await DisplayAlertAsync(MobileStrings.T("تأكيد الحذف"), prompt, MobileStrings.T("تأكيد"), MobileStrings.T("إلغاء"))) return;
        try
        {
            if (isCamera)
                await _api.DeleteCameraAsync(_token, row.Id, row.CameraId ?? "");
            else
                await _api.DeleteDvrAsync(_token, row.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete media resource failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الكاميرات و DVR"), MobileStrings.T("تعذر تنفيذ الحذف. تحقق من الصلاحيات وحالة الجهاز."), MobileStrings.T("حسناً"));
        }
    }
    private async void OnLiveClicked(object? sender, EventArgs e) =>
        await Navigation.PushAsync(new LiveCamerasPage(_api));

    private async void OnAddDvrClicked(object? sender, EventArgs e)
    {
        try
        {
            var name = await DisplayPromptAsync(MobileStrings.T("جهاز DVR جديد"), MobileStrings.T("اسم الجهاز"));
            if (string.IsNullOrWhiteSpace(name)) return;
            var ip = await DisplayPromptAsync(MobileStrings.T("اتصال DVR"), MobileStrings.T("عنوان IP داخلي (مثل 192.168.1.20)"));
            if (string.IsNullOrWhiteSpace(ip)) return;
            var portText = await DisplayPromptAsync(MobileStrings.T("اتصال DVR"), MobileStrings.T("المنفذ"), initialValue: "554", keyboard: Keyboard.Numeric);
            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            {
                await DisplayAlertAsync(MobileStrings.T("اتصال DVR"), MobileStrings.T("أدخل رقم منفذ صحيحاً."), "حسناً");
                return;
            }
            var brand = await DisplayPromptAsync(MobileStrings.T("نوع الجهاز"), MobileStrings.T("الشركة (Hikvision / Dahua / ONVIF / Other)"), initialValue: "Other");
            var username = await DisplayPromptAsync(MobileStrings.T("بيانات الدخول"), MobileStrings.T("اسم المستخدم (اختياري)"));
            var password = await PromptSecureTextAsync("بيانات الدخول", "كلمة المرور (اختياري)");
            if (password is null) return;
            var created = await Task.Run(() => _api.CreateDvrAsync(_token, new MobileDvrCreateRequest(
                name.Trim(), ip.Trim(), port, brand?.Trim() ?? "Other", username?.Trim() ?? "", password)));
            await DisplayAlertAsync("أجهزة DVR",
                created is null ? "تعذر إضافة الجهاز. تحقق من العنوان والصلاحيات." : "تمت إضافة جهاز DVR.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Add DVR failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("أجهزة DVR"), MobileStrings.T("تعذر إضافة الجهاز."), "حسناً");
        }
    }

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MediaRow row }) return;
        if (row.Kind == "camera") await EditCameraAsync(row);
        else await EditDvrAsync(row);
    }

    private async Task EditDvrAsync(MediaRow row)
    {
        try
        {
            var devices = await Task.Run(() => _api.GetDvrDevicesAsync(_token));
            var device = devices?.Items.FirstOrDefault(item => item.Id == row.Id);
            if (device is null) return;
            var name = await DisplayPromptAsync(MobileStrings.T("تعديل DVR"), MobileStrings.T("اسم الجهاز"), initialValue: device.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            var ip = await DisplayPromptAsync(MobileStrings.T("تعديل DVR"), MobileStrings.T("عنوان IP الداخلي"), initialValue: device.IpAddress);
            if (string.IsNullOrWhiteSpace(ip)) return;
            var portText = await DisplayPromptAsync(MobileStrings.T("تعديل DVR"), MobileStrings.T("المنفذ"),
                initialValue: device.Port.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            {
                await DisplayAlertAsync(MobileStrings.T("تعديل DVR"), MobileStrings.T("أدخل رقم منفذ صحيحاً."), "حسناً");
                return;
            }
            var brand = await DisplayPromptAsync(MobileStrings.T("تعديل DVR"), MobileStrings.T("الشركة"), initialValue: device.Brand);
            var username = await DisplayPromptAsync(MobileStrings.T("تعديل DVR"), MobileStrings.T("اسم المستخدم"), initialValue: device.Username);
            var newPassword = await PromptSecureTextAsync("تغيير كلمة المرور", "اتركه فارغاً للاحتفاظ بكلمة المرور الحالية.");
            if (newPassword is null) return;
            var result = await Task.Run(() => _api.UpdateDvrAsync(_token, device.Id, new MobileDvrUpdateRequest(
                name.Trim(), ip.Trim(), port, brand?.Trim() ?? device.Brand,
                username?.Trim() ?? device.Username, string.IsNullOrEmpty(newPassword) ? null : newPassword, device.IsActive)));
            await DisplayAlertAsync("تحديث DVR",
                result is null || !result.Success
                    ? "تم حفظ بيانات الجهاز أو جزء منها، لكن مزامنة البث لم تكتمل. راجع اتصال MediaMTX."
                    : "تم تحديث الجهاز ومزامنة مسارات الكاميرات.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Edit DVR failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("تحديث DVR"), MobileStrings.T("تعذر تحديث الجهاز."), "حسناً");
        }
    }

    private async Task EditCameraAsync(MediaRow row)
    {
        try
        {
            var devices = await Task.Run(() => _api.GetDvrDevicesAsync(_token));
            var device = devices?.Items.FirstOrDefault(item => item.Id == row.Id);
            var camera = device?.Cameras.FirstOrDefault(item => item.Id == row.CameraId);
            if (camera is null) return;
            var name = await DisplayPromptAsync(MobileStrings.T("تعديل الكاميرا"), MobileStrings.T("اسم الكاميرا"), initialValue: camera.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            var channelText = await DisplayPromptAsync(MobileStrings.T("رقم القناة"), MobileStrings.T("رقم القناة من 1 إلى 256"),
                initialValue: camera.Channel.ToString(CultureInfo.InvariantCulture), keyboard: Keyboard.Numeric);
            if (!int.TryParse(channelText, NumberStyles.None, CultureInfo.InvariantCulture, out var channel) || channel is < 1 or > 256)
            {
                await DisplayAlertAsync(MobileStrings.T("رقم القناة"), MobileStrings.T("أدخل رقم قناة صحيحاً."), "حسناً");
                return;
            }
            var path = await DisplayPromptAsync(MobileStrings.T("مسار RTSP"), MobileStrings.T("اتركه فارغاً لاستخدام المسار الافتراضي للشركة."),
                initialValue: camera.RtspPath);
            var status = await DisplayActionSheetAsync(MobileStrings.T("حالة الكاميرا"), MobileStrings.T("إلغاء"), null, "نشطة", "معطلة");
            if (status is not ("نشطة" or "معطلة")) return;
            var result = await Task.Run(() => _api.UpdateCameraAsync(_token, row.Id, camera.Id,
                new MobileCameraUpdateRequest(name.Trim(), channel, path?.Trim(),
                    string.Equals(status, "نشطة", StringComparison.Ordinal))));
            await DisplayAlertAsync("الكاميرات",
                result is null || !result.Success
                    ? "تم حفظ بيانات الكاميرا، لكن مزامنة البث لم تكتمل. راجع MediaMTX."
                    : "تم تحديث الكاميرا.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Edit camera failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الكاميرات"), MobileStrings.T("تعذر تحديث الكاميرا."), "حسناً");
        }
    }

    private async void OnToggleClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MediaRow row }) return;
        try
        {
            var devices = await Task.Run(() => _api.GetDvrDevicesAsync(_token));
            var device = devices?.Items.FirstOrDefault(item => item.Id == row.Id);
            if (device is null) return;
            var confirm = await DisplayAlertAsync(MobileStrings.T("تأكيد"), device.IsActive
                ? "سيتم إيقاف مسارات كاميرات هذا الجهاز. هل تريد المتابعة؟"
                : "هل تريد إعادة تفعيل الجهاز؟", "متابعة", MobileStrings.T("إلغاء"));
            if (!confirm) return;
            var result = await Task.Run(() => _api.UpdateDvrAsync(_token, device.Id, new MobileDvrUpdateRequest(
                device.Name, device.IpAddress, device.Port, device.Brand, device.Username, null, !device.IsActive)));
            if (result is null || !result.Success)
                await DisplayAlertAsync(MobileStrings.T("أجهزة DVR"), MobileStrings.T("تم حفظ الحالة، لكن مزامنة مسارات البث تحتاج مراجعة."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Toggle DVR failed: {ex}");
        }
    }

    private async void OnAddCameraClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MediaRow row }) return;
        try
        {
            var name = await DisplayPromptAsync(MobileStrings.T("كاميرا جديدة"), MobileStrings.T("اسم الكاميرا"));
            if (string.IsNullOrWhiteSpace(name)) return;
            var channelText = await DisplayPromptAsync(MobileStrings.T("رقم القناة"), MobileStrings.T("رقم القناة من 1 إلى 256"), keyboard: Keyboard.Numeric);
            if (!int.TryParse(channelText, NumberStyles.None, CultureInfo.InvariantCulture, out var channel) || channel is < 1 or > 256)
            {
                await DisplayAlertAsync(MobileStrings.T("رقم القناة"), MobileStrings.T("أدخل رقم قناة صحيحاً."), "حسناً");
                return;
            }
            var path = await DisplayPromptAsync(MobileStrings.T("مسار RTSP"), MobileStrings.T("اختياري؛ اتركه فارغاً لاستخدام المسار الافتراضي للشركة."));
            var result = await Task.Run(() => _api.AddCameraAsync(_token, row.Id,
                new MobileCameraCreateRequest(name.Trim(), channel, path?.Trim())));
            await DisplayAlertAsync("الكاميرات",
                result is null || !result.Success
                    ? "تم تسجيل الكاميرا، لكن تعذرت مزامنة مسار البث. راجع إعدادات MediaMTX."
                    : "تمت إضافة الكاميرا.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Add camera failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الكاميرات"), MobileStrings.T("تعذر إضافة الكاميرا."), "حسناً");
        }
    }

    /// <summary>Masked text prompt, because DisplayPromptAsync cannot hide the input.</summary>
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
        var cancel = new Button { Text = MobileStrings.T("إلغاء"), BackgroundColor = Color.FromArgb("#E8ECEA"), TextColor = Color.FromArgb("#344740") };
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
}

/// <summary>One DVR device or camera row.</summary>
public sealed class MediaRow
{
    public string Kind { get; init; } = "dvr";
    public string Id { get; init; } = "";
    public string? CameraId { get; init; }
    public string Title { get; init; } = "";
    public string Details { get; init; } = "";
    public string Meta { get; init; } = "";
    public string State { get; init; } = "";
    public string StateColor { get; init; } = "#067647";
    public string ToggleText { get; init; } = "";
    public bool CanEdit { get; init; }
    public bool CanToggle { get; init; }
    public bool CanAddCamera { get; init; }
    public bool CanDelete { get; init; }
    public bool HasMeta => !string.IsNullOrWhiteSpace(Meta);
}
