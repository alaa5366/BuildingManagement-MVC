using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class NotificationsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public NotificationsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Cards;
    }

    public ObservableCollection<NotificationCard> Cards { get; } = new();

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
            // The tab loads synchronously from the UI event; keep the HTTP call off the main thread.
            var page = await Task.Run(() => _api.GetNotificationsAsync(_token, 1, 50));
            Cards.Clear();
            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل الإشعارات.";
                return;
            }
            foreach (var item in page.Items) Cards.Add(new NotificationCard(item));
            SummaryLabel.Text = $"غير مقروء: {page.UnreadCount} • الإجمالي: {page.TotalItems}";
            MarkAllButton.IsVisible = page.UnreadCount > 0;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Notifications load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الإشعارات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnMarkAllClicked(object? sender, EventArgs e)
    {
        try
        {
            var marked = await Task.Run(() => _api.MarkAllNotificationsReadAsync(_token));
            if (marked is null)
            {
                await DisplayAlertAsync(MobileStrings.T("الإشعارات"), MobileStrings.T("تعذر تحديث حالة الإشعارات."), "حسناً");
                return;
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mark all notifications failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الإشعارات"), MobileStrings.T("تعذر تحديث حالة الإشعارات."), "حسناً");
        }
    }

    private async void OnMarkReadClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: NotificationCard card }) return;
        try
        {
            await Task.Run(() => _api.MarkNotificationReadAsync(_token, card.Id));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Mark notification failed: {ex}");
        }
    }
}

/// <summary>One notification row prepared for display.</summary>
public sealed class NotificationCard
{
    public NotificationCard(MobileNotificationDto item)
    {
        Id = item.Id;
        Title = item.Title;
        Body = item.Body;
        IsUnread = !item.IsRead;
        Meta = item.CreatedAtUtc.ToLocalTime().ToString("g") + (item.IsRead ? " • مقروء" : " • جديد");
    }

    public string Id { get; }
    public string Title { get; }
    public string Body { get; }
    public string Meta { get; }
    public bool IsUnread { get; }
}
