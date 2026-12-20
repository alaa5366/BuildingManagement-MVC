namespace BuildingManagementMvc.Startup;

/// <summary>
/// Development-only configuration diagnostics (secrets are length-reported only).
/// </summary>
public static class DevelopmentDiagnostics
{
    /// <summary>Prints the configuration sources and the presence of required secrets.</summary>
    public static void PrintConfigurationSources(WebApplication app)
    {
        Console.WriteLine("=== Configuration Sources ===");
        if (app.Configuration is IConfigurationRoot root)
        {
            foreach (var source in root.Providers)
                Console.WriteLine($"  - {source}");
        }
        var cloudinaryName = app.Configuration["Cloudinary:CloudName"];
        var cloudinaryKey = app.Configuration["Cloudinary:ApiKey"];
        var cloudinarySecret = app.Configuration["Cloudinary:ApiSecret"];
        var excelKey = app.Configuration["Excel:SecretKey"];
        var qrKey = app.Configuration["Qr:SecretKey"];
        var encryptionKey = app.Configuration["Encryption:SecretKey"];
        var superAdminEmails = app.Configuration["Auth:SuperAdminEmails"];
        Console.WriteLine("==============================");
        Console.WriteLine($"  Cloudinary:CloudName            = {cloudinaryName ?? "NULL"}");
        Console.WriteLine($"  Cloudinary:ApiKey               = {(cloudinaryKey != null ? $"loaded ({cloudinaryKey.Length} chars)" : "NULL")}");
        Console.WriteLine($"  Cloudinary:ApiSecret            = {(cloudinarySecret != null ? $"loaded ({cloudinarySecret.Length} chars)" : "NULL")}");
        Console.WriteLine("==============================");
        Console.WriteLine($"  Excel:SecretKey                 = {(excelKey != null ? $"loaded ({excelKey.Length} chars)" : "NULL")}");
        Console.WriteLine($"  Qr:SecretKey                    = {(qrKey != null ? $"loaded ({qrKey.Length} chars)" : "NULL")}");
        Console.WriteLine($"  Encryption:SecretKey            = {(encryptionKey != null ? $"loaded ({encryptionKey.Length} chars)" : "NULL")}");
        Console.WriteLine("==============================");
        Console.WriteLine($"  Auth:SuperAdminEmails           = {(superAdminEmails != null ? "loaded" : "NULL")}");
        Console.WriteLine("==============================");
    }
}
