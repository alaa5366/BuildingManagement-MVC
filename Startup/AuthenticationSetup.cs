using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;
using System.Text.Json;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Cookie authentication, session, temp-data cookie and antiforgery configuration.
/// </summary>
public static class AuthenticationSetup
{
    /// <summary>Registers cookie authentication with its sign-in/revalidation events.</summary>
    public static void AddCookieAuthentication(WebApplicationBuilder builder, CookieSecurePolicy cookieSecurePolicy)
    {
        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.LoginPath = "/Account/LoginChoice";
                options.AccessDeniedPath = "/Home/AccessDenied";
                options.ExpireTimeSpan = TimeSpan.FromDays(7);
                options.SlidingExpiration = true;
                options.Cookie.Name = "bm_auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = cookieSecurePolicy;
                options.Cookie.SameSite = SameSiteMode.Lax;

                options.Events = new CookieAuthenticationEvents
                {
                    OnRedirectToLogin = async ctx =>
                    {
                        if (RequestClassifier.IsNonBrowserRequest(ctx.Request))
                        {
                            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                            ctx.Response.ContentType = "application/problem+json";
                            await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
                            {
                                type = "about:blank",
                                title = "Authentication required",
                                status = StatusCodes.Status401Unauthorized,
                                traceId = ctx.HttpContext.TraceIdentifier
                            }));
                            return;
                        }

                        ctx.Response.Redirect(ctx.RedirectUri);
                    },
                    OnRedirectToAccessDenied = async ctx =>
                    {
                        if (RequestClassifier.IsNonBrowserRequest(ctx.Request))
                        {
                            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                            ctx.Response.ContentType = "application/problem+json";
                            await ctx.Response.WriteAsync(JsonSerializer.Serialize(new
                            {
                                type = "about:blank",
                                title = "Access denied",
                                status = StatusCodes.Status403Forbidden,
                                traceId = ctx.HttpContext.TraceIdentifier
                            }));
                            return;
                        }

                        var reason = ctx.HttpContext.Items["AccessDeniedReason"]?.ToString() ?? "PermissionDenied";
                        var target = Microsoft.AspNetCore.Http.Extensions.UriHelper.BuildRelative(
                            ctx.Request.PathBase,
                            options.AccessDeniedPath,
                            Microsoft.AspNetCore.Http.QueryString.Create("reason", reason));
                        ctx.Response.Redirect(target);
                    },
                    OnValidatePrincipal = async ctx =>
                    {
                        var revalidator = ctx.HttpContext.RequestServices.GetRequiredService<SessionRevalidator>();

                        SessionRevalidator.Result result;
                        try
                        {
                            result = await revalidator.ValidateAsync(ctx.Principal!);
                        }
                        catch (Exception ex)
                        {
                            var logger = ctx.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                            logger.LogError(ex, "[SessionRevalidator] Failed to validate principal; rejecting the session");
                            ctx.RejectPrincipal();
                            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                            return;
                        }

                        if (!result.Valid)
                        {
                            ctx.RejectPrincipal();
                            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                            return;
                        }

                        if (result.Permissions != null)
                        {
                            var current = ctx.Principal!.FindAll("perm").Select(c => c.Value).OrderBy(x => x);
                            var fresh = result.Permissions.Distinct().OrderBy(x => x);

                            if (!current.SequenceEqual(fresh))
                            {
                                var old = ctx.Principal!.Identities.First();
                                var updated = new ClaimsIdentity(
                                    old.Claims.Where(c => c.Type != "perm"),
                                    old.AuthenticationType, old.NameClaimType, old.RoleClaimType);

                                foreach (var p in fresh)
                                    updated.AddClaim(new Claim("perm", p));

                                ctx.ReplacePrincipal(new ClaimsPrincipal(updated));
                                ctx.ShouldRenew = true;
                            }
                        }
                    }
                };
            });

        builder.Services.AddAuthorization();
    }

    /// <summary>Registers session, temp-data cookie and antiforgery cookies.</summary>
    public static void AddSessionTempDataAndAntiforgery(WebApplicationBuilder builder, CookieSecurePolicy cookieSecurePolicy)
    {
        builder.Services.AddSession(options =>
        {
            options.IdleTimeout = TimeSpan.FromMinutes(30);
            options.Cookie.HttpOnly = true;
            options.Cookie.IsEssential = true;
            options.Cookie.Name = "bm_session";
            options.Cookie.SecurePolicy = cookieSecurePolicy;
        });

        builder.Services.Configure<Microsoft.AspNetCore.Mvc.CookieTempDataProviderOptions>(options =>
        {
            options.Cookie.Name = "bm_tempdata";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = cookieSecurePolicy;
            options.Cookie.SameSite = SameSiteMode.Lax;
        });

        builder.Services.AddAntiforgery(options =>
        {
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = cookieSecurePolicy;
            options.Cookie.SameSite = SameSiteMode.Lax;
        });
    }
}
