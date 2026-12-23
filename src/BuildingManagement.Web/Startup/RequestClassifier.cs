namespace BuildingManagementMvc.Startup;

/// <summary>
/// Classifies requests that are not browser page navigations (API and JSON clients).
/// </summary>
public static class RequestClassifier
{
    /// <summary>
    /// Returns true when the request targets the API or explicitly asks for JSON
    /// instead of an HTML page.
    /// </summary>
    public static bool IsNonBrowserRequest(HttpRequest request) =>
        request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(request.Headers["X-Requested-With"].ToString(), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase) ||
        (request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase) &&
         !request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase));
}
