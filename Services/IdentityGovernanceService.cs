using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>SuperAdmin governance operations over canonical identity, occupancy and access-control records.</summary>
public sealed partial class IdentityGovernanceService
{
    private const byte PendingAccountStatus = 0;
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IAuditLogger _audit;

    public IdentityGovernanceService(IDbContextFactory<AppDbContext> factory, IAuditLogger audit)
    {
        _factory = factory;
        _audit = audit;
    }
    private static string? Clean(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var result = value.Trim();
        return result.Length <= max ? result : result[..max];
    }
}
