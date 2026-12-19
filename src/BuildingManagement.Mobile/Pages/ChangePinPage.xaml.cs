using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

/// <summary>
/// Mandatory PIN change shown right after sign-in when the account still uses a
/// bootstrap PIN. The workspace opens only after the new PIN is saved.
/// </summary>
public partial class ChangePinPage : ContentPage
{
    private readonly MobileApiClient _api;
    private readonly Func<Task> _onPinChanged;
    private string _token = "";

    public ChangePinPage(MobileApiClient api, Func<Task> onPinChanged)
    {
        InitializeComponent();
        _api = api;
        _onPinChanged = onPinChanged;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        var current = CurrentPinEntry.Text ?? "";
        var next = NewPinEntry.Text ?? "";
        var confirm = ConfirmPinEntry.Text ?? "";
        if (next.Length is < 6 or > 12 || !next.All(char.IsDigit))
        {
            ShowError("PIN الجديد لازم يكون من 6 إلى 12 رقماً.");
            return;
        }
        if (!string.Equals(next, confirm, StringComparison.Ordinal))
        {
            ShowError("PIN الجديد وتأكيده غير متطابقين.");
            return;
        }
        SaveButton.IsEnabled = false;
        try
        {
            if (string.IsNullOrWhiteSpace(_token))
                _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            var own = await _api.GetOwnSettingsAsync(_token);
            if (own is null) throw new UnauthorizedAccessException();
            await _api.SaveOwnSettingsAsync(_token, new MobileOwnSettingsUpdateRequest(
                own.DisplayName, own.LegalName, own.PrimaryEmail, own.PrimaryPhone,
                own.Whatsapp, own.PhotoUrl, own.ApartmentLabel, own.Language,
                own.PreferredPaymentMethod, own.NotificationPreferences,
                current, next, confirm));
            StatusLabel.TextColor = Color.FromArgb("#067647");
            StatusLabel.Text = "تم حفظ PIN الجديد بنجاح.";
            CurrentPinEntry.Text = NewPinEntry.Text = ConfirmPinEntry.Text = "";
            await _onPinChanged();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mandatory PIN change failed: {ex}");
            ShowError("تعذر تغيير PIN. تحقق من PIN الحالي ثم حاول مجدداً.");
        }
        finally
        {
            SaveButton.IsEnabled = true;
        }
    }

    private void ShowError(string message)
    {
        StatusLabel.TextColor = Color.FromArgb("#B42318");
        StatusLabel.Text = message;
    }
}
