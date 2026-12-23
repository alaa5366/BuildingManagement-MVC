using Xunit;

namespace BuildingManagement.Tests;

/// <summary>Keeps hand-written source files small enough to review and navigate.</summary>
public sealed class SourceFileSizeTests
{
    private const int MaximumLines = 800;

    [Fact]
    public void Hand_written_source_files_stay_below_the_line_limit()
    {
        var root = FindRepositoryRoot();
        Assert.NotNull(root);

        var folders = new[] { "Controllers", "Services", "Startup", "TagHelpers", "Models" };
        var offenders = new List<string>();

        foreach (var folder in folders)
        {
            var directory = Path.Combine(root!, "src", "BuildingManagement.Web", folder);
            if (!Directory.Exists(directory)) continue;

            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) ||
                    file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                    continue;

                var lines = File.ReadAllLines(file).Length;
                if (lines > MaximumLines)
                    offenders.Add($"{Path.GetRelativePath(root!, file)}: {lines} lines (limit {MaximumLines})");
            }
        }

        Assert.True(offenders.Count == 0,
            "Split these files into focused partial classes or services:" + Environment.NewLine +
            string.Join(Environment.NewLine, offenders));
    }

    private static string? FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "BuildingManagementMvc.slnx")))
            directory = directory.Parent;
        return directory?.FullName;
    }
}
