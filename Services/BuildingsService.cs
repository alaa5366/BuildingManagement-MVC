using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using System.Text.RegularExpressions;

namespace BuildingManagementMvc.Services;

// ============================================================
//  BuildingsService — الواجهة الرئيسية للتعامل مع الـ Building Aggregate
// ============================================================
//  مسؤول عن:
//   - جلب/إضافة/تعديل/حذف العمارات
//   - إدارة الأدوار والشقق
//   - العمليات المالية على المستوى الكلي
//
//  ⚠️ ليه Singleton؟
//  لأنه stateless تماماً، وبيستخدم BuildingSqlStore (اللي بيستخدم
//  IDbContextFactory). لو حاولنا نخليه Scoped، هيبقى فيه overhead
//  غير مبرر.
//
//  See also: BuildingSqlStore, BuildingSqlMapper, WalletService
// ============================================================
/// <summary>
/// Business logic for buildings, floors and apartments (create, update, delete, settings).
/// </summary>
public class BuildingsService
{
    private readonly BuildingSqlStore _sql;
    private readonly ILogger<BuildingsService>? _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuildingsService"/> class.
    /// </summary>
    public BuildingsService(
        BuildingSqlStore sql,
        ILogger<BuildingsService>? log = null)
    {
        _sql = sql;
        _log = log;
    }

    // ============================================================
    // ✅ القراءة
    // ============================================================

    /// <summary>
    /// يجيب كل العمارات ببياناتها الكاملة (16 استعلام لكل عمارة).
    /// </summary>
    /// <remarks>
    /// ⚠️ استخدمها بحذر — بطيئة. للقوائم استخدم <see cref="GetSummariesAsync"/>
    /// أو <see cref="GetSummariesWithCountsAsync"/>.
    /// </remarks>
    public async Task<List<Building>> GetAllAsync()
    {
        var list = await _sql.GetAllAsync();
        foreach (var b in list) NormalizeOrder(b);
        return list;
    }

    /// <summary>
    /// خفيف: Id/Name/BuildingNumber فقط (للقوائم وصفحات الدخول).
    /// </summary>
    /// <remarks>
    /// استعلام واحد بدل 16×N. استخدمها في صفحات: اختيار عمارة، الفلاتر.
    /// </remarks>
    public Task<List<Building>> GetSummariesAsync() => _sql.GetSummariesAsync();
    /// <summary>
    /// يسترجع صفحة من ملخصات المباني.
    /// </summary>
    /// <param name="page">رقم الصفحة (يبدأ من 1).</param>
    /// <param name="pageSize">عدد العناصر في الصفحة.</param>
    /// <returns>صفحة من ملخصات المباني.</returns>
    public Task<PagedResult<Building>> GetSummariesPagedAsync(int page, int pageSize)
        => _sql.GetSummariesPagedAsync(page, pageSize);

    /// <summary>
    /// نفس <see cref="GetSummariesAsync"/> + عدد الشقق والأدوار.
    /// </summary>
    /// <remarks>
    /// استعلام واحد. مفيدة للـ Views اللي بتستخدم <c>@b.Apartments.Count</c>
    /// و <c>@b.Floors.Count</c>.
    /// </remarks>
    public Task<List<Building>> GetSummariesWithCountsAsync()
        => _sql.GetSummariesWithCountsAsync();

    /// <summary>
    /// يجيب buildingId من apartmentId (بدون تحميل كل العمارة).
    /// </summary>
    public Task<string?> FindBuildingIdByApartmentAsync(string apartmentId)
        => _sql.FindBuildingIdByApartmentAsync(apartmentId);

    /// <summary>
    /// يجيب العمارة ببياناتها الكاملة.
    /// </summary>
    public async Task<Building?> GetByIdAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;

        var building = await _sql.GetByIdAsync(id);
        if (building != null) NormalizeOrder(building);
        return building;
    }

    // ============================================================
    // ✅ الكتابة
    // ============================================================

    /// <summary>
    /// ينشئ عمارة جديدة.
    /// </summary>
    /// <returns>Tuple (Id, BuildingNumber).</returns>
    public async Task<(string Id, string BuildingNumber)> CreateAsync(
        string name, string adminPin, string adminWhatsapp = "",
        string? logoUrl = null, string? buildingNumber = null,
        bool addDefaultExpenseCategories = true,
        bool addDefaultRevenueCategories = true)
    {
        string nextNumber;
        if (!string.IsNullOrWhiteSpace(buildingNumber))
        {
            var all = await GetAllAsync();
            if (all.Any(b => b.BuildingNumber == buildingNumber))
                throw new InvalidOperationException(
                    Loc.T("Building_Number_N_Is_Already_In", buildingNumber));
            nextNumber = buildingNumber.Trim();
        }
        else
        {
            var all = await GetAllAsync();
            var maxNum = 0;
            foreach (var b in all)
            {
                var m = Regex.Match(b.BuildingNumber ?? "", @"^BLD-(\d+)$");
                if (m.Success) maxNum = Math.Max(maxNum, int.Parse(m.Groups[1].Value));
            }
            nextNumber = "BLD-" + (maxNum + 1).ToString("D3");
        }

        var building = new Building
        {
            Id = Guid.NewGuid().ToString("N"),
            BuildingNumber = nextNumber,
            Name = name,
            AdminPin = "", // مابنخزّنش الـ PIN نص صريح
            AdminWhatsapp = AuthHelpers.NormalizePhone(adminWhatsapp),
            LogoUrl = logoUrl ?? "",
            DataVersion = "3.2",
            ExpenseCategories = addDefaultExpenseCategories ? DefaultExpenseCategories() : new(),
            RevenueCategories = addDefaultRevenueCategories ? DefaultRevenueCategories() : new(),
            CreatedAt = DateTime.UtcNow.ToString("o")
        };

        await _sql.SaveFullAsync(building);
        return (building.Id, nextNumber);
    }

    /// <summary>
    /// يحذف عمارة (وكل البيانات المرتبطة بيها).
    /// </summary>
    public async Task DeleteAsync(string id)
    {
        await _sql.DeleteAsync(id);
    }

    /// <summary>
    /// Updates core building fields (name/number/logo/whatsapp).
    /// </summary>
    public async Task UpdateAsync(string id, string name, string? buildingNumber, string? adminWhatsapp, string? logoUrl)
    {
        var building = await GetByIdAsync(id)
            ?? throw new InvalidOperationException("building-not-found");

        name = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("building-name-required");

        var nextNumber = (buildingNumber ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(nextNumber))
            nextNumber = building.BuildingNumber;

        if (!string.Equals(nextNumber, building.BuildingNumber, StringComparison.Ordinal))
        {
            var all = await _sql.GetSummariesAsync();
            if (all.Any(b => !string.Equals(b.Id, id, StringComparison.Ordinal)
                             && string.Equals(b.BuildingNumber, nextNumber, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(Loc.T("Building_Number_N_Is_Already_In", nextNumber));
        }

        building.Name = name;
        building.BuildingNumber = nextNumber;
        if (adminWhatsapp != null) building.AdminWhatsapp = AuthHelpers.NormalizePhone(adminWhatsapp);
        if (logoUrl != null) building.LogoUrl = logoUrl.Trim();
        await SaveFullAsync(building);
    }

    /// <summary>
    /// يحفظ العمارة بكل بياناتها (Upsert بالمقارنة).
    /// </summary>
    /// <remarks>
    /// - الجديد بيتضاف
    /// - الموجود بيتحدّث
    /// - اللي مش موجود في الـ incoming بيتشال
    /// - AuditLog: Append-only (بيضيف بس)
    /// </remarks>
    public async Task SaveFullAsync(Building building)
    {
        await _sql.SaveFullAsync(building);
    }

    // ============================================================
    // ✅ إضافة أدوار وشقق
    // ============================================================

    /// <summary>
    /// يضيف دور جديد مع شقق (اسم + هاتف + PIN مؤقت لكل شقة).
    /// </summary>
    /// <returns>معرّف الدور الجديد ومعرّفات الشقق المُنشأة.</returns>
    public async Task<(string FloorId, List<(string ApartmentId, string Owner, string Phone, string Pin)> CreatedApartments)> AddFloorAsync(
        string buildingId, string label, List<(string Name, string Phone, string Pin)> apartments)
    {
        var building = await GetByIdAsync(buildingId)
            ?? throw new InvalidOperationException("building-not-found");

        var maxOrder = building.Floors.Count == 0 ? -1 : building.Floors.Max(f => f.Order);
        var floorOrder = maxOrder + 1;
        var floorId = Guid.NewGuid().ToString("N");
        building.Floors.Add(new Floor { Id = floorId, Label = label, Order = floorOrder });

        var number = building.Apartments.Count == 0
            ? 1
            : building.Apartments.Max(a => a.Number) + 1;

        var created = new List<(string ApartmentId, string Owner, string Phone, string Pin)>();
        foreach (var (nameRaw, phoneRaw, pin) in apartments)
        {
            var phone = AuthHelpers.NormalizePhone(phoneRaw);
            var owner = (nameRaw ?? "").Trim();
            var apartment = new Apartment
            {
                Id = Guid.NewGuid().ToString("N"),
                FloorId = floorId,
                Number = number,
                Owner = owner,
                Phone = phone,
                MonthlyFee = 0,
                Pin = "",
                Closed = false,
                OpenDate = DateTime.UtcNow.ToString("o")
            };
            building.Apartments.Add(apartment);
            created.Add((apartment.Id, owner, phone, pin));

            number++;
        }

        await SaveFullAsync(building);
        return (floorId, created);
    }

    /// <summary>
    /// يضيف شقة واحدة لدور موجود.
    /// </summary>
    /// <returns>معرّف الشقة الجديدة.</returns>
    public async Task<string> AddApartmentAsync(string buildingId, string floorId, string owner, string phoneRaw)
    {
        var building = await GetByIdAsync(buildingId)
            ?? throw new InvalidOperationException("building-not-found");

        var floor = building.Floors.FirstOrDefault(f => f.Id == floorId)
            ?? throw new InvalidOperationException("floor-not-found");

        var nextNum = building.Apartments.Count == 0
            ? 1
            : building.Apartments.Max(a => a.Number) + 1;
        var phone = AuthHelpers.NormalizePhone(phoneRaw);

        var apartment = new Apartment
        {
            Id = Guid.NewGuid().ToString("N"),
            FloorId = floorId,
            Number = nextNum,
            Owner = (owner ?? "").Trim(),
            Phone = phone,
            MonthlyFee = 0,
            Pin = "",
            Closed = false,
            OpenDate = DateTime.UtcNow.ToString("o")
        };
        building.Apartments.Add(apartment);

        await SaveFullAsync(building);
        return apartment.Id;
    }

    /// <summary>
    /// Soft-deletes an apartment: it stays in storage but is hidden from the active lists.
    /// </summary>
    public async Task DeleteApartmentAsync(string buildingId, string aptId, string deletedBy)
    {
        var building = await GetByIdAsync(buildingId)
            ?? throw new InvalidOperationException("building-not-found");
        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId)
            ?? throw new InvalidOperationException("apt-not-found");
        if (apt.Deleted) return;

        apt.Deleted = true;
        apt.DeletedAtUtc = DateTime.UtcNow;
        apt.DeletedBy = deletedBy ?? "";
        apt.Closed = true;
        apt.CloseDate ??= apt.DeletedAtUtc.Value.ToString("o");
        await SaveFullAsync(building);
    }

    /// <summary>
    /// Restores a soft-deleted apartment and reopens it.
    /// </summary>
    public async Task RestoreApartmentAsync(string buildingId, string aptId)
    {
        var building = await GetByIdAsync(buildingId)
            ?? throw new InvalidOperationException("building-not-found");
        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId)
            ?? throw new InvalidOperationException("apt-not-found");
        if (!apt.Deleted) return;

        apt.Deleted = false;
        apt.DeletedAtUtc = null;
        apt.DeletedBy = "";
        apt.Closed = false;
        apt.CloseDate = null;
        apt.OpenDate = DateTime.UtcNow.ToString("o");
        await SaveFullAsync(building);
    }

    /// <summary>
    /// Soft-deletes a floor together with all its apartments.
    /// </summary>
    public async Task DeleteFloorAsync(string buildingId, string floorId, string deletedBy)
    {
        var building = await GetByIdAsync(buildingId)
            ?? throw new InvalidOperationException("building-not-found");
        var floor = building.Floors.FirstOrDefault(f => f.Id == floorId)
            ?? throw new InvalidOperationException("floor-not-found");
        if (floor.Deleted) return;

        var now = DateTime.UtcNow;
        floor.Deleted = true;
        floor.DeletedAtUtc = now;
        floor.DeletedBy = deletedBy ?? "";
        foreach (var apt in building.Apartments.Where(a => a.FloorId == floorId && !a.Deleted))
        {
            apt.Deleted = true;
            apt.DeletedAtUtc = now;
            apt.DeletedBy = deletedBy ?? "";
            apt.Closed = true;
            apt.CloseDate ??= now.ToString("o");
        }
        await SaveFullAsync(building);
    }

    /// <summary>
    /// Restores a soft-deleted floor together with all its apartments.
    /// </summary>
    public async Task RestoreFloorAsync(string buildingId, string floorId)
    {
        var building = await GetByIdAsync(buildingId)
            ?? throw new InvalidOperationException("building-not-found");
        var floor = building.Floors.FirstOrDefault(f => f.Id == floorId)
            ?? throw new InvalidOperationException("floor-not-found");
        if (!floor.Deleted) return;

        floor.Deleted = false;
        floor.DeletedAtUtc = null;
        floor.DeletedBy = "";
        foreach (var apt in building.Apartments.Where(a => a.FloorId == floorId && a.Deleted))
        {
            apt.Deleted = false;
            apt.DeletedAtUtc = null;
            apt.DeletedBy = "";
            apt.Closed = false;
            apt.CloseDate = null;
            apt.OpenDate = DateTime.UtcNow.ToString("o");
        }
        await SaveFullAsync(building);
    }

    // ============================================================
    // ✅ الفئات الافتراضية
    // ============================================================

    /// <summary>
    /// Returns the default expense categories.
    /// </summary>
    public static List<FinancialCategory> DefaultExpenseCategories() => new()
    {
        new FinancialCategory{ Id="water",       Name="مياه",   Color="#4A90D9", Active=true, Order=0 },
        new FinancialCategory{ Id="electricity", Name="كهرباء", Color="#D9B34A", Active=true, Order=1 },
        new FinancialCategory{ Id="cleaning",    Name="نظافة",  Color="#4FB286", Active=true, Order=2 },
        new FinancialCategory{ Id="other",       Name="أخرى",   Color="#A0432A", Active=true, Order=3 },
    };

    /// <summary>
    /// Returns the default revenue categories.
    /// </summary>
    public static List<FinancialCategory> DefaultRevenueCategories() => new()
    {
        new FinancialCategory{ Id="rent-roof",     Name="تأجير السطح", Color="#2E7D5B", Active=true, Order=0 },
        new FinancialCategory{ Id="rent-shop",     Name="تأجير محل",   Color="#4FB286", Active=true, Order=1 },
        new FinancialCategory{ Id="scrap",         Name="بيع خردة",    Color="#8E6BB2", Active=true, Order=2 },
        new FinancialCategory{ Id="other-revenue", Name="إيراد آخر",   Color="#B9853B", Active=true, Order=3 },
    };

    // ============================================================
    // ✅ Helpers
    // ============================================================

    private static void NormalizeOrder(Building building)
    {
        building.Floors = building.Floors.OrderBy(f => f.Order).ToList();
        var floorOrderMap = building.Floors.ToDictionary(f => f.Id, f => f.Order);
        building.Apartments = building.Apartments
            .OrderBy(a => floorOrderMap.GetValueOrDefault(a.FloorId, int.MaxValue))
            .ThenBy(a => a.Number)
            .ToList();
    }

    /// <summary>
    /// يحدّث بيانات شقة (المالك، الجوال، الرسوم، إلخ).
    /// </summary>
    /// <remarks>
    /// ⚠️ الـ PIN مابقاش بيتخزّن في جدول الشقق — استخدم
    /// <c>ResidentsService.SetApartmentPinAsync</c> بدلاً منه.
    /// </remarks>
    public async Task UpdateApartmentAsync(
        string buildingId, string aptId, string owner, string label,
        string phone, string pin, decimal monthlyFee, string notes, string? email = null)
    {
        var building = await GetByIdAsync(buildingId)
            ?? throw new InvalidOperationException("building-not-found");

        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId)
            ?? throw new InvalidOperationException("apt-not-found");

        apt.Owner = owner ?? "";
        apt.Label = label ?? "";
        apt.Phone = AuthHelpers.NormalizePhone(phone);
        // الـ PIN مابقاش بيتخزّن في جدول الشقق
        apt.MonthlyFee = monthlyFee;
        apt.Notes = notes ?? "";
        if (email is not null)
            apt.Email = email.Trim();

        await SaveFullAsync(building);
    }
}
