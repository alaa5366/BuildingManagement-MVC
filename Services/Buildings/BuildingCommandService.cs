namespace BuildingManagementMvc.Services;

/// <summary>Validated input for creating a building.</summary>
/// <param name="Name">Building name.</param>
/// <param name="BuildingNumber">Optional explicit number (BLD-###).</param>
/// <param name="AdminPin">Initial administrator PIN.</param>
/// <param name="AdminWhatsapp">Administrator WhatsApp number.</param>
/// <param name="LogoUrl">Optional logo URL.</param>
/// <param name="AddDefaultExpenseCategories">Whether to seed default expense categories.</param>
/// <param name="AddDefaultRevenueCategories">Whether to seed default revenue categories.</param>
public sealed record BuildingCreateCommand(
    string Name,
    string? BuildingNumber,
    string AdminPin,
    string AdminWhatsapp,
    string? LogoUrl,
    bool AddDefaultExpenseCategories,
    bool AddDefaultRevenueCategories);

/// <summary>Validated input for updating a building.</summary>
/// <param name="Id">Building identifier.</param>
/// <param name="Name">Building name.</param>
/// <param name="BuildingNumber">Optional explicit number (BLD-###).</param>
/// <param name="AdminWhatsapp">Administrator WhatsApp number.</param>
/// <param name="LogoUrl">Optional logo URL.</param>
public sealed record BuildingUpdateCommand(
    string Id,
    string Name,
    string? BuildingNumber,
    string? AdminWhatsapp,
    string? LogoUrl);

/// <summary>Outcome of a building command.</summary>
public enum BuildingCommandOutcome
{
    /// <summary>The input failed validation or the building could not be changed.</summary>
    ValidationFailed,
    /// <summary>The building was created.</summary>
    Created,
    /// <summary>The building was updated.</summary>
    Updated
}

/// <summary>Result of a building command.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Error">The user-facing error when validation failed.</param>
/// <param name="BuildingId">The affected building identifier.</param>
/// <param name="BuildingNumber">The affected building number.</param>
public sealed record BuildingCommandResult(
    BuildingCommandOutcome Outcome,
    string? Error = null,
    string? BuildingId = null,
    string? BuildingNumber = null)
{
    /// <summary>Creates a validation-failure result.</summary>
    public static BuildingCommandResult Invalid(string error) =>
        new(BuildingCommandOutcome.ValidationFailed, error);
}

/// <summary>
/// Validates and executes building create/update commands, so the controller only
/// maps the result to model state and redirects.
/// </summary>
public sealed class BuildingCommandService
{
    private readonly BuildingsService _buildings;

    /// <summary>Initializes a new instance of the <see cref="BuildingCommandService"/> class.</summary>
    public BuildingCommandService(BuildingsService buildings) => _buildings = buildings;

    /// <summary>Validates the command and creates the building.</summary>
    public async Task<BuildingCommandResult> CreateAsync(BuildingCreateCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Name) || command.Name.Length < 2 || command.Name.Length > 100)
            return BuildingCommandResult.Invalid(Loc.T("Building_Name_Is_Required_2_To"));

        if (string.IsNullOrWhiteSpace(command.AdminPin) || command.AdminPin.Length is < 6 or > 12 || !command.AdminPin.All(char.IsDigit))
            return BuildingCommandResult.Invalid(Loc.T("PIN_Must_Be_6_To_12_Digits"));

        if (string.IsNullOrWhiteSpace(command.AdminWhatsapp))
            return BuildingCommandResult.Invalid(Loc.T("Admin_WhatsApp_Number_Is_Required"));

        var phoneClean = command.AdminWhatsapp.Replace("+", "").Trim();
        if (!phoneClean.All(char.IsDigit) || phoneClean.Length < 7)
            return BuildingCommandResult.Invalid(Loc.T("Admin_WhatsApp_Number_Is_Invalid_Digits"));

        if (!string.IsNullOrWhiteSpace(command.BuildingNumber) &&
            !System.Text.RegularExpressions.Regex.IsMatch(command.BuildingNumber.Trim(), @"^BLD-\d{3}$"))
            return BuildingCommandResult.Invalid(Loc.T("Building_Number_Must_Be_In_The"));

        var (id, number) = await _buildings.CreateAsync(
            command.Name.Trim(),
            command.AdminPin.Trim(),
            command.AdminWhatsapp.Trim(),
            command.LogoUrl?.Trim(),
            command.BuildingNumber?.Trim(),
            command.AddDefaultExpenseCategories,
            command.AddDefaultRevenueCategories);

        return new(BuildingCommandOutcome.Created,
            BuildingId: id, BuildingNumber: number);
    }

    /// <summary>Validates the command and updates the building.</summary>
    public async Task<BuildingCommandResult> UpdateAsync(BuildingUpdateCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Name) || command.Name.Trim().Length < 2)
            return BuildingCommandResult.Invalid(Loc.T("Building_Name_Is_Required_2_To"));

        try
        {
            await _buildings.UpdateAsync(
                command.Id, command.Name, command.BuildingNumber, command.AdminWhatsapp, command.LogoUrl);
            return new(BuildingCommandOutcome.Updated, BuildingId: command.Id);
        }
        catch (InvalidOperationException ex)
        {
            return BuildingCommandResult.Invalid(ex.Message);
        }
    }
}
