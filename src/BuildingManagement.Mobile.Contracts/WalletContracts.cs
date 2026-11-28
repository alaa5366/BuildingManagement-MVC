namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileWalletTransactionDto(
    string Id, string Type, string Status, decimal Amount, string Note, string CreatedAt);

public sealed record MobileWalletPendingDepositDto(
    string Id, string Number, decimal Amount, string Note, string Status, string CreatedAt);

public sealed record MobileResidentWalletResponse(
    decimal Balance,
    IReadOnlyList<MobileWalletTransactionDto> Transactions,
    IReadOnlyList<MobileWalletPendingDepositDto> PendingDeposits,
    int Page = 1,
    int PageSize = 20,
    int TotalTransactions = 0,
    bool HasMore = false);

public sealed record MobileAdminWalletResponse(
    string Period,
    decimal TotalWallet,
    decimal Collected,
    decimal Expenses,
    decimal Revenues,
    int PendingDeposits,
    int ResolvedDeposits,
    int ApartmentCount);
