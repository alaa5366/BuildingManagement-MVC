using BuildingManagement.SqlServerIntegration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>Guards the newly added mobile workflows against accidental omission or anonymous exposure.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public sealed class MobileWorkflowEndpointRegistrationTests
{
    private static readonly (string Method, string Route)[] RequiredEndpoints =
    [
        ("POST", "/api/v1/mobile/building-management/apartments/{apartmentId}/quick-qr"),
        ("POST", "/api/v1/mobile/building-management/apartments/{apartmentId}/recovery-qr"),
        ("DELETE", "/api/v1/mobile/building-management/apartments/{apartmentId}/recovery-qr"),
        ("POST", "/api/v1/mobile/building-management/apartments/{apartmentId}/welcome"),
        ("POST", "/api/v1/mobile/wallet/parse-receipt"),
        ("POST", "/api/v1/mobile/whatsapp/templates"),
        ("DELETE", "/api/v1/mobile/whatsapp/templates/{id:guid}"),
        ("POST", "/api/v1/mobile/whatsapp/generate"),
        ("GET", "/api/v1/mobile/invoices/{month}/qr"),
        ("POST", "/api/v1/mobile/invoices/whatsapp"),
        ("GET", "/api/v1/mobile/invoices/issued/{invoiceNo}/qr"),
        ("DELETE", "/api/v1/mobile/media/dvrs/{id}")
    ];

    [SqlServerFact]
    public async Task New_mobile_workflows_are_registered_with_mobile_bearer_authorization()
    {
        await using var factory = new IntegrationAppFactory();
        _ = factory.CreateClient();

        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is not null)
            .ToList();

        var failures = new List<string>();
        foreach (var required in RequiredEndpoints)
        {
            var endpoint = routes.FirstOrDefault(e =>
                string.Equals(e.RoutePattern.RawText, required.Route, StringComparison.OrdinalIgnoreCase) &&
                e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(required.Method) == true);
            if (endpoint is null)
            {
                failures.Add($"Missing {required.Method} {required.Route}");
                continue;
            }

            var authorization = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
            if (!authorization.Any(a => string.Equals(a.Policy, "MobileBearer", StringComparison.Ordinal)))
                failures.Add($"{required.Method} {required.Route} is not protected by MobileBearer");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
