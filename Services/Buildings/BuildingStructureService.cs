namespace BuildingManagementMvc.Services;

/// <summary>Outcome of a building-structure operation.</summary>
public enum BuildingStructureOutcome
{
    /// <summary>The building or floor was not found.</summary>
    NotFound,
    /// <summary>The submitted values are invalid.</summary>
    ValidationFailed,
    /// <summary>The operation completed.</summary>
    Completed,
    /// <summary>The structure change completed but a resident login could not be created.</summary>
    ResidentLoginFailed
}

/// <summary>Result of a building-structure operation.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="FailedCount">Number of resident logins that could not be created.</param>
public sealed record BuildingStructureResult(BuildingStructureOutcome Outcome, int FailedCount = 0);

/// <summary>
/// Creates floors and apartments together with their resident logins, and soft-deletes
/// or restores apartments and floors while keeping resident access in sync.
/// </summary>
public sealed class BuildingStructureService
{
    private readonly BuildingsService _buildings;
    private readonly ResidentsService _residents;
    private readonly ILogger<BuildingStructureService> _logger;

    /// <summary>Initializes a new instance of the <see cref="BuildingStructureService"/> class.</summary>
    public BuildingStructureService(
        BuildingsService buildings,
        ResidentsService residents,
        ILogger<BuildingStructureService> logger)
    {
        _buildings = buildings;
        _residents = residents;
        _logger = logger;
    }

    /// <summary>
    /// Adds a floor with its apartments and creates a resident login for each one.
    /// </summary>
    public async Task<BuildingStructureResult> AddFloorAsync(
        string buildingId, string label, string? aptOwners, string? aptPhones, string? aptPins, string actorId)
    {
        var owners = (aptOwners ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var phones = (aptPhones ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var pins = (aptPins ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // An empty PIN list means the shared bootstrap PIN; every resident must
        // replace it on first sign-in anyway.
        var pairCount = Math.Min(owners.Length, phones.Length);
        if (pins.Length == 0)
            pins = Enumerable.Repeat("111111", pairCount).ToArray();

        var count = Math.Min(pairCount, pins.Length);
        var apts = new List<(string Name, string Phone, string Pin)>();
        for (var i = 0; i < count; i++) apts.Add((owners[i], phones[i], pins[i]));

        if (apts.Count == 0 || apts.Any(a => a.Name.Length < 2 ||
            string.IsNullOrWhiteSpace(a.Phone) || a.Pin.Length is < 6 or > 12 || !a.Pin.All(char.IsDigit)))
            return new(BuildingStructureOutcome.ValidationFailed);

        var (_, created) = await _buildings.AddFloorAsync(buildingId, label, apts);
        var failed = 0;
        foreach (var apt in created)
        {
            try
            {
                await _residents.CreateAsync(
                    buildingId, apt.ApartmentId, apt.Owner, apt.Phone, apt.Phone, email: null,
                    isPrimary: true, isOwner: true, createdBy: actorId, initialPin: apt.Pin);
            }
            catch (Exception ex)
            {
                failed++;
                _logger.LogWarning(ex,
                    "Resident registration failed for the new apartment {ApartmentId} in building {BuildingId}",
                    apt.ApartmentId, buildingId);
            }
        }

        return failed == 0
            ? new(BuildingStructureOutcome.Completed)
            : new(BuildingStructureOutcome.ResidentLoginFailed, failed);
    }

    /// <summary>
    /// Adds an apartment and creates its resident login.
    /// </summary>
    public async Task<BuildingStructureResult> AddApartmentAsync(
        string buildingId, string floorId, string owner, string phone, string pin, string actorId)
    {
        if (string.IsNullOrWhiteSpace(owner) || owner.Trim().Length < 2 ||
            string.IsNullOrWhiteSpace(phone) ||
            string.IsNullOrWhiteSpace(pin) || pin.Length is < 6 or > 12 || !pin.All(char.IsDigit))
            return new(BuildingStructureOutcome.ValidationFailed);

        var aptId = await _buildings.AddApartmentAsync(buildingId, floorId, owner, phone);

        try
        {
            // Register the resident identity as well; otherwise the apartment never
            // appears in the login contexts (they are built from identity rows only).
            await _residents.CreateAsync(
                buildingId, aptId, owner.Trim(), phone, phone, email: null,
                isPrimary: true, isOwner: true, createdBy: actorId, initialPin: pin);
            return new(BuildingStructureOutcome.Completed);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "Resident registration failed for the new apartment {ApartmentId} in building {BuildingId}",
                aptId, buildingId);
            return new(BuildingStructureOutcome.ResidentLoginFailed);
        }
    }

    /// <summary>Soft-deletes an apartment and revokes its residents' login roles.</summary>
    public async Task<BuildingStructureResult> DeleteApartmentAsync(string buildingId, string aptId, string actorId)
    {
        await _buildings.DeleteApartmentAsync(buildingId, aptId, actorId);
        await _residents.SetApartmentAccessAsync(buildingId, aptId, true, "Apartment soft-deleted", actorId);
        return new(BuildingStructureOutcome.Completed);
    }

    /// <summary>Restores a soft-deleted apartment and its residents' login roles.</summary>
    public async Task<BuildingStructureResult> RestoreApartmentAsync(string buildingId, string aptId, string actorId)
    {
        await _buildings.RestoreApartmentAsync(buildingId, aptId);
        await _residents.SetApartmentAccessAsync(buildingId, aptId, false, "Apartment restored", actorId);
        return new(BuildingStructureOutcome.Completed);
    }

    /// <summary>Soft-deletes a floor together with its apartments.</summary>
    public async Task<BuildingStructureResult> DeleteFloorAsync(string buildingId, string floorId, string actorId)
    {
        var building = await _buildings.GetByIdAsync(buildingId);
        if (building == null) return new(BuildingStructureOutcome.NotFound);
        var aptIds = building.Apartments.Where(a => a.FloorId == floorId).Select(a => a.Id).ToList();

        await _buildings.DeleteFloorAsync(buildingId, floorId, actorId);
        foreach (var aptId in aptIds)
            await _residents.SetApartmentAccessAsync(buildingId, aptId, true, "Floor soft-deleted", actorId);

        return new(BuildingStructureOutcome.Completed);
    }

    /// <summary>Restores a soft-deleted floor together with its apartments.</summary>
    public async Task<BuildingStructureResult> RestoreFloorAsync(string buildingId, string floorId, string actorId)
    {
        var building = await _buildings.GetByIdAsync(buildingId);
        if (building == null) return new(BuildingStructureOutcome.NotFound);
        var aptIds = building.Apartments.Where(a => a.FloorId == floorId).Select(a => a.Id).ToList();

        await _buildings.RestoreFloorAsync(buildingId, floorId);
        foreach (var aptId in aptIds)
            await _residents.SetApartmentAccessAsync(buildingId, aptId, false, "Floor restored", actorId);

        return new(BuildingStructureOutcome.Completed);
    }
}
