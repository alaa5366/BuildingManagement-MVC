using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile;

public partial class SettingsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _accessToken = "";
    private MobileMeResponse? _profile;
    private bool _loadingBuildingSettings;
    private string? _mfaSetupToken;

    public SettingsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        LanguagePicker.ItemsSource = new[] { "ar", "en", "fr", "de" };
        DefaultLanguagePicker.ItemsSource = new[] { "ar", "en", "fr", "de" };
        PaymentMethodPicker.ItemsSource = new[] { "instapay", "cash", "bank", "vodafone" };
        CurrencyPicker.ItemsSource = new[] { "EGP", "SAR", "AED", "USD" };
        ExpenseDistributionPicker.ItemsSource = new[] { "equal", "by_area", "by_residents", "by_opened" };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        FlowDirection = MobileLocalization.Direction;
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        try
        {
            _accessToken = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_accessToken))
            {
                StatusLabel.Text = MobileLocalization.Get("sessionExpired");
                return;
            }

            _profile = await _api.GetMeAsync(_accessToken);
            if (_profile is null) throw new UnauthorizedAccessException();
            _accessToken = await MobileSessionStorage.GetAccessTokenAsync() ?? _accessToken;
            var own = await _api.GetOwnSettingsAsync(_accessToken);
            if (own is null) throw new UnauthorizedAccessException();
            _accessToken = await MobileSessionStorage.GetAccessTokenAsync() ?? _accessToken;

            DisplayNameEntry.Text = own.DisplayName;
            LegalNameEntry.Text = own.LegalName;
            EmailEntry.Text = own.PrimaryEmail;
            PhoneEntry.Text = own.PrimaryPhone;
            WhatsappEntry.Text = own.Whatsapp;
            PhotoUrlEntry.Text = own.PhotoUrl;
            LanguagePicker.SelectedItem = own.Language;
            PaymentMethodPicker.SelectedItem = own.PreferredPaymentMethod;
            WhatsappNotificationsCheck.IsChecked = own.NotificationPreferences.WhatsApp;
            EmailNotificationsCheck.IsChecked = own.NotificationPreferences.Email;
            InAppNotificationsCheck.IsChecked = own.NotificationPreferences.InApp;
            ApartmentLabelEntry.Text = own.ApartmentLabel;
            ApartmentLabelEntry.IsVisible = string.Equals(_profile.Role, "resident", StringComparison.OrdinalIgnoreCase);
            ApartmentIdentityLabel.Text = own.ApartmentNumber.HasValue
                ? $"{MobileLocalization.Get("apartment")}: {own.ApartmentNumber}"
                : "";
            AccountSecuritySummary.Text = own.MustChangePin
                ? "يلزم تغيير PIN قبل استخدام جميع الوظائف."
                : $"تاريخ إنشاء الحساب: {own.CreatedAtUtc.ToLocalTime():d}";
            AccountMetadataLabel.Text = $"تسجيل الدخول: {own.LoginEmail ?? "—"} • الحالة: {own.AccountStatus} • مزود الدخول: {own.ExternalProvider ?? "داخلي"}\nآخر تحديث: {own.UpdatedAt ?? "—"}";
            MfaStatusLabel.Text = own.TwoFactorEnabled
                ? $"التحقق الثنائي مفعّل. رموز الاسترداد المتبقية: {own.UnusedRecoveryCodes}\nالتفعيل: {own.TwoFactorEnrolledAtUtc?.ToLocalTime():g} • آخر تحقق: {own.TwoFactorLastVerifiedAtUtc?.ToLocalTime():g}"
                : "التحقق الثنائي غير مفعّل لهذا الحساب.";
            var canManageOptionalMfa = _profile.Role is "admin" or "building-admin";
            var canChangePin = _profile.Role is "resident" or "admin" or "building-admin";
            CurrentPinEntry.IsVisible = canChangePin;
            NewPinEntry.IsVisible = canChangePin;
            ConfirmPinEntry.IsVisible = canChangePin;
            FreshMfaCodeEntry.IsVisible = string.Equals(_profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase);
            VerifyMfaForSettingsButton.IsVisible = FreshMfaCodeEntry.IsVisible && own.TwoFactorEnabled;
            BeginMfaButton.IsVisible = canManageOptionalMfa && own.CanManageTwoFactor && !own.TwoFactorEnabled;
            DisableMfaButton.IsVisible = own.CanDisableTwoFactor && own.TwoFactorEnabled;
            DisableMfaCodeEntry.IsVisible = own.CanDisableTwoFactor && own.TwoFactorEnabled;

            var role = _profile.Role;
            if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
            {
                BuildingSettingsPanel.IsVisible = true;
                await LoadBuildingSettingsAsync(null);
            }
            else if (string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                BuildingSettingsPanel.IsVisible = true;
                BuildingPicker.IsVisible = true;
                var buildings = await _api.GetSettingsBuildingsAsync(_accessToken);
                BuildingPicker.ItemsSource = buildings?.ToList() ?? [];
                BuildingPicker.ItemDisplayBinding = new Binding(nameof(MobileBuildingOptionDto.Name));
                if (BuildingPicker.ItemsSource is System.Collections.IList buildingItems && buildingItems.Count > 0)
                    BuildingPicker.SelectedIndex = 0;
                GlobalSettingsPanel.IsVisible = true;
                var global = await _api.GetGlobalSettingsAsync(_accessToken);
                if (global is not null)
                {
                    AppNameEntry.Text = global.AppName;
                    DefaultLanguagePicker.SelectedItem = global.DefaultLanguage;
                    EnablePollsCheck.IsChecked = global.EnablePolls;
                    EnableMaintenanceCheck.IsChecked = global.EnableMaintenance;
                    EnableOcrCheck.IsChecked = global.EnableOcr;
                    EnableQrCheck.IsChecked = global.EnableQrAccess;
                    EnableWhatsAppCheck.IsChecked = global.EnableWhatsApp;
                    SessionTimeoutEntry.Text = global.SessionTimeoutDays.ToString();
                    MaxPinAttemptsEntry.Text = global.MaxPinAttempts.ToString();
                    IntegrationStatusLabel.Text =
                        $"WhatsApp: {(global.WhatsAppIntegrationConfigured ? "مُعدّ" : "غير مُعدّ")} • Cloudinary: {(global.CloudinaryConfigured ? "مُعدّ" : "غير مُعدّ")}\nآخر تحديث: {global.UpdatedAt ?? "—"} • بواسطة: {global.UpdatedBy ?? "—"}";
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Settings load failed: {ex}");
            StatusLabel.Text = ex is UnauthorizedAccessException
                ? MobileLocalization.Get("sessionExpired")
                : "تعذر تحميل الإعدادات. تحقق من الاتصال والصلاحيات.";
        }
    }

    private async void OnVerifyMfaForSettingsClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(FreshMfaCodeEntry.Text)) return;
        try
        {
            await _api.VerifyMfaForSettingsAsync(_accessToken, FreshMfaCodeEntry.Text.Trim());
            FreshMfaCodeEntry.Text = "";
            StatusLabel.TextColor = Color.FromArgb("#067647");
            StatusLabel.Text = "تم التحقق. يمكنك تعديل بيانات الاتصال خلال 10 دقائق.";
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Settings MFA verification failed: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = "رمز المصادقة غير صحيح أو تعذر التحقق.";
        }
    }

    private async void OnBeginMfaSetupClicked(object sender, EventArgs e)
    {
        try
        {
            var setup = await _api.BeginMfaSetupAsync(_accessToken);
            if (setup is null) throw new InvalidOperationException("MFA setup could not be started.");
            _mfaSetupToken = setup.SetupToken;
            MfaProvisioningLabel.Text = $"أضف هذا المفتاح يدوياً في تطبيق المصادقة:\n{setup.Secret}\n\n{setup.ProvisioningUri}";
            MfaProvisioningLabel.IsVisible = true;
            MfaCodeEntry.IsVisible = true;
            EnableMfaButton.IsVisible = true;
            BeginMfaButton.IsVisible = false;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MFA setup failed: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = "تعذر بدء إعداد التحقق الثنائي.";
        }
    }

    private async void OnEnableMfaClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_mfaSetupToken) || string.IsNullOrWhiteSpace(MfaCodeEntry.Text)) return;
        try
        {
            var result = await _api.EnableMfaAsync(_accessToken, _mfaSetupToken, MfaCodeEntry.Text.Trim());
            if (result is null) throw new InvalidOperationException("MFA setup expired.");
            _mfaSetupToken = null;
            await DisplayAlertAsync("رموز استرداد التحقق الثنائي",
                string.Join("\n", result.RecoveryCodes) + "\n\nاحتفظ بها في مكان آمن. لن تظهر مرة أخرى.", "تم");
            await MobileSessionStorage.ClearAsync();
            await DisplayAlertAsync("يلزم تسجيل الدخول مجدداً",
                "تم تفعيل التحقق الثنائي وإلغاء الجلسات السابقة لحماية الحساب. سجّل الدخول باستخدام رمز المصادقة.", "حسناً");
            (Application.Current as App)?.ResetToLogin();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MFA enable failed: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = "الرمز غير صحيح أو انتهت مهلة الإعداد.";
        }
    }

    private async void OnDisableMfaClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(DisableMfaCodeEntry.Text)) return;
        var confirm = await DisplayAlertAsync("إيقاف التحقق الثنائي",
            "سيتم إيقاف التحقق الثنائي بعد التأكد من الرمز الحالي أو رمز الاسترداد.", "متابعة", "إلغاء");
        if (!confirm) return;
        try
        {
            await _api.DisableMfaAsync(_accessToken, DisableMfaCodeEntry.Text.Trim());
            await MobileSessionStorage.ClearAsync();
            await DisplayAlertAsync("تم إيقاف التحقق الثنائي",
                "تم إلغاء الجلسات السابقة. سجّل الدخول مرة أخرى.", "حسناً");
            (Application.Current as App)?.ResetToLogin();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"MFA disable failed: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = "تعذر إيقاف التحقق الثنائي. تحقق من الرمز والصلاحية.";
        }
    }

    private async void OnSaveOwnSettingsClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_accessToken)) return;
        SaveOwnButton.IsEnabled = false;
        try
        {
            var language = LanguagePicker.SelectedItem?.ToString() ?? "ar";
            var payment = PaymentMethodPicker.SelectedItem?.ToString() ?? "instapay";
            await _api.SaveOwnSettingsAsync(_accessToken, new MobileOwnSettingsUpdateRequest(
                DisplayNameEntry.Text?.Trim() ?? "",
                LegalNameEntry.Text?.Trim(),
                EmailEntry.Text?.Trim(),
                PhoneEntry.Text?.Trim(),
                WhatsappEntry.Text?.Trim(),
                PhotoUrlEntry.Text?.Trim(),
                ApartmentLabelEntry.IsVisible ? ApartmentLabelEntry.Text?.Trim() : null,
                language, payment,
                new MobileNotificationPreferencesDto(
                    WhatsappNotificationsCheck.IsChecked,
                    EmailNotificationsCheck.IsChecked,
                    InAppNotificationsCheck.IsChecked),
                CurrentPinEntry.Text, NewPinEntry.Text, ConfirmPinEntry.Text));
            CurrentPinEntry.Text = NewPinEntry.Text = ConfirmPinEntry.Text = "";
            StatusLabel.TextColor = Color.FromArgb("#067647");
            StatusLabel.Text = "تم حفظ بيانات الحساب والتفضيلات بنجاح.";
            MobileLocalization.SetCulture(language);
            FlowDirection = MobileLocalization.Direction;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Settings save failed: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = "تعذر حفظ الإعدادات. راجع البيانات أو صلاحيات الحساب.";
        }
        finally
        {
            SaveOwnButton.IsEnabled = true;
        }
    }

    private async void OnBuildingSelectionChanged(object? sender, EventArgs e)
    {
        if (_loadingBuildingSettings || _profile is null ||
            !string.Equals(_profile.Role, "superadmin", StringComparison.OrdinalIgnoreCase)) return;
        var selected = BuildingPicker.SelectedItem as MobileBuildingOptionDto;
        if (selected is not null) await LoadBuildingSettingsAsync(selected.Id);
    }

    private async Task LoadBuildingSettingsAsync(string? buildingId)
    {
        _loadingBuildingSettings = true;
        try
        {
            var building = await _api.GetBuildingSettingsAsync(_accessToken, buildingId);
            if (building is null) return;
            BuildingDisplayNameEntry.Text = building.DisplayName;
            BuildingAddressEntry.Text = building.Address;
            BuildingWhatsappEntry.Text = building.WhatsappNumber;
            InvoiceDayEntry.Text = building.InvoiceDayOfMonth.ToString();
            CurrencyPicker.SelectedItem = building.Currency;
            ExpenseDistributionPicker.SelectedItem = building.ExpenseDistribution;
            VotingQuorumEntry.Text = building.VotingQuorumPercent.ToString();
            BuildingSettingsMetadataLabel.Text = $"آخر تحديث: {building.UpdatedAt ?? "—"} • بواسطة: {building.UpdatedBy ?? "—"}";
        }
        finally
        {
            _loadingBuildingSettings = false;
        }
    }

    private async void OnSaveBuildingSettingsClicked(object sender, EventArgs e)
    {
        try
        {
            if (!int.TryParse(InvoiceDayEntry.Text, out var invoiceDay) ||
                !int.TryParse(VotingQuorumEntry.Text, out var quorum))
                throw new InvalidOperationException("Invalid numeric setting.");
            var selectedBuilding = BuildingPicker.SelectedItem as MobileBuildingOptionDto;
            var buildingId = string.Equals(_profile?.Role, "superadmin", StringComparison.OrdinalIgnoreCase)
                ? selectedBuilding?.Id : null;
            await _api.SaveBuildingSettingsAsync(_accessToken, new MobileBuildingSettingsUpdateRequest(
                BuildingDisplayNameEntry.Text?.Trim() ?? "",
                BuildingAddressEntry.Text?.Trim() ?? "",
                BuildingWhatsappEntry.Text?.Trim() ?? "",
                invoiceDay, ExpenseDistributionPicker.SelectedItem?.ToString() ?? "equal",
                quorum, CurrencyPicker.SelectedItem?.ToString() ?? "EGP"), buildingId);
            StatusLabel.TextColor = Color.FromArgb("#067647");
            StatusLabel.Text = "تم حفظ إعدادات المبنى.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Building settings save failed: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = "تعذر حفظ إعدادات المبنى. تحقق من القيم والصلاحيات.";
        }
    }

    private async void OnSaveGlobalSettingsClicked(object sender, EventArgs e)
    {
        try
        {
            if (!int.TryParse(SessionTimeoutEntry.Text, out var timeout) ||
                !int.TryParse(MaxPinAttemptsEntry.Text, out var attempts))
                throw new InvalidOperationException("Invalid numeric setting.");
            await _api.SaveGlobalSettingsAsync(_accessToken, new MobileGlobalSettingsUpdateRequest(
                AppNameEntry.Text?.Trim() ?? "",
                DefaultLanguagePicker.SelectedItem?.ToString() ?? "ar",
                EnablePollsCheck.IsChecked, EnableMaintenanceCheck.IsChecked,
                EnableOcrCheck.IsChecked, EnableQrCheck.IsChecked, EnableWhatsAppCheck.IsChecked,
                timeout, attempts,
                string.IsNullOrWhiteSpace(WhatsappApiTokenEntry.Text) ? null : WhatsappApiTokenEntry.Text.Trim(),
                string.IsNullOrWhiteSpace(WhatsappPhoneIdEntry.Text) ? null : WhatsappPhoneIdEntry.Text.Trim(),
                string.IsNullOrWhiteSpace(CloudinaryCloudNameEntry.Text) ? null : CloudinaryCloudNameEntry.Text.Trim(),
                string.IsNullOrWhiteSpace(CloudinaryApiKeyEntry.Text) ? null : CloudinaryApiKeyEntry.Text.Trim()));
            StatusLabel.TextColor = Color.FromArgb("#067647");
            StatusLabel.Text = "تم حفظ إعدادات المنصة العامة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Global settings save failed: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = "تعذر حفظ إعدادات المنصة. تحقق من الصلاحيات والقيم.";
        }
    }
}
