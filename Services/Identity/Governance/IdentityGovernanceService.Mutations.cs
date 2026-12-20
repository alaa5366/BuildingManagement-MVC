using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Identity, occupancy and role mutations.</summary>
public sealed partial class IdentityGovernanceService
{

    /// <summary>Updates a person and records the governance action in the audit trail.</summary>
    public async Task<(bool Success, string Message)> UpdatePersonAsync(Guid personId, string displayName, string? legalName, string? phone, string? email, Guid actor, CancellationToken ct)
    {
        displayName = (displayName ?? "").Trim();
        if (displayName.Length is < 2 or > 160) return (false, "اسم العرض مطلوب وبحد أقصى 160 حرفًا.");
        await using var db = await _factory.CreateDbContextAsync(ct);
        var person = await db.Persons.SingleOrDefaultAsync(x => x.PersonId == personId, ct);
        if (person == null) return (false, "الهوية غير موجودة.");
        if (person.IsArchived) return (false, "لا يمكن تعديل هوية مؤرشفة.");
        person.DisplayName = displayName; person.LegalName = Clean(legalName, 200);
        person.PrimaryPhone = Clean(phone, 32); person.PrimaryEmail = Clean(email, 254); person.UpdatedAtUtc = DateTime.UtcNow;
        var account = await db.UserAccounts.SingleOrDefaultAsync(x => x.PersonId == personId, ct);
        if (account != null) account.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(ct);
        await _audit.LogAsync("identity.person.updated", userId: actor.ToString(), userRole: "superadmin", metadata: new { person.PersonId, phoneChanged = true, accountSessionStampRotated = account != null });
        return (true, "تم تحديث بيانات الهوية وإبطال صلاحية الجلسات القديمة عبر Security Stamp.");
    }

    /// <summary>Archives or restores a person after checking active dependencies and access.</summary>
    public async Task<(bool Success, string Message)> SetPersonArchivedAsync(Guid personId, bool archived, Guid actor, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var person = await db.Persons.SingleOrDefaultAsync(x => x.PersonId == personId, ct);
        if (person == null) return (false, "الهوية غير موجودة.");
        if (archived == person.IsArchived) return (true, "الهوية بالفعل على الحالة المطلوبة.");
        if (archived)
        {
            var now = DateTime.UtcNow;
            if (await db.ApartmentOccupancies.AnyAsync(x => x.PersonId == personId && (x.ValidToUtc == null || x.ValidToUtc > now), ct))
                return (false, "يجب إنهاء كل فترات الإشغال النشطة قبل أرشفة الهوية.");
            if (await db.ApartmentOwnerships.AnyAsync(x => x.PersonId == personId && (x.ValidToUtc == null || x.ValidToUtc > now), ct))
                return (false, "لا يمكن أرشفة هوية لها سجل ملكية شقة ساري. راجع دورة الملكية أولًا.");
            if (await db.ApartmentAccessGrants.AnyAsync(x => x.PersonId == personId && x.RevokedAtUtc == null && (x.ValidToUtc == null || x.ValidToUtc > now), ct))
                return (false, "يجب إلغاء صلاحيات الوصول النشطة للشقق قبل أرشفة الهوية.");
            var account = await db.UserAccounts.SingleOrDefaultAsync(x => x.PersonId == personId, ct);
            if (account != null)
            {
                if (await db.UserRoleAssignments.AnyAsync(x => x.AccountId == account.AccountId && x.RevokedAtUtc == null && (x.ValidToUtc == null || x.ValidToUtc > now), ct))
                    return (false, "يجب إلغاء/إنهاء كل إسنادات الأدوار النشطة قبل أرشفة الهوية.");
                if (await db.AccountPermissionOverrides.AnyAsync(x => x.AccountId == account.AccountId && x.RevokedAtUtc == null && (x.ValidToUtc == null || x.ValidToUtc > now), ct))
                    return (false, "يجب مراجعة وإلغاء تجاوزات الصلاحيات النشطة قبل أرشفة الهوية.");
                account.AccountStatus = 0;
                account.SecurityStamp = Guid.NewGuid().ToString("N");
                var sessions = await db.PresenceSessions.Where(x => x.AccountId == account.AccountId && x.Status == 0).ToListAsync(ct);
                foreach (var session in sessions) { session.Status = 2; session.EndedAtUtc = now; }
            }
            person.ArchivedAtUtc = now;
        }
        else person.ArchivedAtUtc = null;
        person.IsArchived = archived; person.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        await _audit.LogAsync(archived ? "identity.person.archived" : "identity.person.restored", userId: actor.ToString(), userRole: "superadmin", metadata: new { personId });
        return (true, archived ? "تمت أرشفة الهوية دون حذفها." : "تم استعادة الهوية.");
    }
    /// <summary>Ends an occupancy and removes its effective resident access.</summary>
    public async Task<(bool Success, string Message)> EndOccupancyAsync(Guid occupancyId, DateTime validToUtc, Guid actor, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var entity = await db.ApartmentOccupancies.SingleOrDefaultAsync(x => x.OccupancyId == occupancyId, ct);
        if (entity == null) return (false, "سجل التسكين غير موجود.");
        var end = DateTime.SpecifyKind(validToUtc, DateTimeKind.Utc);
        if (end > DateTime.UtcNow) return (false, "إنهاء الإشغال يجب أن يكون بتاريخ حالي أو سابق، وليس موعدًا مستقبليًا.");
        if (end <= entity.ValidFromUtc || (entity.ValidToUtc != null && end > entity.ValidToUtc)) return (false, "تاريخ نهاية الإشغال غير صالح.");
        if (entity.ValidToUtc != null) return (false, "سجل الإشغال منتهٍ بالفعل. لا نعيد كتابة التاريخ التاريخي.");
        entity.ValidToUtc = end;
        var linkedAccount = await db.UserAccounts.SingleOrDefaultAsync(x => x.PersonId == entity.PersonId, ct);
        if (linkedAccount != null)
        {
            var residentAssignments = await db.UserRoleAssignments.Where(x => x.AccountId == linkedAccount.AccountId && x.RoleKey == "resident" && x.ScopeType == 2 && x.ScopeBuildingId == entity.BuildingId && x.ScopeApartmentId == entity.ApartmentId && x.ValidFromUtc < end && x.RevokedAtUtc == null && (x.ValidToUtc == null || x.ValidToUtc > end)).ToListAsync(ct);
            foreach (var assignment in residentAssignments)
            {
                assignment.ValidToUtc = end; assignment.RevokedAtUtc = DateTime.UtcNow; assignment.RevokedByAccountId = actor; assignment.RevocationReason = "Occupancy ended by SuperAdmin governance.";
            }
            linkedAccount.SecurityStamp = Guid.NewGuid().ToString("N");
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await _audit.LogAsync("identity.occupancy.ended", buildingId: entity.BuildingId, apartmentId: entity.ApartmentId, userId: actor.ToString(), userRole: "superadmin", metadata: new { occupancyId, end });
        return (true, "تم إنهاء فترة الإشغال مع الاحتفاظ بالسجل التاريخي.");
    }

    /// <summary>Creates a scoped role assignment after validating scope and effective-period integrity.</summary>
    public async Task<(bool Success, string Message)> GrantRoleAsync(Guid accountId, string roleKey, byte scopeType, string? buildingId, string? apartmentId, DateTime validFromUtc, DateTime? validToUtc, string reason, Guid actor, CancellationToken ct)
    {
        roleKey = (roleKey ?? "").Trim().ToLowerInvariant(); reason = (reason ?? "").Trim();
        buildingId = string.IsNullOrWhiteSpace(buildingId) ? null : buildingId.Trim();
        apartmentId = string.IsNullOrWhiteSpace(apartmentId) ? null : apartmentId.Trim();
        if (roleKey.Length == 0 || reason.Length is < 3 or > 500 || scopeType is not (1 or 2 or 3)) return (false, "بيانات الدور أو النطاق أو سبب المنح غير صحيحة. نطاق النظام محجوز لمسار الصلاحيات المحمي.");
        if (roleKey.Equals("superadmin", StringComparison.OrdinalIgnoreCase)) return (false, "منح SuperAdmin لا يتم من مركز الإدارة؛ يخضع لمسار bootstrap المحمي.");
        if ((scopeType is 0 or 3) && (!string.IsNullOrWhiteSpace(buildingId) || !string.IsNullOrWhiteSpace(apartmentId))) return (false, "نطاق النظام/الشخصي لا يقبل عمارة أو شقة.");
        if (scopeType == 1 && (string.IsNullOrWhiteSpace(buildingId) || !string.IsNullOrWhiteSpace(apartmentId))) return (false, "نطاق العمارة يتطلب عمارة فقط.");
        if (scopeType == 2 && (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))) return (false, "نطاق الشقة يتطلب عمارة وشقة.");
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var account = await db.UserAccounts.SingleOrDefaultAsync(x => x.AccountId == accountId, ct);
        if (account == null || await db.Persons.AnyAsync(x => x.PersonId == account.PersonId && x.IsArchived, ct)) return (false, "الحساب غير موجود أو هويته مؤرشفة.");
        if (!await db.RoleDefinitions.AnyAsync(x => x.RoleKey == roleKey && x.IsActive, ct)) return (false, "الدور غير موجود أو غير نشط.");
        if ((scopeType == 1 || scopeType == 2) && !await db.Buildings.AnyAsync(x => x.Id == buildingId, ct)) return (false, "العمارة غير موجودة.");
        if (scopeType == 2 && !await db.Apartments.AnyAsync(x => x.BuildingId == buildingId && x.Id == apartmentId, ct)) return (false, "الشقة غير موجودة داخل العمارة.");
        if (roleKey == "resident" && (scopeType != 2 || !await db.ApartmentOccupancies.AnyAsync(x => x.PersonId == account.PersonId && x.BuildingId == buildingId && x.ApartmentId == apartmentId && x.ValidFromUtc <= DateTime.UtcNow && (x.ValidToUtc == null || x.ValidToUtc > DateTime.UtcNow), ct)))
            return (false, "دور Resident يتطلب نطاق شقة بها إشغال نشط للشخص نفسه.");
        if ((roleKey is "admin" or "building-admin") && scopeType != 1) return (false, "دور إدارة العمارة يتطلب نطاق عمارة.");
        var from = DateTime.SpecifyKind(validFromUtc, DateTimeKind.Utc);
        if (validToUtc.HasValue && DateTime.SpecifyKind(validToUtc.Value, DateTimeKind.Utc) <= from) return (false, "تاريخ نهاية الدور يجب أن يكون بعد بدايته.");
        if (await db.UserRoleAssignments.AnyAsync(x => x.AccountId == accountId && x.RoleKey == roleKey && x.ScopeType == scopeType && x.ScopeBuildingId == buildingId && x.ScopeApartmentId == apartmentId && x.RevokedAtUtc == null && (x.ValidToUtc == null || x.ValidToUtc > from) && x.ValidFromUtc <= (validToUtc ?? DateTime.MaxValue), ct))
            return (false, "يوجد إسناد دور متداخل بالفعل بنفس النطاق.");
        var entity = new UserRoleAssignmentEntity { RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = roleKey, ScopeType = scopeType, ScopeBuildingId = string.IsNullOrWhiteSpace(buildingId) ? null : buildingId, ScopeApartmentId = string.IsNullOrWhiteSpace(apartmentId) ? null : apartmentId, ValidFromUtc = from, ValidToUtc = validToUtc.HasValue ? DateTime.SpecifyKind(validToUtc.Value, DateTimeKind.Utc) : null, GrantedAtUtc = DateTime.UtcNow, GrantedByAccountId = actor, GrantReason = reason };
        db.UserRoleAssignments.Add(entity);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await _audit.LogAsync("identity.role.granted", buildingId: buildingId, apartmentId: apartmentId, userId: actor.ToString(), userRole: "superadmin", metadata: new { entity.RoleAssignmentId, accountId, roleKey, scopeType, reason });
        return (true, "تم منح الدور بالنطاق المحدد.");
    }

    /// <summary>Revokes a role assignment and records the governance action.</summary>
    public async Task<(bool Success, string Message)> RevokeRoleAsync(Guid assignmentId, string reason, Guid actor, CancellationToken ct)
    {
        reason = (reason ?? "").Trim();
        if (reason.Length is < 3 or > 500) return (false, "سبب الإلغاء مطلوب (3 إلى 500 حرف).");
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var entity = await db.UserRoleAssignments.SingleOrDefaultAsync(x => x.RoleAssignmentId == assignmentId, ct);
        if (entity == null) return (false, "إسناد الدور غير موجود.");
        if (entity.RoleKey == "superadmin") return (false, "لا يمكن إلغاء SuperAdmin من هذه الشاشة.");
        if (entity.RevokedAtUtc != null) return (true, "الدور ملغى بالفعل.");
        entity.RevokedAtUtc = DateTime.UtcNow; entity.RevokedByAccountId = actor; entity.RevocationReason = reason;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await _audit.LogAsync("identity.role.revoked", buildingId: entity.ScopeBuildingId, apartmentId: entity.ScopeApartmentId, userId: actor.ToString(), userRole: "superadmin", metadata: new { assignmentId, entity.RoleKey, reason });
        return (true, "تم إلغاء إسناد الدور مع الاحتفاظ بسجل المنح والإلغاء.");
    }
}
