using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Dependency-injection registrations for MVC and the application services.
/// </summary>
public static class ApplicationServices
{
    /// <summary>Registers controllers, views and the global MVC filters.</summary>
    public static void AddMvc(WebApplicationBuilder builder)
    {
        builder.Services.AddControllersWithViews(options =>
        {
            options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
            options.Filters.Add(new BuildingManagementMvc.Services.BuildingWriteLockFilter());
        })
            .AddViewLocalization()
            .AddDataAnnotationsLocalization(options =>
            {
                options.DataAnnotationLocalizerProvider = (type, factory) =>
                    new BuildingManagementMvc.Services.LocStringLocalizer();
            });
    }

    /// <summary>Registers the database context, health checks and every application service.</summary>
    public static void AddApplicationServices(WebApplicationBuilder builder)
    {
        var sqlConn = builder.Configuration.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(sqlConn))
            throw new InvalidOperationException("ConnectionStrings:Default مطلوب.");

        builder.Services.AddDbContextFactory<AppDbContext>(o =>
            o.UseSqlServer(sqlConn, sqlOptions =>
                sqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton<IAuthorizationPermissionCatalog, DefaultAuthorizationPermissionCatalog>();
        builder.Services.AddScoped<AuthorizationEvaluator>();
        builder.Services.AddScoped<ApartmentOwnershipService>();
        builder.Services.AddScoped<ApartmentAccessGrantService>();
        builder.Services.AddScoped<LegacyIdentityMappingService>();
        builder.Services.AddScoped<LedgerPostingService>();
        builder.Services.AddScoped<TargetWalletReadService>();
        builder.Services.AddScoped<TargetWalletAdjustmentWorkflowService>();
        builder.Services.AddScoped<TargetDepositWorkflowService>();
        builder.Services.AddScoped<TargetExpenseRevenueWorkflowService>();
        builder.Services.AddScoped<TargetFinanceReadService>();
        builder.Services.AddScoped<TargetAccountIdentityResolver>();
        builder.Services.AddScoped<TargetPollsService>();
        builder.Services.AddScoped<TargetMaintenanceService>();
        builder.Services.AddScoped<TargetWhatsAppService>();
        builder.Services.AddScoped<TargetQrService>();

        builder.Services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("Database", tags: new[] { "ready" });

        builder.Services.AddSingleton<BuildingSqlStore>();

        builder.Services.AddSingleton<BuildingsService>();
        builder.Services.AddScoped<ApartmentLifecycleService>();
        builder.Services.AddScoped<BuildingStructureService>();
        builder.Services.AddScoped<ApartmentRecoveryService>();
        builder.Services.AddScoped<RoleContextSelectionService>();
        builder.Services.AddScoped<IdentityLookupService>();
        builder.Services.AddScoped<DemoRequestService>();
        builder.Services.AddScoped<SaasPlatformQueryService>();
        builder.Services.AddScoped<SaasPlatformPlanService>();
        builder.Services.AddScoped<ApartmentWelcomeService>();
        builder.Services.AddScoped<BuildingCommandService>();
        builder.Services.AddSingleton<WalletService>();
        builder.Services.AddSingleton<ExpensesService>();
        builder.Services.AddSingleton<RevenuesService>();
        builder.Services.AddSingleton<AuditLogService>();
        builder.Services.AddScoped<ReportsService>();
        builder.Services.AddScoped<InvoiceService>();
        builder.Services.AddSingleton<InvoicePdfService>();
        builder.Services.AddSingleton<OcrService>();
        builder.Services.AddSingleton<TransactionParser>();
        builder.Services.AddSingleton<CloudinaryService>();
        builder.Services.AddScoped<WalletReceiptAccessService>();
        builder.Services.AddSingleton<ExcelTemplateService>();
        builder.Services.AddSingleton<ExcelImportService>();
        builder.Services.AddSingleton<QrSecurityService>();
        builder.Services.AddSingleton<MobileStreamTokenService>();
        builder.Services.AddSingleton<QrAuthService>();
        builder.Services.AddSingleton<LoginThrottle>();
        builder.Services.AddSingleton<TwoFactorService>();
        builder.Services.AddSingleton<SessionRevalidator>();
        builder.Services.AddSingleton<QrCodePdfService>();
        builder.Services.AddSingleton<QrGeneratorService>();
        builder.Services.AddSingleton<QrTokenStoreService>();
        builder.Services.AddScoped<TargetNotificationsService>();
        builder.Services.AddScoped<ImpersonationService>();

        builder.Services.AddScoped<SettingsService>();
        builder.Services.AddSingleton<LanguageAdministrationService>();

        builder.Services.AddSingleton<PresenceService>();
        builder.Services.AddScoped<BuildingMapService>();

        builder.Services.AddScoped<BackupService>();
        builder.Services.AddScoped<ScheduledBackupService>();
        if (BackgroundJobSettings.IsBackupSchedulerEnabled(builder.Configuration, builder.Environment))
            builder.Services.AddHostedService<BackupScheduler>();
        builder.Services.AddHostedService<TenantSubscriptionLifecycleService>();

        builder.Services.AddScoped<AuditLogQueryService>();
        builder.Services.AddScoped<ApplicationLogQueryService>();
        builder.Services.AddScoped<CategoriesService>();

        builder.Services.AddSingleton<AuditLogger>();
        builder.Services.AddSingleton<IAuditLogger>(provider => provider.GetRequiredService<AuditLogger>());
        builder.Services.AddScoped<AdminManagementService>();
        builder.Services.AddScoped<PersonPhoneCorrectionService>();
        builder.Services.AddScoped<ResidentAccountProvisioningService>();
        builder.Services.AddScoped<AccountManagementService>();
        builder.Services.AddScoped<IdentityGovernanceService>();

        builder.Services.AddSingleton<IEncryptionService, AesEncryptionService>();
        builder.Services.AddSingleton<DvrService>();
        builder.Services.AddHttpClient<MediaMtxService>();

        builder.Services.AddDistributedMemoryCache();

        builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        builder.Services.AddScoped<IdentityAccountAuthenticationService>();
        builder.Services.AddScoped<TenantProvisioningService>();
        // Singleton: ResidentsService is a singleton too, and the provisioner is stateless.
        builder.Services.AddSingleton<ITenantMembershipProvisioner, TenantMembershipProvisioner>();
        builder.Services.AddScoped<TenantSubscriptionAdministrationService>();
        builder.Services.AddScoped<TenantBillingService>();
        builder.Services.AddScoped<TenantMembershipManagementService>();
        builder.Services.AddScoped<TenantFeatureEntitlementService>();
        builder.Services.AddScoped<TenantPlatformStatusService>();
        builder.Services.AddSingleton<TenantSubscriptionAccessService>();
        builder.Services.AddSingleton<ResidentsService>();

        builder.Services.AddMemoryCache();
    }
}
