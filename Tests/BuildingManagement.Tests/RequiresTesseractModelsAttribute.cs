using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Marks receipt-image OCR tests as model-dependent integration tests. They run normally
/// wherever the pinned local Tesseract models are installed and are explicitly skipped
/// in environments that intentionally do not restore or bundle those external model files.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresTesseractModelsFactAttribute : FactAttribute
{
    public RequiresTesseractModelsFactAttribute()
    {
        if (!TesseractModelAvailability.HasRequiredModels)
            Skip = TesseractModelAvailability.SkipReason;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresTesseractModelsTheoryAttribute : TheoryAttribute
{
    public RequiresTesseractModelsTheoryAttribute()
    {
        if (!TesseractModelAvailability.HasRequiredModels)
            Skip = TesseractModelAvailability.SkipReason;
    }
}

internal static class TesseractModelAvailability
{
    private static readonly string[] RequiredModels =
    [
        "eng.traineddata",
        "ara.traineddata",
        "osd.traineddata"
    ];

    private static readonly Lazy<string?> MissingModels = new(FindMissingModels);

    public static bool HasRequiredModels => MissingModels.Value is null;

    public static string SkipReason =>
        MissingModels.Value is { } missing
            ? $"OCR image integration test requires locally installed Tesseract models; missing: {missing}. GitHub Actions intentionally does not download OCR models."
            : "Required Tesseract models are available.";

    private static string? FindMissingModels()
    {
        var root = FindRepositoryRoot();
        if (root is null)
            return string.Join(", ", RequiredModels);

        var directory = Path.Combine(root, "App_Data", "tessdata");
        var missing = RequiredModels
            .Where(name => !File.Exists(Path.Combine(directory, name)))
            .ToArray();

        return missing.Length == 0 ? null : string.Join(", ", missing);
    }

    private static string? FindRepositoryRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var current = new DirectoryInfo(start);
            while (current is not null)
            {
                if (File.Exists(Path.Combine(current.FullName, "BuildingManagementMVC.slnx")))
                    return current.FullName;

                current = current.Parent;
            }
        }

        return null;
    }
}
