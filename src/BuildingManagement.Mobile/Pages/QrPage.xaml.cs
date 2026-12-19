using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class QrPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private byte[]? _badgePng;

    public QrPage(MobileApiClient api)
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

            if (string.Equals(_profile.Role, "resident", StringComparison.OrdinalIgnoreCase))
            {
                SummaryLabel.Text = "رمز QR الثابت للشقة المرتبطة بحسابك.";
                _badgePng = await Task.Run(() => _api.DownloadApartmentBadgeAsync(_token));
                if (_badgePng is null || _badgePng.Length == 0)
                {
                    SummaryLabel.Text = "خدمة QR غير متاحة لهذا المبنى أو لم يتم تفعيلها في الباقة.";
                    return;
                }
                BadgeImage.Source = ImageSource.FromStream(() => new MemoryStream(_badgePng));
                BadgeCard.IsVisible = true;
                ShareBadgeButton.IsVisible = true;
                return;
            }

            if (!string.Equals(_profile.Role, "admin", StringComparison.OrdinalIgnoreCase)
                || !_profile.Permissions.Contains("residents.manage", StringComparer.OrdinalIgnoreCase))
            {
                SummaryLabel.Text = "إدارة رموز QR متاحة لمسؤول المبنى المصرح له فقط.";
                return;
            }

            SummaryLabel.Text = "إنشاء رابط دخول مؤقت لشقة نشطة. الرابط سري وينتهي تلقائياً.";
            var apartments = await Task.Run(() => _api.GetQrApartmentsAsync(_token));
            if (apartments is null || apartments.Count == 0)
            {
                SummaryLabel.Text = "لا توجد شقق نشطة متاحة لرموز QR.";
                return;
            }
            ApartmentPicker.ItemsSource = apartments.ToList();
            ApartmentPicker.SelectedIndex = 0;
            ApartmentPicker.IsVisible = true;
            CreateLinkButton.IsVisible = true;
            DownloadBadgeButton.IsVisible = true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"QR load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل بيانات QR.";
        }
    }

    private async void OnShareBadgeClicked(object? sender, EventArgs e)
    {
        if (_badgePng is null) return;
        var path = Path.Combine(FileSystem.CacheDirectory, "apartment-access-qr.png");
        await File.WriteAllBytesAsync(path, _badgePng);
        await Share.Default.RequestAsync(new ShareFileRequest("رمز دخول الشقة", new ShareFile(path, "image/png")));
    }

    private async void OnCreateLinkClicked(object? sender, EventArgs e)
    {
        if (ApartmentPicker.SelectedItem is not MobileQrApartmentOption apartment) return;
        var minutesText = await DisplayPromptAsync(MobileStrings.T("مدة الرابط"), MobileStrings.T("المدة بالدقائق (1 إلى 60)"), initialValue: "10", keyboard: Keyboard.Numeric);
        if (!int.TryParse(minutesText, out var minutes) || minutes is < 1 or > 60)
        {
            await DisplayAlertAsync(MobileStrings.T("مدة غير صحيحة"), MobileStrings.T("اختر مدة من دقيقة إلى 60 دقيقة."), "حسنًا");
            return;
        }
        var oneTime = await DisplayAlertAsync(MobileStrings.T("عدد الاستخدامات"), MobileStrings.T("هل تريد أن يعمل الرابط مرة واحدة فقط؟"), "مرة واحدة", "متعدد الاستخدامات");
        try
        {
            var result = await Task.Run(() => _api.CreateQrAccessLinkAsync(_token,
                new MobileQrAccessLinkRequest(apartment.ApartmentId, minutes, oneTime)));
            if (result is null)
            {
                await DisplayAlertAsync(MobileStrings.T("رمز الدخول"), MobileStrings.T("تعذر إنشاء الرابط. تحقق من صلاحية إدارة السكان وتفعيل ميزة QR."), "حسنًا");
                return;
            }
            LinkResult.Children.Clear();
            LinkResult.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#FFFFFF"),
                Stroke = Color.FromArgb("#E3EBE7"),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Padding = 14,
                Content = new VerticalStackLayout
                {
                    Spacing = 6,
                    Children =
                    {
                        new Label { Text = $"رابط الشقة {result.ApartmentNumber}", FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#12433C"), FontSize = 15 },
                        new Label { Text = result.Url, TextColor = Color.FromArgb("#344740"), FontSize = 12, LineBreakMode = LineBreakMode.CharacterWrap },
                        new Label { Text = $"ينتهي: {result.ExpiresAtUtc.ToLocalTime():g} • {(result.OneTime ? "استخدام واحد" : "متعدد الاستخدامات")}", TextColor = Color.FromArgb("#71808A"), FontSize = 11 }
                    }
                }
            });
            var copy = new Button { Text = "نسخ الرابط", BackgroundColor = Color.FromArgb("#E8F4F0"), TextColor = Color.FromArgb("#176B5B"), CornerRadius = 12 };
            copy.Clicked += async (_, _) => await Clipboard.Default.SetTextAsync(result.Url);
            var share = new Button { Text = "مشاركة الرابط", BackgroundColor = Color.FromArgb("#176B5B"), TextColor = Colors.White, CornerRadius = 12 };
            share.Clicked += async (_, _) => await Share.Default.RequestAsync(new ShareTextRequest(result.Url, "رابط دخول الشقة"));
            LinkResult.Children.Add(copy);
            LinkResult.Children.Add(share);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"QR link failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("رمز الدخول"), MobileStrings.T("تعذر إنشاء الرابط."), "حسنًا");
        }
    }

    private async void OnDownloadBadgeClicked(object? sender, EventArgs e)
    {
        if (ApartmentPicker.SelectedItem is not MobileQrApartmentOption apartment) return;
        try
        {
            var png = await Task.Run(() => _api.DownloadApartmentBadgeAsync(_token, apartment.ApartmentId));
            if (png is null || png.Length == 0)
            {
                await DisplayAlertAsync(MobileStrings.T("رمز QR"), MobileStrings.T("تعذر تحميل رمز الشقة."), "حسنًا");
                return;
            }
            var path = Path.Combine(FileSystem.CacheDirectory, $"qr-{apartment.ApartmentId}.png");
            await File.WriteAllBytesAsync(path, png);
            await Share.Default.RequestAsync(new ShareFileRequest("رمز دخول الشقة", new ShareFile(path, "image/png")));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"QR badge download failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("رمز QR"), MobileStrings.T("تعذر تحميل رمز الشقة."), "حسنًا");
        }
    }
}
