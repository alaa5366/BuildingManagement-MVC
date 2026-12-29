using System.Collections.ObjectModel;
using System.Globalization;
using BuildingManagement.Mobile.Contracts;
using BuildingManagement.Mobile.Services;

namespace BuildingManagement.Mobile.Pages;

public partial class PollsPage : ContentPage
{
    private readonly MobileApiClient _api;
    private string _token = "";
    private MobileMeResponse? _profile;
    private bool IsResident => string.Equals(_profile?.Role, "resident", StringComparison.OrdinalIgnoreCase);
    private bool IsAdmin => string.Equals(_profile?.Role, "admin", StringComparison.OrdinalIgnoreCase);
    private bool CanManage => IsAdmin &&
        _profile?.Permissions.Contains("polls.manage", StringComparer.OrdinalIgnoreCase) == true;

    public PollsPage(MobileApiClient api)
    {
        InitializeComponent();
        _api = api;
        ItemsView.ItemsSource = Rows;
    }

    public ObservableCollection<PollRow> Rows { get; } = new();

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
            CreateButton.IsVisible = CanManage;

            var page = await Task.Run(() => _api.GetPollsAsync(_token));
            Rows.Clear();
            if (page is null)
            {
                SummaryLabel.Text = "تعذر تحميل الاستطلاعات.";
                return;
            }
            foreach (var poll in page.Items) Rows.Add(new PollRow(poll, CanManage, IsResident));
            SummaryLabel.Text = $"إجمالي الاستطلاعات: {page.TotalCount}   •   المعروض: {page.Items.Count}";
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Polls load failed: {ex}");
            SummaryLabel.Text = "تعذر تحميل الاستطلاعات.";
        }
        finally
        {
            Refresh.IsRefreshing = false;
        }
    }

    private async void OnRefreshing(object? sender, EventArgs e) => await LoadAsync();

    private async void OnCreateClicked(object? sender, EventArgs e)
    {
        var question = await DisplayPromptAsync(MobileStrings.T("استطلاع جديد"), MobileStrings.T("السؤال"));
        if (string.IsNullOrWhiteSpace(question)) return;
        var optionsText = await DisplayPromptAsync(MobileStrings.T("استطلاع جديد"), MobileStrings.T("الاختيارات مفصولة بفواصل"));
        var options = (optionsText ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (options.Length < 2) return;
        var description = await DisplayPromptAsync(MobileStrings.T("استطلاع جديد"), MobileStrings.T("وصف (اختياري)"));
        var deadlineInput = await DisplayPromptAsync(MobileStrings.T("استطلاع جديد"), MobileStrings.T("آخر موعد للتصويت بصيغة YYYY-MM-DD (اختياري)"));
        string? deadline = null;
        if (!string.IsNullOrWhiteSpace(deadlineInput))
        {
            if (!DateOnly.TryParseExact(deadlineInput, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                await DisplayAlertAsync(MobileStrings.T("استطلاع جديد"), MobileStrings.T("صيغة الموعد غير صحيحة. استخدم YYYY-MM-DD."), "حسناً");
                return;
            }
            deadline = deadlineInput;
        }
        try
        {
            await Task.Run(() => _api.CreatePollAsync(_token,
                new MobilePollCreateRequest(question, description, options, deadline)));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Create poll failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("استطلاع جديد"), MobileStrings.T("تعذر إنشاء الاستطلاع."), "حسناً");
        }
    }

    private async void OnVoteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PollOptionRow option }) return;
        try
        {
            await Task.Run(() => _api.VoteAsync(_token, option.PollId, option.OptionId));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Vote failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("التصويت"), MobileStrings.T("تعذر تسجيل الصوت أو سبق التصويت في هذا الاستطلاع."), "حسناً");
        }
    }

    private async void OnToggleClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PollRow row }) return;
        try
        {
            await Task.Run(() => _api.SetPollClosedAsync(_token, row.Id, !row.Closed));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Toggle poll failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الاستطلاعات"),
                MobileStrings.T("تعذر تغيير حالة الاستطلاع. تحقق من الصلاحيات وحالة الاستطلاع."), "حسناً");
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: PollRow row }) return;
        var confirm = await DisplayAlertAsync("حذف الاستطلاع",
            "يمكن حذف الاستطلاع فقط قبل تسجيل أي تصويت أو إجراء دورة حياة عليه. هل تريد المتابعة؟",
            "حذف", "إلغاء");
        if (!confirm) return;
        try
        {
            var result = await Task.Run(() => _api.DeletePollAsync(_token, row.Id));
            if (result is null)
            {
                await DisplayAlertAsync(MobileStrings.T("الاستطلاعات"), MobileStrings.T("تعذر حذف الاستطلاع؛ قد يكون عليه تصويت أو سجل سابق."), "حسناً");
                return;
            }
            await LoadAsync();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Delete poll failed: {ex}");
            await DisplayAlertAsync(MobileStrings.T("الاستطلاعات"),
                MobileStrings.T("تعذر حذف الاستطلاع. قد يكون عليه تصويت أو سجل سابق."), "حسناً");
        }
    }
}

/// <summary>One poll prepared for display.</summary>
public sealed class PollRow
{
    public PollRow(MobilePollDto poll, bool canManage, bool isResident)
    {
        Id = poll.Id;
        Closed = poll.Closed;
        Question = poll.Question;
        Description = poll.Description;
        Meta = $"الأصوات: {poll.TotalVotes}  •  {(poll.Closed ? "مغلق" : "مفتوح")}" + (string.IsNullOrWhiteSpace(poll.Deadline) ? "" : $"  •  الموعد: {poll.Deadline}");
        Options = poll.Options
            .Select(option => new PollOptionRow(poll, option, isResident && !poll.HasVoted && !poll.Closed))
            .ToList();
        CanToggle = canManage;
        ToggleText = poll.Closed ? "إعادة فتح" : "إغلاق";
        CanDelete = canManage && poll.TotalVotes == 0;
    }

    public string Id { get; }
    public bool Closed { get; }
    public string Question { get; }
    public string Description { get; }
    public string Meta { get; }
    public IReadOnlyList<PollOptionRow> Options { get; }
    public string ToggleText { get; }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool CanToggle { get; }
    public bool CanDelete { get; }
    public bool HasAdminActions => CanToggle || CanDelete;
}

/// <summary>One poll option with its vote count.</summary>
public sealed class PollOptionRow
{
    public PollOptionRow(MobilePollDto poll, MobilePollOptionDto option, bool canVote)
    {
        PollId = poll.Id;
        OptionId = option.Id;
        Summary = $"{option.Text} ({option.VoteCount})";
        CanVote = canVote;
    }

    public string PollId { get; }
    public string OptionId { get; }
    public string Summary { get; }
    public bool CanVote { get; }
}
