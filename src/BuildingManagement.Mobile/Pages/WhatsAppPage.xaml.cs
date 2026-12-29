using System.Collections.ObjectModel;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class WhatsAppPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private bool _canConfigure;
    private bool _canGenerate;
    private IReadOnlyList<MobileWhatsAppApartmentDto> _apartments = Array.Empty<MobileWhatsAppApartmentDto>();

    public WhatsAppPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<WhatsAppTemplateRow> Rows { get; } = new();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        MobileTextLocalizer.Apply(this);
        await LoadTemplatesAsync();
    }

    private async Task LoadTemplatesAsync()
    {
        try
        {
            _token = await MobileSessionStorage.GetAccessTokenAsync() ?? "";
            if (string.IsNullOrWhiteSpace(_token)) throw new UnauthorizedAccessException();
            var profile = await _api.GetMeAsync(_token);
            if (profile is null) throw new UnauthorizedAccessException();
            _canConfigure = profile.Permissions.Contains("integration.whatsapp.send", StringComparer.OrdinalIgnoreCase) && profile.Permissions.Contains("integration.whatsapp.configure", StringComparer.OrdinalIgnoreCase);
            _canGenerate = profile.Permissions.Contains("integration.whatsapp.send", StringComparer.OrdinalIgnoreCase);
            AddTemplateButton.IsVisible = _canConfigure;
            InvoiceWhatsAppButton.IsVisible = _canGenerate;

            var page = await _api.GetWhatsAppTemplatesAsync(_token);
            Rows.Clear();
            if (page is null)
            {
                SummaryLabel.Text = MobileStrings.T("تعذر تحميل قوالب واتساب.");
                return;
            }

            _apartments = page.Apartments ?? Array.Empty<MobileWhatsAppApartmentDto>();
            SummaryLabel.Text = string.Format(MobileStrings.T("قوالب واتساب: {0} • الشقق المتاحة: {1}"), page.Templates.Count, _apartments.Count);
            foreach (var template in page.Templates)
                Rows.Add(new WhatsAppTemplateRow(template, _canConfigure, _canGenerate));
            EmptyLabel.Text = MobileStrings.T("لا توجد قوالب متاحة.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"WhatsApp load failed: {ex}");
            SummaryLabel.Text = MobileStrings.T("تعذر تحميل قوالب واتساب.");
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadTemplatesAsync();

    private async void OnAddClicked(object? sender, EventArgs e) => await EditTemplateAsync(null);

    private async void OnEditClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: WhatsAppTemplateRow row } || !row.CanEdit) return;
        await EditTemplateAsync(row);
    }

    private async Task EditTemplateAsync(WhatsAppTemplateRow? row)
    {
        var name = await DisplayPromptAsync(row is null ? MobileStrings.T("إضافة قالب") : MobileStrings.T("تعديل قالب"),
            MobileStrings.T("اسم القالب"), initialValue: row?.Name ?? "");
        if (string.IsNullOrWhiteSpace(name)) return;
        var message = await DisplayPromptAsync(MobileStrings.T("نص القالب"),
            MobileStrings.T("اكتب نص الرسالة. المتغيرات المتاحة: {owner} {building} {apt} {month} {amount} {note} {share} {message}"),
            initialValue: row?.Message ?? "", maxLength: 4000);
        if (string.IsNullOrWhiteSpace(message)) return;

        Guid? id = null;
        if (row is not null && row.Id.StartsWith("saved:", StringComparison.Ordinal) &&
            Guid.TryParse(row.Id["saved:".Length..], out var parsed))
            id = parsed;
        try
        {
            var result = await _api.SaveWhatsAppTemplateAsync(_token,
                new MobileWhatsAppSaveTemplateRequest(name.Trim(), message.Trim(), id));
            if (result is null) throw new InvalidOperationException("Template save failed.");
            await LoadTemplatesAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Save WhatsApp template failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("قوالب واتساب"), MobileStrings.T("تعذر حفظ القالب. تأكد من صلاحية الإعدادات وأن الاسم والنص صحيحان."), "حسناً");
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: WhatsAppTemplateRow row } || !row.CanEdit ||
            !row.Id.StartsWith("saved:", StringComparison.Ordinal) ||
            !Guid.TryParse(row.Id["saved:".Length..], out var id)) return;
        if (!await DisplayAlertAsync(MobileStrings.T("حذف قالب"), string.Format(MobileStrings.T("هل تريد حذف القالب «{0}»؟"), row.Name), MobileStrings.T("حذف"), MobileStrings.T("إلغاء"))) return;
        try
        {
            await _api.DeleteWhatsAppTemplateAsync(_token, id);
            await LoadTemplatesAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete WhatsApp template failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("قوالب واتساب"), "تعذر حذف القالب.", "حسناً");
        }
    }

    private async void OnInvoiceClicked(object? sender, EventArgs e)
    {
        if (!_canGenerate || _apartments.Count == 0) return;
        var choices = _apartments.Select(a => $"{a.Number} • {a.Owner}").ToArray();
        var selected = await DisplayActionSheetAsync(MobileStrings.T("اختر الشقة لإشعار الفاتورة"), MobileStrings.T("إلغاء"), null, choices);
        var index = Array.IndexOf(choices, selected);
        if (index < 0) return;
        var month = await DisplayPromptAsync(MobileStrings.T("إشعار الفاتورة"), MobileStrings.T("الشهر بصيغة YYYY-MM"), initialValue: DateTime.Now.ToString("yyyy-MM"));
        if (string.IsNullOrWhiteSpace(month)) return;
        try
        {
            var result = await _api.GenerateInvoiceWhatsAppDraftAsync(_token,
                new MobileInvoiceWhatsAppRequest(_apartments[index].Id, month.Trim()));
            if (result is null) throw new InvalidOperationException("Invoice WhatsApp draft failed.");
            await DisplayAlertAsync(MobileStrings.T("إشعار الفاتورة"), result.Message, MobileStrings.T("مراجعة"));
            if (await DisplayAlertAsync(MobileStrings.T("فتح WhatsApp"), MobileStrings.T("تم تجهيز المسودة فقط. هل تريد فتح WhatsApp لمراجعتها وإرسالها؟"), MobileStrings.T("فتح WhatsApp"), MobileStrings.T("لاحقاً")))
                await Launcher.Default.OpenAsync(new Uri(result.WhatsAppLink));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Invoice WhatsApp draft failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("إشعار الفاتورة"), MobileStrings.T("تعذر إنشاء إشعار الفاتورة. تحقق من رقم الهاتف والفترة المالية والصلاحيات."), "حسناً");
        }
    }
    private async void OnGenerateClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: WhatsAppTemplateRow row } || !row.CanGenerate) return;
        if (_apartments.Count == 0)
        {
            await DisplayAlertAsync("واتساب", MobileStrings.T("لا توجد شقق نشطة متاحة لإرسال رسالة إليها."), "حسناً");
            return;
        }
        var choices = _apartments.Select(a => $"{a.Number} • {a.Owner}").ToArray();
        var selected = await DisplayActionSheetAsync(MobileStrings.T("اختر الشقة"), MobileStrings.T("إلغاء"), null, choices);
        var index = Array.IndexOf(choices, selected);
        if (index < 0) return;
        var apartment = _apartments[index];

        var amount = await DisplayPromptAsync(MobileStrings.T("بيانات الرسالة"), MobileStrings.T("المبلغ (اختياري)"));
        if (amount is null) return;
        var note = await DisplayPromptAsync(MobileStrings.T("بيانات الرسالة"), MobileStrings.T("ملاحظة (اختياري)"));
        if (note is null) return;
        var share = await DisplayPromptAsync(MobileStrings.T("بيانات الرسالة"), MobileStrings.T("نصيب الشقة (اختياري)"));
        if (share is null) return;
        var message = await DisplayPromptAsync(MobileStrings.T("بيانات الرسالة"), MobileStrings.T("رسالة إضافية (اختياري)"));
        if (message is null) return;

        try
        {
            var result = await _api.GenerateWhatsAppDraftAsync(_token,
                new MobileWhatsAppGenerateRequest(apartment.Id, row.Id, amount, note, share, message));
            if (result is null) throw new InvalidOperationException("WhatsApp draft generation failed.");
            await DisplayAlertAsync(MobileStrings.T("مسودة WhatsApp"), result.Message, MobileStrings.T("مراجعة"));
            if (await DisplayAlertAsync(MobileStrings.T("فتح WhatsApp"),
                MobileStrings.T("تم تجهيز المسودة فقط. لن يتم إرسال الرسالة تلقائياً. هل تريد فتح WhatsApp لمراجعتها وإرسالها؟"),
                MobileStrings.T("فتح WhatsApp"), MobileStrings.T("لاحقاً")))
                await Launcher.Default.OpenAsync(new Uri(result.WhatsAppLink));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Generate WhatsApp draft failed: {ex}");
            await DisplayAlertAsync("واتساب", MobileStrings.T("تعذر إنشاء مسودة الرسالة. تحقق من رقم هاتف الشقة والقالب والصلاحيات."), "حسناً");
        }
    }
}

/// <summary>One WhatsApp template with role-aware actions.</summary>
public sealed class WhatsAppTemplateRow(MobileWhatsAppTemplateDto template, bool canConfigure, bool canGenerate)
{
    public string Id => template.Id;
    public string Name => template.Name;
    public string Message => template.Message;
    public bool Active => template.Active;
    public bool IsSaved => Id.StartsWith("saved:", StringComparison.Ordinal);
    public string ActiveStatus => Active ? "نشط" : "غير نشط";
    public string ActiveColor => Active ? "#176B5B" : "#B42318";
    public bool CanEdit => canConfigure && IsSaved;
    public bool CanGenerate => canGenerate;
}
