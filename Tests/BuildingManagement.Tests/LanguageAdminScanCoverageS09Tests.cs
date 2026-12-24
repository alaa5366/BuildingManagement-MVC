using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers <see cref="LanguageAdministrationService.ScanSourceFilesAsync"/>: per-folder
/// source discovery, resource import, translation repair/preservation, the
/// verified-unused manifest, stale dynamic-prefix archival and cancellation.
/// </summary>
[Collection("Language administration runtime S09")]
public sealed class LanguageAdminScanCoverageS09Tests : IDisposable
{
    private readonly string _root;

    public LanguageAdminScanCoverageS09Tests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bm-scan-s09-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public async Task ScanSourceFilesAsync_DiscoversSourceAndResourceKeysAndReconcilesStoredRows()
    {
        Write("Sample.cs", """
            class Sample
            {
                string A => Loc.T("Root_Key");
                string B => Loc.T("Duplicate_Key");
                string C => Loc.T("Used_Key");
            }
            """);
        Write("Controllers/HomeController.cs", "class C { string A => Loc.T(\"Controller_Key\"); }");
        Write("Services/Thing.cs", "class S { string A => Loc.Js(\"Service_Key\"); }");
        Write("Views/Home/Index.cshtml", "@Loc.T(\"View_Key\")");
        Write("Views/Home/Second.cshtml", "@Loc.T(\"Duplicate_Key\")");
        Write("Models/Model.cs", "class M { string A => Loc.T(\"Model_Key\"); }");
        Write("ViewModels/Vm.cs", "class V { string A => Loc.T(\"ViewModel_Key\"); }");
        Write("Data/Repo.cs", "class R { string A => Loc.T(\"Data_Key\"); }");
        Write("Attributes/Attr.cs", "class A { string A => Loc.T(\"Attribute_Key\"); }");
        Write("wwwroot/js/app.js", "const x = Loc.Js(\"Js_Key\");");
        Write(Path.Combine("Controllers", new string('a', 150), new string('b', 20), "Deep.cs"),
            "class D { string A => Loc.T(\"Deep_Key\"); }");
        Write("Resources/Shared.resx", ResourceXml(
            ("Res_Key", "Resource value"), ("Repair_Key", "Repaired value"), ("Empty_Value", ""),
            ("Self_Key", "Self_Key"), ("", "No key"), (new string('K', 201), "Too long")));
        Write("Resources/Shared.fr.resx", ResourceXml(("Res_Fr_Key", "Valeur française")));
        Write("Resources/Shared.de.resx", ResourceXml(("Res_De_Key", "Deutsch")));
        Write("Resources/VerifiedUnusedLocalizationKeys.txt", "Orphan_Key\nUsed_Key\nGreeting_\n");

        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.AddRange(
                Language("ar", isDefault: true), Language("en"), Language("fr"));
            db.TranslationEntries.AddRange(
                new TranslationEntryEntity
                {
                    Key = "Root_Key", Category = "Old", SourceGroup = "Old", IsArchived = true,
                    UpdatedAtUtc = DateTime.UtcNow
                },
                Entry("Orphan_Key"), Entry("Used_Key"), Entry("PlanFeature_"),
                Entry("Res_Key"), Entry("Repair_Key"));
            db.TranslationValues.AddRange(
                new TranslationValueEntity
                {
                    Key = "Res_Key", CultureCode = "en", Value = "Manually maintained",
                    UpdatedAtUtc = DateTime.UtcNow
                },
                new TranslationValueEntity
                {
                    Key = "Repair_Key", CultureCode = "en", Value = "ط§ظ„ظ‚ط¯ظٹظ…",
                    UpdatedAtUtc = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }
        var audit = new Mock<IAuditLogger>();
        var service = new LanguageAdministrationService(factory, audit.Object,
            NullLogger<LanguageAdministrationService>.Instance);

        var discovered = await service.ScanSourceFilesAsync(_root, "tester", CancellationToken.None);

        Assert.Equal(12, discovered);
        await using var verify = factory.CreateDbContext();
        var rootKey = await verify.TranslationEntries.SingleAsync(entry => entry.Key == "Root_Key");
        Assert.Equal("System", rootKey.Category);
        Assert.Equal("Sample.cs", rootKey.SourceGroup);
        Assert.False(rootKey.IsArchived);
        Assert.Equal("Controllers", (await verify.TranslationEntries.SingleAsync(
            entry => entry.Key == "Controller_Key")).Category);
        Assert.Equal("JavaScript", (await verify.TranslationEntries.SingleAsync(
            entry => entry.Key == "Js_Key")).Category);
        var deep = await verify.TranslationEntries.SingleAsync(entry => entry.Key == "Deep_Key");
        Assert.Equal(160, deep.SourceGroup.Length);
        Assert.EndsWith("Deep.cs", deep.SourceGroup, StringComparison.Ordinal);

        Assert.True((await verify.TranslationEntries.SingleAsync(entry => entry.Key == "Orphan_Key")).IsArchived);
        Assert.False((await verify.TranslationEntries.SingleAsync(entry => entry.Key == "Used_Key")).IsArchived);
        Assert.True((await verify.TranslationEntries.SingleAsync(entry => entry.Key == "PlanFeature_")).IsArchived);

        Assert.Equal("Manually maintained", (await verify.TranslationValues.SingleAsync(
            value => value.Key == "Res_Key")).Value);
        Assert.Equal("Repaired value", (await verify.TranslationValues.SingleAsync(
            value => value.Key == "Repair_Key")).Value);
        Assert.Equal("Valeur française", (await verify.TranslationValues.SingleAsync(
            value => value.Key == "Res_Fr_Key")).Value);
        Assert.False(await verify.TranslationEntries.AnyAsync(entry => entry.Key == "Res_De_Key"));
        Assert.False(await verify.TranslationEntries.AnyAsync(entry => entry.Key == "Self_Key"));
        Assert.False(await verify.TranslationValues.AnyAsync(value => value.Key == "Self_Key"));
        audit.Verify(log => log.LogAsync("Language.SourceScan.Completed", null, null, "tester",
            "superadmin", It.IsAny<object?>(), "info"), Times.Once);
    }

    [Fact]
    public async Task ScanSourceFilesAsync_WithAnEmptyRootCreatesNothing()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.Add(Language("en", isDefault: true));
            await db.SaveChangesAsync();
        }
        var audit = new Mock<IAuditLogger>();
        var service = new LanguageAdministrationService(factory, audit.Object,
            NullLogger<LanguageAdministrationService>.Instance);

        var discovered = await service.ScanSourceFilesAsync(_root, "tester", CancellationToken.None);

        Assert.Equal(0, discovered);
        await using var verify = factory.CreateDbContext();
        Assert.Empty(await verify.TranslationEntries.ToListAsync());
        audit.Verify(log => log.LogAsync("Language.SourceScan.Completed", null, null, "tester",
            "superadmin", It.IsAny<object?>(), "info"), Times.Once);
    }

    [Fact]
    public async Task ScanSourceFilesAsync_ObservesCancellation()
    {
        Write("Controllers/HomeController.cs", "class C { string A => Loc.T(\"Controller_Key\"); }");
        var service = new LanguageAdministrationService(new LanguageAdminInMemoryFactoryCoverageS09(),
            new Mock<IAuditLogger>().Object, NullLogger<LanguageAdministrationService>.Instance);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.ScanSourceFilesAsync(_root, "tester", cts.Token));
    }

    private void Write(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static string ResourceXml(params (string Key, string Value)[] entries) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><root>" +
        string.Concat(entries.Select(entry =>
            $"<data name=\"{entry.Key}\" xml:space=\"preserve\"><value>{entry.Value}</value></data>")) +
        "</root>";

    private static TranslationEntryEntity Entry(string key) => new()
    {
        Key = key, Category = "Shared", SourceGroup = "Old", IsArchived = false, UpdatedAtUtc = DateTime.UtcNow
    };

    private static LanguageEntity Language(string culture, bool enabled = true, bool isDefault = false) => new()
    {
        CultureCode = culture,
        EnglishName = culture,
        NativeName = culture,
        Direction = "LTR",
        IsEnabled = enabled,
        IsDefault = isDefault
    };
}
