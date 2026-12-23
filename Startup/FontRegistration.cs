using QuestPDF.Drawing;
using Serilog;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Registers the bundled TrueType fonts with QuestPDF at startup.
/// </summary>
public static class FontRegistration
{
    /// <summary>Registers every <c>*.ttf</c> file from <c>wwwroot/fonts</c>.</summary>
    public static void Register(WebApplication app)
    {
        var fontsDir = Path.Combine(app.Environment.WebRootPath, "fonts");

        if (!Directory.Exists(fontsDir))
        {
            Log.Warning("Fonts directory was not found at {FontsDirectory}", fontsDir);
            return;
        }

        foreach (var fontFile in Directory.GetFiles(fontsDir, "*.ttf"))
        {
            try
            {
                using var stream = File.OpenRead(fontFile);
                FontManager.RegisterFont(stream);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to register font {FontFile}", Path.GetFileName(fontFile));
            }
        }
    }
}
