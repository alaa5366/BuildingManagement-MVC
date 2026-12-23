using System.Text.RegularExpressions;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Guards the Domain/Application boundary between the service areas: Finance, Tenancy and Identity
/// may only reference each other through explicit interfaces (or the allow-listed shared vocabulary).
/// A direct dependency on another area's class binds the areas together and must be replaced by
/// an interface declared by the owning area.
/// </summary>
public class ServiceAreaBoundaryTests
{
    private static readonly string[] Areas = ["Finance", "Tenancy", "Identity"];

    // Column 0 only: nested types are implementation details of their owner, not area vocabulary.
    private static readonly Regex TopLevelType = new(
        @"^(?:public|internal)\s+(?:sealed\s+|abstract\s+|static\s+|partial\s+)*(?:record|class|interface|enum|struct)\s+([A-Za-z_][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    // Shared vocabulary that may cross an area boundary even though it is not an interface.
    private static readonly Dictionary<string, string> Allowed = new()
    {
        ["TenantMembershipRole"] = "Tenancy enum that is part of the ITenantMembershipProvisioner contract"
    };

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "BuildingManagementMvc.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string[] SourceFiles(string root, string area) =>
        Directory.EnumerateFiles(
                Path.Combine(root, "src", "BuildingManagement.Web", "Services", area),
                "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) &&
                        !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .ToArray();

    private static IEnumerable<string> CodeLines(string file) =>
        File.ReadAllLines(file).Where(line =>
        {
            var trimmed = line.TrimStart();
            return !trimmed.StartsWith("//", StringComparison.Ordinal) &&
                   !trimmed.StartsWith("*", StringComparison.Ordinal) &&
                   !trimmed.StartsWith("/*", StringComparison.Ordinal);
        });

    [Fact]
    public void Service_areas_only_reference_each_other_through_interfaces()
    {
        var root = FindRoot();

        var declared = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var area in Areas)
            foreach (var file in SourceFiles(root, area))
                foreach (var line in File.ReadAllLines(file))
                {
                    var match = TopLevelType.Match(line);
                    if (match.Success && !declared.ContainsKey(match.Groups[1].Value))
                        declared[match.Groups[1].Value] = area;
                }

        var offenders = new List<string>();
        foreach (var area in Areas)
            foreach (var file in SourceFiles(root, area))
                foreach (var line in CodeLines(file))
                    foreach (var (type, owner) in declared)
                    {
                        if (owner == area || Allowed.ContainsKey(type)) continue;
                        if (type.Length > 1 && type[0] == 'I' && char.IsUpper(type[1])) continue;
                        if (Regex.IsMatch(line, $@"\b{Regex.Escape(type)}\b"))
                            offenders.Add($"{area} -> {owner}.{type} ({Path.GetFileName(file)})");
                    }

        Assert.True(offenders.Count == 0,
            "Reference the other area through an interface, or allow-list the shared type with a reason:" +
            Environment.NewLine + string.Join(Environment.NewLine, offenders.Distinct()));
    }
}
