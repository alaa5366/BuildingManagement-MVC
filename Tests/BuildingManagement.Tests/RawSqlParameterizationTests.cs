using System.Text.RegularExpressions;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Guards the raw-SQL audit (findings DB9/L4): application code must use parameterized
/// <c>ExecuteSqlInterpolated</c>/<c>FromSqlInterpolated</c> or <c>ExecuteSqlRaw</c> with
/// <c>SqlParameter</c> values, never an interpolated string passed to a Raw method.
/// </summary>
public sealed class RawSqlParameterizationTests
{
    private static readonly Regex RawCall = new(
        @"\b(?:ExecuteSqlRaw(?:Async)?|FromSqlRaw)\s*(?:<[^>]+>)?\s*\(\s*\$?(?:""|@""|""""""|\$"""")",
        RegexOptions.Compiled);

    [Fact]
    public void Application_raw_sql_does_not_interpolate_user_values()
    {
        var root = FindRepositoryRoot();
        Assert.NotNull(root);
        var offenders = new List<string>();

        foreach (var folder in new[] { "Data", "Services", "Controllers", "Startup" })
        {
            var directory = Path.Combine(root!, folder);
            if (!Directory.Exists(directory)) continue;

            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) ||
                    file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                    continue;

                var content = File.ReadAllText(file);
                foreach (Match match in RawCall.Matches(content))
                {
                    if (match.Value.Contains('$'))
                        offenders.Add($"{Path.GetRelativePath(root!, file)}: {match.Value}");
                }
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void Empty_catch_blocks_in_application_code_explain_their_intent()
    {
        var root = FindRepositoryRoot();
        Assert.NotNull(root);
        var emptyCatch = new Regex(@"catch\s*(?:\([^)]*\))?\s*\{\s*\}", RegexOptions.Compiled);
        var offenders = new List<string>();

        foreach (var folder in new[] { "Data", "Services", "Controllers", "Startup" })
        {
            var directory = Path.Combine(root!, folder);
            if (!Directory.Exists(directory)) continue;

            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) ||
                    file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
                    continue;

                var lines = File.ReadAllLines(file);
                for (var i = 0; i < lines.Length; i++)
                {
                    if (!emptyCatch.IsMatch(lines[i])) continue;
                    var previous = i > 0 ? lines[i - 1].Trim() : "";
                    var inline = lines[i].Contains("/*");
                    if (!previous.StartsWith("//") && !inline)
                        offenders.Add($"{Path.GetRelativePath(root!, file)}:{i + 1}: {lines[i].Trim()}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "Document why each empty catch is intentional (finding L4):" + Environment.NewLine +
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
