namespace BuildingManagementMvc.Services;

/// <summary>Rejects path traversal and ambiguous paths before proxying an HLS resource.</summary>
public static class HlsStreamResourcePolicy
{
    /// <summary>Validates and normalizes a relative HLS playlist or segment path without allowing traversal.</summary>
    /// <param name="resource">The relative resource reference from the HLS playlist.</param>
    /// <param name="normalized">The validated path with normalized separators.</param>
    /// <returns>True when the path is safe to request from the configured camera stream.</returns>
    public static bool TryNormalize(string? resource, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(resource) || resource.Length > 512)
            return false;

        string decoded;
        try { decoded = Uri.UnescapeDataString(resource); }
        catch (UriFormatException) { return false; }

        if (decoded.Length == 0 || decoded.StartsWith('/') || decoded.Contains('\\') ||
            decoded.Contains(':') || decoded.Contains('?') || decoded.Contains('#') ||
            decoded.Any(char.IsControl))
            return false;

        var segments = decoded.Split('/');
        if (segments.Length is 0 or > 8 || segments.Any(segment =>
                segment.Length is 0 or > 128 || segment is "." or ".." ||
                segment.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_'))))
            return false;

        normalized = string.Join('/', segments);
        return true;
    }
}
