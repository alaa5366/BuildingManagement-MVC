using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Options;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Data-protection key storage, key encryption and mobile API registration.
/// </summary>
public static class DataProtectionSetup
{
    /// <summary>
    /// Configures data protection and the mobile API. Returns the application
    /// encryption secret, or null for the SuperAdmin bootstrap command.
    /// </summary>
    public static string? Configure(WebApplicationBuilder builder, bool isSuperAdminBootstrapCommand)
    {
        if (isSuperAdminBootstrapCommand)
            return null;

        var dpKeysPath = builder.Configuration["DataProtection:KeysPath"];
        if (string.IsNullOrWhiteSpace(dpKeysPath))
        {
            dpKeysPath = builder.Environment.IsDevelopment()
                ? Path.Combine(builder.Environment.ContentRootPath, "keys")
                : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "private",
                    "BuildingManagement", "DataProtection-Keys"));
        }
        Directory.CreateDirectory(dpKeysPath);

        builder.Services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(dpKeysPath))
            .SetApplicationName("BuildingManagement");

        var encryptionSecret = ConfigSecrets.Require(builder.Configuration, "Encryption:SecretKey");
        var dpKeyHolder = new DataProtectionKeyHolder(encryptionSecret);
        builder.Services.AddSingleton(dpKeyHolder);
        builder.Services.Configure<KeyManagementOptions>(o => o.XmlEncryptor = new AesGcmXmlEncryptor(dpKeyHolder.Key));
        builder.Services.AddMobileApi(builder.Configuration, builder.Environment);

        return encryptionSecret;
    }
}
