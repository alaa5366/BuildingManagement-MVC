using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using BuildingManagement.Mobile.Application;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Caching.Memory;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;


/// <summary>Mobile API endpoints for the General area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the General mobile endpoints (segment 1).</summary>
    private static void MapGeneralEndpoints1(IEndpointRouteBuilder endpoints)
    {
endpoints.MapGet("/api/v1/mobile/health/ready", async (MobileSessionStore store, CancellationToken ct) => await store.IsReadyAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.Json(new { status = "not_ready", reason = "mobile_session_schema_missing" }, statusCode: StatusCodes.Status503ServiceUnavailable));

endpoints.MapGet("/api/v1/mobile/info", () => Results.Ok(new
{
    name = "BuildingManagement Mobile API", version = "v1",
    supportedCultures = new[] { "ar", "en", "fr", "de" },
    roles = new[] { "resident", "admin", "superadmin" }
}));
    }
}
