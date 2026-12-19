using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Individual PIN and credential handling.</summary>
public sealed partial class ResidentsService
{

    /// <summary>Rejects direct PIN changes from resident profile management.</summary>
    /// <exception cref="NotSupportedException">Individual PINs must be issued through verified account enrollment.</exception>
    public Task ChangePinAsync(string id, string newPin, string updatedBy)
        => throw new NotSupportedException("Use the verified individual resident account enrollment workflow.");

    /// <summary>Apartment-wide PINs are intentionally unsupported; every resident has an individual credential.</summary>
    /// <summary>Rejects apartment-wide PIN mutation because credentials are individual to each resident.</summary>
    public Task SetApartmentPinAsync(string buildingId, string apartmentId, string newPin, string? updatedBy)
        => throw new NotSupportedException("Shared apartment PINs are disabled. Issue an individual resident credential after identity verification.");

    /// <summary>Rejects the legacy apartment PIN alias.</summary>
    public Task UpdateResidentPinAsync(string buildingId, string apartmentId, string newPin)
        => SetApartmentPinAsync(buildingId, apartmentId, newPin, "system");

    /// <summary>Every PIN must be 6 to 12 digits.</summary>
    private static bool IsValidIssuedPin(string? pin) =>
        !string.IsNullOrWhiteSpace(pin) && pin.Length is >= 6 and <= 12 && pin.All(char.IsDigit);
}
