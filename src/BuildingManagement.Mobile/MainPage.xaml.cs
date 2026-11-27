using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile;

public partial class MainPage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly MobileOfflineCache _offlineCache;
    private string? _mfaChallengeToken;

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

        RolePicker.ItemsSource = MobileLocalization.Roles.ToList();
        RolePicker.ItemDisplayBinding = new Binding(nameof(MobileRoleOption.Label));
        RolePicker.SelectedIndex = 0;
        RolePicker.SelectedIndexChanged += OnRoleChanged;
        ApplyLocalization();
        ApplyRoleVisibility();
    }

    private void OnRoleChanged(object? sender, EventArgs e) => ApplyRoleVisibility();

    private void ApplyRoleVisibility()
    {
        var role = (RolePicker.SelectedItem as MobileRoleOption)?.Value ?? "resident";
        ContextField.IsVisible = false;
        MfaField.IsVisible = false;
        MfaVerifyButton.IsVisible = false;
        _mfaChallengeToken = null;
        ContextPicker.IsVisible = false;
        ContextPicker.SelectedItem = null;
    }
    private void OnLanguageChanged(object sender, EventArgs e)
    {
        if (LanguagePicker.SelectedItem is not MobileLanguageOption language) return;
        var role = (RolePicker.SelectedItem as MobileRoleOption)?.Value ?? "resident";
        MobileLocalization.SetCulture(language.Culture);
        RolePicker.ItemsSource = MobileLocalization.Roles.ToList();
        RolePicker.SelectedItem = MobileLocalization.Roles.FirstOrDefault(x => x.Value == role);
        ApplyLocalization();
        ApplyRoleVisibility();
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
        RolePicker.Title = MobileLocalization.Get("role");
        IdentifierEntry.Placeholder = MobileLocalization.Get("identifier");
        CredentialEntry.Placeholder = MobileLocalization.Get("credential");
        MfaCodeEntry.Placeholder = MobileLocalization.Get("mfaCode");
        MfaVerifyButton.Text = MobileLocalization.Get("verify");
        ContextPicker.Title = MobileLocalization.Get("chooseContext");
        LoginButton.Text = MobileLocalization.Get("login");
        LogoutButton.Text = MobileLocalization.Get("logout");
        FooterLabel.Text = MobileLocalization.Get("footer");
    }

    private async void OnLoginClicked(object sender, EventArgs e)
    {
        LoginButton.IsEnabled = false;
        StatusLabel.TextColor = Color.FromArgb("#475467");
        StatusLabel.Text = MobileLocalization.Get("checking");
        var stage = "التحقق من بيانات الدخول";
        try
        {
            var role = (RolePicker.SelectedItem as MobileRoleOption)?.Value ?? "resident";
            var selected = ContextPicker.SelectedItem as MobileContextOption;
            var building = selected?.Context.BuildingId;
            var apartment = selected?.Context.ApartmentId;

            _api.ConfigureBaseAddress();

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
                ContextPicker.ItemsSource = response.AvailableContexts.Select(x => new MobileContextOption(x)).ToList();
                ContextPicker.ItemDisplayBinding = new Binding(nameof(MobileContextOption.Label));
                ContextPicker.SelectedIndex = -1;
                ContextField.IsVisible = true;
                ContextPicker.IsVisible = true;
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
            StatusLabel.Text = MobileLocalization.Get("loginSuccess") + profile.DisplayName;
            ContextPicker.IsVisible = false;
            ContextField.IsVisible = false;
            await Navigation.PushAsync(new HomePage(_api, _offlineCache));
        }
        catch (MobileApiException ex)
        {
            StatusLabel.TextColor = Color.FromArgb("#B42318");
            StatusLabel.Text = MobileLocalization.GetLoginError(ex);
        }
        catch (HttpRequestException ex)
        {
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
            StatusLabel.Text = MobileLocalization.Get("loginSuccess") + profile.DisplayName;
            await Navigation.PushAsync(new HomePage(_api, _offlineCache));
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

    private async void OnLogoutClicked(object sender, EventArgs e)
    {
        LogoutButton.IsEnabled = false;
        try
        {
            var refresh = await MobileSessionStorage.GetRefreshTokenAsync();
            if (!string.IsNullOrWhiteSpace(refresh))
            {
                _api.ConfigureBaseAddress();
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
}

public sealed class MobileContextOption
{
    public MobileContextOption(MobileContextDto context) => Context = context;
    public MobileContextDto Context { get; }
    public string Label
    {
        get
        {
            var parts = new List<string> { MobileLocalization.Get(Context.Role), Context.DisplayName };
            if (!string.IsNullOrWhiteSpace(Context.BuildingId))
            {
                var building = !string.IsNullOrWhiteSpace(Context.BuildingName)
                    ? Context.BuildingName
                    : !string.IsNullOrWhiteSpace(Context.BuildingNumber)
                        ? $"{MobileLocalization.Get("building")} {Context.BuildingNumber}"
                        : MobileLocalization.Get("building");
                parts.Add(building);
            }

            if (!string.IsNullOrWhiteSpace(Context.ApartmentId))
            {
                var apartment = !string.IsNullOrWhiteSpace(Context.ApartmentLabel)
                    ? Context.ApartmentLabel
                    : Context.ApartmentNumber.HasValue
                        ? $"{MobileLocalization.Get("apartment")} {Context.ApartmentNumber.Value}"
                        : MobileLocalization.Get("apartment");
                parts.Add(apartment);
            }

            return string.Join("  \u2022  ", parts);
        }
    }
}
