namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileDepositCreateRequest(decimal Amount, string? Note, string Month, string CommandId);
public sealed record MobileDepositCreatedResponse(string Id, string Status, decimal Amount, string CurrencyCode, string Month);
public sealed record MobilePendingDepositDto(string Id, string ApartmentId, int ApartmentNumber, string ApartmentLabel, decimal Amount, string CurrencyCode, string Note, DateTimeOffset SubmittedAtUtc, string Month, bool HasReceipt);
public sealed record MobilePendingDepositsResponse(IReadOnlyList<MobilePendingDepositDto> Items, int TotalCount);
public sealed record MobileDepositConfirmResponse(string DepositId, string LedgerTransactionId, string Status);
public sealed record MobileDepositCancelRequest(string Reason);
public sealed record MobileInvoiceIssueRequest(string Month);
public sealed record MobileInvoiceResponse(string InvoiceNumber, string IssueDate, string BuildingName, string BuildingNumber, string ApartmentNumber, string Month, string CurrencyCode, decimal PreviousBalance, decimal Deposits, decimal MonthlyFee, decimal Expenses, decimal Revenues, decimal CurrentBalance, string QrPayload);
public sealed record MobilePollOptionDto(string Id, string Text, int VoteCount);
public sealed record MobilePollDto(string Id, string Question, string Description, IReadOnlyList<MobilePollOptionDto> Options, string CreatedAt, string? Deadline, bool Closed, int TotalVotes, bool HasVoted);
public sealed record MobilePollsResponse(IReadOnlyList<MobilePollDto> Items, int TotalCount, int CurrentPage, int PageSize);
public sealed record MobilePollVoteRequest(string OptionId);
public sealed record MobilePollCreateRequest(string Question, string? Description, IReadOnlyList<string> Options, string? Deadline);
public sealed record MobilePollStatusRequest(bool Closed);
