using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile;

public partial class MainPage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly MobileOfflineCache _offlineCache;
    private string? _mfaChallengeToken;
    private MobileContextOption? _selectedContext;

    public MainPage(MobileApiClient api, MobileOfflineCache offlineCache)
    {
        InitializeComponent();
        _api = api;
        _offlineCache = offlineCache;
        _api.ConfigureBaseAddress();

        LanguagePicker.ItemsSource = MobileLocalization.Languages.ToList();
        LanguagePicker.ItemDisplayBinding = new Binding(nameof(MobileLanguageOption.Label));
        LanguagePicker.SelectedItem = MobileLocalization.Languages.FirstOrDefault(x =>
            x.Culture.StartsWith(MobileLocalization.CurrentLanguage, StringComparison.OrdinalIgnoreCase));

        ApplyLocalization();
    }
private void OnLanguageChanged(object sender, EventArgs e)
    {
        if (LanguagePicker.SelectedItem is not MobileLanguageOption language) return;
        MobileLocalization.SetCulture(language.Culture);
        ApplyLocalization();
    }

    private void ApplyLocalization()
    {
        FlowDirection = MobileLocalization.Direction;
        Title = MobileLocalization.Get("appTitle");
        AppTitleLabel.Text = MobileLocalization.Get("appTitle");
        TaglineLabel.Text = MobileLocalization.Get("tagline");
        SubtitleLabel.Text = MobileLocalization.Get("subtitle");
        SignInTitleLabel.Text = MobileLocalization.Get("signIn");
        LanguageLabel.Text = MobileLocalization.Get("language");
        LanguagePicker.Title = MobileLocalization.Get("language");
        IdentifierEntry.Placeholder = MobileLocalization.Get("identifier");
        CredentialEntry.Placeholder = MobileLocalization.Get("credential");
        MfaCodeEntry.Placeholder = MobileLocalization.Get("mfaCode");
        MfaVerifyButton.Text = MobileLocalization.Get("verify");
        LoginButton.Text = MobileLocalization.Get("login");
        LogoutButton.Text = MobileLocalization.Get("logout");
        FooterLabel.Text = MobileLocalization.Get("footer");
        // Translate the remaining static markup (hints, card headings) for non-Arabic UI languages.
        MobileTextLocalizer.Apply(this);
    }

    private async void OnContextSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not MobileContextOption context) return;
        if (sender is CollectionView cards) cards.SelectedItem = null;
        _selectedContext = context;
        ContextField.IsVisible = false;
        await Task.Yield();
        OnLoginClicked(sender ?? this, EventArgs.Empty);
    }
    private async void OnLoginClicked(object sender, EventArgs e)
    {
        LoginButton.IsEnabled = false;
        StatusLabel.TextColor = Color.FromArgb("#475467");
        StatusLabel.Text = MobileLocalization.Get("checking");
        var stage = "التحقق من بيانات الدخول";
        try
        {
            var selected = _selectedContext;
            var role = selected?.Context.Role ?? "";
            var building = selected?.Context.BuildingId;
            var apartment = selected?.Context.ApartmentId;


            System.Diagnostics.Debug.WriteLine(
                $"MOBILE_LOGIN baseUrl={MobileApiSettings.BaseUrl} identifierLen={IdentifierEntry.Text?.Trim().Length} pinLen={CredentialEntry.Text?.Length} role={role} building={building} apartment={apartment} accountContext={selected?.Context.AccountContextId}");
            var request = new MobileLoginRequest(
                IdentifierEntry.Text?.Trim() ?? "",
                CredentialEntry.Text ?? "",
                role,
                building,
                apartment,
                CultureInfo.CurrentUICulture.Name,
                await MobileSessionStorage.GetDeviceIdAsync(),
                selected?.Context.AccountContextId);

            stage = "الاتصال بخدمة تسجيل الدخول";
            var response = await _api.LoginAsync(request);
            if (response is null)
            {
                StatusLabel.TextColor = Color.FromArgb("#B42318");
                StatusLabel.Text = MobileLocalization.Get("invalidResponse");
                return;
            }

            if (response.RequiresContextSelection)
            {
                stage = "تحميل سياقات الحساب";
                if (response.AvailableContexts.Count == 0)
                {
                    StatusLabel.TextColor = Color.FromArgb("#B42318");
                    StatusLabel.Text = "لم يتم العثور على سياق دخول صالح لهذا الحساب.";
                    return;
                }
                // Group by building: its apartments (ordered) first, then the building admin,
                // then tenant/platform workspaces.
                var orderedContexts = response.AvailableContexts
                    .OrderBy(c => string.IsNullOrWhiteSpace(c.BuildingId) ? 1 : 0)
                    .ThenBy(c => c.BuildingName ?? c.BuildingNumber ?? c.BuildingId ?? "", StringComparer.Ordinal)
                    .ThenBy(c => ContextRoleRank(c.Role))
                    .ThenBy(c => c.ApartmentNumber ?? int.MaxValue)
                    .ToList();
                ContextCardsView.ItemsSource = orderedContexts.Select(x => new MobileContextOption(x)).ToList();
                ContextCardsView.HeightRequest = Math.Max(120, ((orderedContexts.Count + 1) / 2) * 124);
                _selectedContext = null;
                ContextField.IsVisible = true;
                StatusLabel.TextColor = Color.FromArgb("#B54708");
                StatusLabel.Text = MobileLocalization.Get("chooseContextHint");
                return;
            }

            if (response.RequiresMfa && !string.IsNullOrWhiteSpace(response.MfaChallengeToken))
            {
                _mfaChallengeToken = response.MfaChallengeToken;
                MfaCodeEntry.Text = "";
                MfaField.IsVisible = true;
                MfaCodeEntry.IsVisible = true;
                MfaVerifyButton.IsVisible = true;
                StatusLabel.TextColor = Color.FromArgb("#B54708");
                StatusLabel.Text = MobileLocalization.Get("mfaRequired");
                return;
            }

            stage = "التحقق من إصدار جلسة الدخول";
            if (string.IsNullOrWhiteSpace(response.AccessToken) || string.IsNullOrWhiteSpace(response.RefreshToken))
                throw new InvalidOperationException("The server returned neither a context choice nor a session.");

            await MobileSessionStorage.SaveAsync(response);
            stage = "التحقق من صلاحية الجلسة";
            var profile = await _api.GetMeAsync(response.AccessToken);
            if (profile is null) throw new InvalidOperationException("The new session could not be validated.");
            StatusLabel.TextColor = Color.FromArgb("#067647");
            StatusLabel.Text = MobileLocalization.Get("loginSuccess").Trim();
            ContextField.IsVisible = false;
            var workspaceContext = _selectedContext?.Context ?? response.Context;
            _selectedContext = null;
            OpenWorkspace(workspaceContext, profile.MustChangePin);
        }
        catch (MobileApiException ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"MOBILE_LOGIN_API status={(int)ex.StatusCode} title={ex.Title} detail={ex.Detail} validation={ex.ValidationMessage}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = MobileLocalization.GetLoginError(ex);
        }
        catch (HttpRequestException ex)
        {
            System.Diagnostics.Debug.WriteLine($"MOBILE_LOGIN_HTTP {ex.Message} inner={ex.InnerException?.Message}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = MobileLocalization.Get("connectionError") + " (" + ex.GetType().Name + ")";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mobile login failed at stage: {stage}. Exception: {ex}");
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = MobileLocalization.Get("loginError") + " [" + ex.GetType().Name + "] - " + stage;
        }
        finally
        {
            LoginButton.IsEnabled = true;
        }
    }

    private async void OnVerifyMfaClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_mfaChallengeToken)) return;
        MfaVerifyButton.IsEnabled = false;
        try
        {
            var result = await _api.VerifyMfaAsync(_mfaChallengeToken, MfaCodeEntry.Text?.Trim() ?? "",
                await MobileSessionStorage.GetDeviceIdAsync());
            if (result is null || string.IsNullOrWhiteSpace(result.AccessToken) || string.IsNullOrWhiteSpace(result.RefreshToken))
            {
                StatusLabel.TextColor = Color.FromArgb("#B42318");
                StatusLabel.Text = MobileLocalization.Get("mfaInvalid");
                return;
            }

            await MobileSessionStorage.SaveAsync(result);
            _mfaChallengeToken = null;
            MfaCodeEntry.IsVisible = false;
            MfaField.IsVisible = false;
            MfaVerifyButton.IsVisible = false;
            var profile = await _api.GetMeAsync(result.AccessToken);
            if (profile is null) throw new InvalidOperationException("The MFA session could not be validated.");
            StatusLabel.TextColor = Color.FromArgb("#067647");
            StatusLabel.Text = MobileLocalization.Get("loginSuccess").Trim();
            OpenWorkspace(result.Context, profile.MustChangePin);
        }
        catch (Exception)
        {
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = MobileLocalization.Get("mfaInvalid");
        }
        finally
        {
            MfaVerifyButton.IsEnabled = true;
        }
    }

    private static string GetReadableDisplayName(MobileMeResponse profile)
    {
        var displayName = profile.DisplayName?.Trim();
        return !string.IsNullOrWhiteSpace(displayName) && !Guid.TryParse(displayName, out _)
            ? displayName
            : MobileLocalization.Get(profile.Role);
    }

    private async void OnLogoutClicked(object sender, EventArgs e)
    {
        LogoutButton.IsEnabled = false;
        try
        {
            var refresh = await MobileSessionStorage.GetRefreshTokenAsync();
            if (!string.IsNullOrWhiteSpace(refresh))
            {
                await _api.LogoutAsync(refresh);
            }
            await MobileSessionStorage.ClearAsync();
            LogoutButton.IsVisible = false;
            StatusLabel.TextColor = Color.FromArgb("#475467");
            StatusLabel.Text = MobileLocalization.Get("logout");
        }
        catch (Exception)
        {
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = MobileLocalization.Get("logoutError");
        }
        finally
        {
            LogoutButton.IsEnabled = true;
        }
    }

    /// <summary>Opens the tabbed workspace shell, enforcing a PIN change first when required.</summary>
    private void OpenWorkspace(MobileContextDto? context, bool mustChangePin = false)
    {
        if (context is null) return;
        if (Application.Current?.Windows.FirstOrDefault() is not Window window) return;
        if (mustChangePin)
        {
            // Changing the PIN rotates the security stamp, so the old session is
            // invalid: sign out and let the user sign in again with the new PIN.
            window.Page = new NavigationPage(new Pages.ChangePinPage(_api, async () =>
            {
                await MobileSessionStorage.ClearAsync();
                (Application.Current as App)?.ResetToLogin();
            }));
            return;
        }
        window.Page = new AppShell(_api, _offlineCache, context);
    }

    private static int ContextRoleRank(string? role) => role?.ToLowerInvariant() switch
    {
        "resident" => 0,
        "admin" or "building-admin" => 1,
        "tenantbilling" => 2,
        "superadmin" => 3,
        _ => 4
    };
}

public sealed class MobileContextOption
{
    public MobileContextOption(MobileContextDto context)
    {
        Context = context;
        var isArabic = MobileLocalization.CurrentLanguage == "ar";
        var isResident = string.Equals(Context.Role, "resident", StringComparison.OrdinalIgnoreCase);
        var isSuperAdmin = string.Equals(Context.Role, "superadmin", StringComparison.OrdinalIgnoreCase);
        var isTenant = string.Equals(Context.Role, "tenantbilling", StringComparison.OrdinalIgnoreCase);

        Icon = isResident ? "🏠" : isSuperAdmin ? "🛡️" : isTenant ? "💳" : "🏢";
        RoleLabel = isResident
            ? (isArabic ? "ساكن" : "Resident")
            : isSuperAdmin
                ? (isArabic ? "مسؤول المنصة" : "Platform admin")
                : isTenant
                    ? (isArabic ? "حساب المستأجر" : "Tenant account")
                    : (isArabic ? "مسؤول العمارة" : "Building admin");

        var building = !string.IsNullOrWhiteSpace(Context.BuildingName) && !Guid.TryParse(Context.BuildingName.Trim(), out _)
            ? Context.BuildingName.Trim()
            : !string.IsNullOrWhiteSpace(Context.BuildingNumber)
                ? $"{(isArabic ? "عمارة" : "Building")} {Context.BuildingNumber}"
                : "";

        if (isResident)
        {
            var apartment = Context.ApartmentNumber.HasValue
                ? $"{(isArabic ? "شقة" : "Apartment")} {Context.ApartmentNumber.Value}"
                : !string.IsNullOrWhiteSpace(Context.ApartmentLabel)
                    ? Context.ApartmentLabel.Trim()
                    : (isArabic ? "الشقة" : "Apartment");
            PrimaryText = apartment;
            SecondaryText = string.IsNullOrWhiteSpace(building) ? RoleLabel : building + " · " + RoleLabel;
        }
        else if (isSuperAdmin)
        {
            PrimaryText = isArabic ? "لوحة المنصة" : "Platform console";
            SecondaryText = RoleLabel;
        }
        else if (isTenant)
        {
            PrimaryText = isArabic ? "مساحة الاشتراكات" : "Subscription workspace";
            SecondaryText = RoleLabel;
        }
        else
        {
            PrimaryText = string.IsNullOrWhiteSpace(building)
                ? (isArabic ? "العمارة" : "Building")
                : building;
            SecondaryText = RoleLabel;
        }
    }

    public MobileContextDto Context { get; }
    public string Icon { get; }
    public string RoleLabel { get; }
    public string PrimaryText { get; }
    public string SecondaryText { get; }
}
