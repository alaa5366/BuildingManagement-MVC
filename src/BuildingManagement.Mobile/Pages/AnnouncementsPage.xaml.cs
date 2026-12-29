using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class AnnouncementsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private bool IsResident => string.Equals(_profile?.Role, "resident", StringComparison.OrdinalIgnoreCase);
    private bool IsAdmin => string.Equals(_profile?.Role, "admin", StringComparison.OrdinalIgnoreCase);

    public AnnouncementsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<AnnouncementRow> Rows { get; } = new();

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

            ComposerCard.IsVisible = IsAdmin &&
                _profile.Permissions.Contains("notification.dispatch", StringComparer.OrdinalIgnoreCase);

            Rows.Clear();
            if (IsResident)
            {
                var page = await Task.Run(() => _api.GetAnnouncementsAsync(_token, 1, 50));
                if (page is null)
                {
                    SummaryLabel.Text = "تعذر تحميل الإعلانات.";
                    return;
                }
                foreach (var item in page.Items) Rows.Add(new AnnouncementRow(item));
                SummaryLabel.Text = $"غير مقروء: {page.UnreadCount} • الإجمالي: {page.TotalItems}";
            }
            else if (IsAdmin)
            {
                SummaryLabel.Text = "اكتب الإعلان وانشره لكل الشقق النشطة.";
            }
            else
            {
                SummaryLabel.Text = "الإعلانات متاحة للسكان ومسؤولي العمارة.";
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Announcements load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الإعلانات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnMarkReadClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: AnnouncementRow row }) return;
        try
        {
            var marked = await Task.Run(() => _api.MarkNotificationReadAsync(_token, row.Id));
            if (!marked)
            {
                await DisplayAlertAsync(MobileStrings.T("الإعلانات"),
                    MobileStrings.T("تعذر تحديث حالة قراءة الإعلان."), "حسناً");
                return;
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mark announcement failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الإعلانات"),
                MobileStrings.T("تعذر تحديث حالة قراءة الإعلان."), "حسناً");
        }
    }

    private async void OnPublishClicked(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TitleEntry.Text) || string.IsNullOrWhiteSpace(BodyEditor.Text))
        {
            await DisplayAlertAsync(MobileStrings.T("بيانات مطلوبة"), MobileStrings.T("اكتب العنوان ومحتوى الإعلان."), "حسناً");
            return;
        }
        try
        {
            var result = await Task.Run(() => _api.CreateAnnouncementAsync(
                _token, new MobileAnnouncementCreateRequest(TitleEntry.Text.Trim(), BodyEditor.Text.Trim())));
            await DisplayAlertAsync("الإعلانات",
                result is null ? "تعذر نشر الإعلان." : $"تم إرسال الإعلان إلى {result.RecipientCount} شقة.", "حسناً");
            if (result is not null) TitleEntry.Text = BodyEditor.Text = "";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Publish announcement failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الإعلانات"), MobileStrings.T("تعذر نشر الإعلان."), "حسناً");
        }
    }
}

/// <summary>One announcement prepared for display.</summary>
public sealed class AnnouncementRow
{
    public AnnouncementRow(MobileNotificationDto item)
    {
        Id = item.Id;
        Title = item.Title;
        Body = item.Body;
        IsUnread = !item.IsRead;
        Meta = item.CreatedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm") + (item.IsRead ? " • مقروء" : " • جديد");
    }

    public string Id { get; }
    public string Title { get; }
    public string Body { get; }
    public string Meta { get; }
    public bool IsUnread { get; }
}
