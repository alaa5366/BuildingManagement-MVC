using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class FinancePage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private string _kind = "expense";
    private bool _canReadExpenses;
    private bool _canReadRevenues;
    private bool _canPost;
    private bool _canReverse;
    private bool _canManageCategories;
    private string _month = "";
    private IReadOnlyList<MobileFinanceCategoryDto> _categories = Array.Empty<MobileFinanceCategoryDto>();

    public FinancePage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<FinanceRow> Rows { get; } = new();

    private bool IsExpense => _kind == "expense";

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
            if (!string.Equals(_profile.Role, "admin", StringComparison.OrdinalIgnoreCase))
            {
                SummaryLabel.Text = "هذه الصفحة لمسؤول المبنى فقط.";
                Rows.Clear();
                return;
            }

            _canReadExpenses = _profile.Permissions.Contains("expense.read", StringComparer.OrdinalIgnoreCase);
            _canReadRevenues = _profile.Permissions.Contains("revenue.read", StringComparer.OrdinalIgnoreCase);
            _canManageCategories = _profile.Permissions.Contains("categories.manage", StringComparer.OrdinalIgnoreCase);
            if (!_canReadExpenses && !_canReadRevenues)
            {
                SummaryLabel.Text = "لا توجد صلاحية لعرض المصروفات أو الإيرادات.";
                Rows.Clear();
                return;
            }
            if (IsExpense && !_canReadExpenses) _kind = "revenue";
            if (!IsExpense && !_canReadRevenues) _kind = "expense";

            ExpensesTab.IsVisible = _canReadExpenses;
            RevenuesTab.IsVisible = _canReadRevenues;
            UpdateTabs();

            var page = IsExpense
                ? await Task.Run(() => _api.GetFinanceExpensesAsync(_token))
                : await Task.Run(() => _api.GetFinanceRevenuesAsync(_token));
            Rows.Clear();
            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل البيانات المالية.";
                return;
            }
            _month = page.Month;
            _categories = page.Categories;
            _canPost = _profile.Permissions.Contains(IsExpense ? "expense.post" : "revenue.post", StringComparer.OrdinalIgnoreCase);
            _canReverse = _profile.Permissions.Contains(IsExpense ? "expense.reverse" : "revenue.reverse", StringComparer.OrdinalIgnoreCase);
            AddButton.IsVisible = _canPost;
            AddButton.Text = IsExpense ? "إضافة مصروف" : "إضافة إيراد";
            CategoriesButton.IsVisible = _canManageCategories;

            var title = IsExpense ? "المصروفات" : "الإيرادات";
            SummaryLabel.Text = $"{title} • {_month} • الإجمالي: {page.Total.ToString("N2", CultureInfo.InvariantCulture)} • عدد الحركات: {page.Items.Count}";

            var categoryNames = _categories.ToDictionary(item => item.Id, item => item.Name, StringComparer.Ordinal);
            foreach (var item in page.Items)
                Rows.Add(new FinanceRow(item,
                    categoryNames.TryGetValue(item.CategoryId, out var name) ? name : "بدون تصنيف",
                    _canReverse));
            EmptyLabel.Text = $"لا توجد {title} مسجلة في هذه الفترة.";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Finance load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل البيانات المالية.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private void UpdateTabs()
    {
        ExpensesTab.BackgroundColor = IsExpense ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#105044");
        ExpensesTab.TextColor = IsExpense ? Color.FromArgb("#176B5B") : Color.FromArgb("#D5E6E1");
        RevenuesTab.BackgroundColor = IsExpense ? Color.FromArgb("#105044") : Color.FromArgb("#FFFFFF");
        RevenuesTab.TextColor = IsExpense ? Color.FromArgb("#D5E6E1") : Color.FromArgb("#176B5B");
    }

    private async void OnExpensesTabClicked(object? sender, EventArgs e)
    {
        _kind = "expense";
        UpdateTabs();
        await LoadAsync();
    }

    private async void OnRevenuesTabClicked(object? sender, EventArgs e)
    {
        _kind = "revenue";
        UpdateTabs();
        await LoadAsync();
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnAddClicked(object? sender, EventArgs e)
    {
        var activeCategories = _categories.Where(category => category.Active).ToArray();
        if (activeCategories.Length == 0)
        {
            await DisplayAlertAsync(IsExpense ? "المصروفات" : "الإيرادات", "لا توجد فئات مالية نشطة لهذا النوع.", "حسناً");
            return;
        }
        var names = activeCategories.Select(category => category.Name).ToArray();
        var selected = await DisplayActionSheetAsync(MobileStrings.T("اختر الفئة"), "إلغاء", null, names);
        var category = activeCategories.FirstOrDefault(item => item.Name == selected);
        if (category is null) return;
        var note = await DisplayPromptAsync(IsExpense ? "مصروف جديد" : "إيراد جديد", "وصف العملية");
        if (string.IsNullOrWhiteSpace(note)) return;
        var amountText = await DisplayPromptAsync(IsExpense ? "مصروف جديد" : "إيراد جديد", "المبلغ", keyboard: Keyboard.Numeric);
        if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            await DisplayAlertAsync(MobileStrings.T("المالية"), MobileStrings.T("أدخل مبلغاً صحيحاً أكبر من صفر."), "حسناً");
            return;
        }
        var date = await DisplayPromptAsync(MobileStrings.T("التاريخ"), MobileStrings.T("التاريخ YYYY-MM-DD"),
            initialValue: DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (string.IsNullOrWhiteSpace(date)) return;
        try
        {
            var request = new MobileFinanceRecordCreateRequest(_month, category.Id, note.Trim(), amount,
                date.Trim(), Guid.NewGuid().ToString("D"));
            var result = IsExpense
                ? await Task.Run(() => _api.CreateFinanceExpenseAsync(_token, request))
                : await Task.Run(() => _api.CreateFinanceRevenueAsync(_token, request));
            if (result is null) await DisplayAlertAsync(MobileStrings.T("المالية"), MobileStrings.T("تعذر حفظ العملية."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create finance record failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("المالية"), MobileStrings.T("تعذر حفظ العملية."), "حسناً");
        }
    }

    private async void OnReverseClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: FinanceRow row }) return;
        var reason = await DisplayPromptAsync(MobileStrings.T("عكس القيد"), MobileStrings.T("سبب العكس"));
        if (string.IsNullOrWhiteSpace(reason)) return;
        try
        {
            var request = new MobileFinanceRecordReverseRequest(reason.Trim(), Guid.NewGuid().ToString("D"));
            var result = IsExpense
                ? await Task.Run(() => _api.ReverseFinanceExpenseAsync(_token, row.Id, request))
                : await Task.Run(() => _api.ReverseFinanceRevenueAsync(_token, row.Id, request));
            if (result is null) await DisplayAlertAsync(MobileStrings.T("عكس القيد"), MobileStrings.T("تعذر عكس القيد."), "حسناً");
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Reverse finance failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("عكس القيد"), MobileStrings.T("تعذر عكس القيد."), "حسناً");
        }
    }

    // ---------------- Categories ----------------
    private async void OnCategoriesClicked(object? sender, EventArgs e)
    {
        if (!_canManageCategories) return;
        try
        {
            var categories = await LoadCategoriesAsync();
            if (categories is null) return;
            var names = categories.Select(item => $"{item.Name} {(item.Active ? "" : "(متوقفة)")}").ToArray();
            var selectedLabel = await DisplayActionSheetAsync(
                IsExpense ? "فئات المصروفات" : "فئات الإيرادات", "إرجاع", "➕ إضافة فئة", names);
            if (selectedLabel == "➕ إضافة فئة")
            {
                await AddCategoryAsync();
                return;
            }
            var index = Array.IndexOf(names, selectedLabel);
            if (index < 0) return;
            await ManageCategoryAsync(categories[index], categories);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Categories failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الفئات المالية"), MobileStrings.T("تعذر تنفيذ العملية."), "حسناً");
        }
    }

    private async Task<IReadOnlyList<MobileFinanceCategoryDto>?> LoadCategoriesAsync()
    {
        var result = await Task.Run(() => _api.GetFinanceCategoriesAsync(_token));
        if (result is null) throw new InvalidOperationException("تعذر قراءة فئات المبنى.");
        var propertyName = IsExpense ? "expenses" : "revenues";
        if (!result.Value.TryGetProperty(propertyName, out var array) || array.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("تعذر قراءة فئات المبنى.");
        return array.EnumerateArray().Select(item => new MobileFinanceCategoryDto(
            item.TryGetProperty("id", out var id) ? id.GetString() ?? "" : "",
            item.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
            item.TryGetProperty("color", out var color) ? color.GetString() ?? "#888888" : "#888888",
            item.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.True,
            item.TryGetProperty("order", out var order) && order.TryGetInt32(out var orderValue) ? orderValue : 0
        )).Where(item => !string.IsNullOrWhiteSpace(item.Id)).OrderBy(item => item.Order).ToList();
    }

    private async Task AddCategoryAsync()
    {
        var name = await DisplayPromptAsync(MobileStrings.T("فئة جديدة"), MobileStrings.T("اسم الفئة"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var color = await DisplayPromptAsync(MobileStrings.T("فئة جديدة"), MobileStrings.T("لون الفئة بصيغة #RRGGBB (اختياري)"), initialValue: "#888888");
        if (color is null) return;
        var created = await Task.Run(() => _api.CreateFinanceCategoryAsync(_token, IsExpense, name.Trim(), color));
        if (created is null) throw new InvalidOperationException("تعذر إنشاء الفئة.");
        await DisplayAlertAsync(MobileStrings.T("الفئات المالية"), MobileStrings.T("تم إنشاء الفئة."), "حسناً");
    }

    private async Task ManageCategoryAsync(MobileFinanceCategoryDto category, IReadOnlyList<MobileFinanceCategoryDto> categories)
    {
        var action = await DisplayActionSheetAsync(category.Name, "إلغاء", null,
            "تعديل الاسم واللون والحالة", "حذف أو إيقاف الفئة", "تحريك لأعلى", "تحريك لأسفل");
        switch (action)
        {
            case "تعديل الاسم واللون والحالة":
            {
                var name = await DisplayPromptAsync(MobileStrings.T("تعديل الفئة"), MobileStrings.T("اسم الفئة"), initialValue: category.Name);
                if (string.IsNullOrWhiteSpace(name)) return;
                var color = await DisplayPromptAsync(MobileStrings.T("تعديل الفئة"), MobileStrings.T("اللون بصيغة #RRGGBB"), initialValue: category.Color);
                if (color is null) return;
                var state = await DisplayActionSheetAsync(MobileStrings.T("حالة الفئة"), "إلغاء", null, "نشطة", "متوقفة");
                if (state is not ("نشطة" or "متوقفة")) return;
                var updated = await Task.Run(() => _api.UpdateFinanceCategoryAsync(_token, category.Id,
                    IsExpense, name.Trim(), color, state == "نشطة"));
                if (!updated) throw new InvalidOperationException("تعذر تحديث الفئة.");
                break;
            }
            case "حذف أو إيقاف الفئة":
            {
                var confirmed = await DisplayAlertAsync("حذف الفئة",
                    "إذا كانت الفئة مستخدمة في عمليات سابقة فسيتم إيقافها مع الاحتفاظ بالسجلات التاريخية. إذا لم تكن مستخدمة فسيتم حذفها. متابعة؟",
                    "متابعة", "إلغاء");
                if (!confirmed) return;
                if (!await Task.Run(() => _api.DeleteFinanceCategoryAsync(_token, category.Id, IsExpense)))
                    throw new InvalidOperationException("تعذر حذف أو إيقاف الفئة.");
                await DisplayAlertAsync(MobileStrings.T("الفئات المالية"), MobileStrings.T("تم تنفيذ الإجراء مع الحفاظ على العمليات التاريخية."), "حسناً");
                break;
            }
            case "تحريك لأعلى":
            case "تحريك لأسفل":
            {
                var ids = categories.Select(item => item.Id).ToList();
                var index = ids.IndexOf(category.Id);
                var swap = action == "تحريك لأعلى" ? index - 1 : index + 1;
                if (index < 0 || swap < 0 || swap >= ids.Count) return;
                (ids[swap], ids[index]) = (ids[index], ids[swap]);
                if (!await Task.Run(() => _api.ReorderFinanceCategoriesAsync(_token, IsExpense, ids)))
                    throw new InvalidOperationException("تعذر تغيير ترتيب الفئات.");
                break;
            }
        }
    }
}

/// <summary>One finance ledger row.</summary>
public sealed class FinanceRow
{
    public FinanceRow(MobileFinanceItemDto item, string category, bool canReverse)
    {
        Id = item.Id;
        Title = item.Note;
        Category = category;
        Amount = item.Amount.ToString("N2", CultureInfo.InvariantCulture);
        AmountColor = item.Amount < 0 ? "#B42318" : "#176B5B";
        Date = item.Date;
        CanReverse = canReverse;
    }

    public string Id { get; }
    public string Title { get; }
    public string Category { get; }
    public string Amount { get; }
    public string AmountColor { get; }
    public string Date { get; }
    public bool CanReverse { get; }
}
