using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class IdentityPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";

    public IdentityPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<IdentityPersonRow> Rows { get; } = new();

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

            var search = SearchBar.Text?.Trim();
            var page = await Task.Run(() => _api.GetIdentityPageAsync(_token, search));
            Rows.Clear();

            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل قائمة الشخصيات.";
                return;
            }

            SummaryLabel.Text = $"الشخصيات • العدد: {page.People.Count}";

            foreach (var person in page.People)
                Rows.Add(new IdentityPersonRow(person, _ => { }));

            EmptyLabel.Text = "لا توجد شخصيات مسجلة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Identity load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل قائمة الشخصيات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => LoadAsync();

    private async void OnArchiveToggled(object? sender, ToggledEventArgs e)
    {
        if (sender is not Switch { BindingContext: IdentityPersonRow row }) return;

        try
        {
            var ok = await Task.Run(() =>
                _api.SetPersonArchivedAsync(_token, row.PersonId, e.Value));
            if (!ok)
            {
                await DisplayAlertAsync("تعديل حالة الشخص", "تعذر تعديل حالة الشخص.", "حسناً");
                row.IsArchived = !e.Value; // revert
            }
            else
            {
                await LoadAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Archive person failed: {ex}");
            row.IsArchived = !e.Value; // revert
            await DisplayAlertAsync("تعديل حالة الشخص", "حدث خطأ أثناء التنفيذ.", "حسناً");
        }
    }

    private new Task DisplayAlertAsync(string title, string message, string cancel) =>
        base.DisplayAlert(title, message, cancel);
}

/// <summary>One identity person row.</summary>
public sealed class IdentityPersonRow(MobileIdentityPersonDto person, Action<IdentityPersonRow> onArchive)
{
    public string PersonId => person.PersonId;
    public string DisplayName => person.DisplayName;
    public string? LegalName => person.LegalName;
    public string? Phone => person.Phone;
    public string? Email => person.Email;
    public bool IsArchived { get; set; } = person.IsArchived;
    public string ArchivalStatus => IsArchived ? "مؤرشف" : "نشط";
    public string ArchivalColor => IsArchived ? "#B42318" : "#176B5B";
    public string CreatedAt => person.CreatedAt?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "";
    public Action<IdentityPersonRow> OnArchive => onArchive;
}
