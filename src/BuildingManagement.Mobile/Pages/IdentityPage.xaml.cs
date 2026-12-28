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

    private async void OnCreatePersonClicked(object? sender, EventArgs e)
    {
        var displayName = await DisplayPromptAsync("إضافة هوية", "اسم العرض:", "حفظ", "إلغاء");
        if (string.IsNullOrWhiteSpace(displayName)) return;
        var legalName = await DisplayPromptAsync("إضافة هوية", "الاسم القانوني (اختياري):", "التالي", "تخطي");
        var phone = await DisplayPromptAsync("إضافة هوية", "رقم الهاتف (اختياري):", "التالي", "تخطي");
        var email = await DisplayPromptAsync("إضافة هوية", "البريد الإلكتروني (اختياري):", "حفظ", "تخطي");

        try
        {
            var request = new MobileIdentityPersonMutationRequest(displayName.Trim(), legalName, phone, email);
            if (!await _api.CreateIdentityPersonAsync(_token, request))
            {
                await DisplayAlertAsync("إضافة الهوية", "تعذر إنشاء الهوية. راجع صلاحيات الحساب والبيانات.", "حسناً");
                return;
            }
            await DisplayAlertAsync("إضافة الهوية", "تم إنشاء سجل الهوية.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create identity failed: {ex}");
            await DisplayAlertAsync("إضافة الهوية", "حدث خطأ أثناء إنشاء الهوية.", "حسناً");
        }
    }

    private async void OnEditPersonClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: IdentityPersonRow row }) return;
        var displayName = await DisplayPromptAsync("تعديل الهوية", "اسم العرض:", "حفظ", "إلغاء", initialValue: row.DisplayName);
        if (string.IsNullOrWhiteSpace(displayName)) return;
        var legalName = await DisplayPromptAsync("تعديل الهوية", "الاسم القانوني:", "التالي", "تخطي", initialValue: row.LegalName ?? "");
        var phone = await DisplayPromptAsync("تعديل الهوية", "رقم الهاتف:", "التالي", "تخطي", initialValue: row.Phone ?? "");
        var email = await DisplayPromptAsync("تعديل الهوية", "البريد الإلكتروني:", "حفظ", "تخطي", initialValue: row.Email ?? "");

        try
        {
            var request = new MobileIdentityPersonMutationRequest(displayName.Trim(), legalName, phone, email);
            if (!await _api.UpdateIdentityPersonAsync(_token, row.PersonId, request))
            {
                await DisplayAlertAsync("تعديل الهوية", "تعذر حفظ التعديلات. راجع صلاحيات الحساب والبيانات.", "حسناً");
                return;
            }
            await DisplayAlertAsync("تعديل الهوية", "تم تحديث بيانات الهوية.", "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Update identity failed: {ex}");
            await DisplayAlertAsync("تعديل الهوية", "حدث خطأ أثناء حفظ التعديلات.", "حسناً");
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => _ = LoadAsync();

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
    public Action<IdentityPersonRow> OnArchive => onArchive;
}
