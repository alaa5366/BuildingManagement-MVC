using BuildingManagementMvc.Models;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using System.Net;

namespace BuildingManagementMvc.Services;

/// <summary>Uploads wallet receipts as authenticated Cloudinary assets and retrieves them server-side.</summary>
public sealed class CloudinaryService
{
    private const int MaximumReceiptBytes = 12 * 1024 * 1024;
    private readonly Cloudinary? _cloudinary;
    private readonly ILogger<CloudinaryService> _logger;

    public CloudinaryService(IConfiguration config, ILogger<CloudinaryService> logger)
    {
        _logger = logger;
        var cloudName = config["Cloudinary:CloudName"];
        var apiKey = config["Cloudinary:ApiKey"];
        var apiSecret = config["Cloudinary:ApiSecret"];
        if (string.IsNullOrWhiteSpace(cloudName) ||
            string.IsNullOrWhiteSpace(apiKey) ||
            string.IsNullOrWhiteSpace(apiSecret))
        {
            _logger.LogWarning("[Cloudinary] Configuration missing");
            return;
        }

        _cloudinary = new Cloudinary(new Account(cloudName, apiKey, apiSecret));
        _cloudinary.Api.Secure = true;
    }

    /// <summary>Uploads an image using authenticated delivery; the browser never receives its Cloudinary URL.</summary>
    public async Task<ReceiptData?> UploadReceiptAsync(
        Stream imageStream, string fileName, string buildingId, string aptId,
        CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null)
        {
            _logger.LogError("[Cloudinary] Not configured");
            return null;
        }

        if (!imageStream.CanSeek || imageStream.Length <= 0 || imageStream.Length > MaximumReceiptBytes ||
            !ImageSniffer.IsAllowedImage(imageStream))
            return null;

        try
        {
            imageStream.Position = 0;
            var uploadParams = new ImageUploadParams
            {
                File = new FileDescription(Path.GetFileName(fileName), imageStream),
                Folder = $"buildings/{buildingId}/receipts",
                PublicId = $"receipt-{aptId}-{Guid.NewGuid():N}",
                Overwrite = false,
                Type = "authenticated",
                AccessMode = "authenticated"
            };

            var result = await _cloudinary.UploadAsync(uploadParams, cancellationToken);
            if (result.Error is not null || string.IsNullOrWhiteSpace(result.PublicId))
            {
                _logger.LogError("[Cloudinary] Authenticated receipt upload failed: {Error}",
                    result.Error?.Message ?? "Missing public ID");
                return null;
            }

            return new ReceiptData
            {
                // Do not persist or expose a CDN URL. Access is mediated by an authorized application endpoint.
                Url = "",
                Path = result.PublicId,
                DeliveryType = "authenticated",
                FileName = Path.GetFileName(fileName),
                FileSize = result.Bytes,
                FileType = NormalizeFileType(result.Format),
                Success = true
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Cloudinary] Authenticated receipt upload exception");
            return null;
        }
    }

    /// <summary>Downloads a receipt from Cloudinary only after the caller has authorized its owning deposit.</summary>
    public async Task<CloudinaryReceiptContent?> DownloadReceiptAsync(
        ReceiptData receipt, CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null || string.IsNullOrWhiteSpace(receipt.Path) ||
            receipt.Path.Length > 512 || receipt.Path.Contains("..", StringComparison.Ordinal) ||
            receipt.Path.Contains('\\') || receipt.Path.Contains('?') || receipt.Path.Contains('#'))
            return null;

        var deliveryType = receipt.DeliveryType?.ToLowerInvariant();
        if (deliveryType is not ("authenticated" or "upload"))
            return null;
        try
        {
            var url = _cloudinary.Api.UrlImgUp
                .Type(deliveryType)
                .Signed(deliveryType == "authenticated")
                .BuildUrl(receipt.Path);
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps ||
                !string.Equals(uri.Host, "res.cloudinary.com", StringComparison.OrdinalIgnoreCase))
                return null;

            using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode != HttpStatusCode.OK ||
                response.Content.Headers.ContentLength is > MaximumReceiptBytes)
                return null;

            var contentType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
            if (contentType is not ("image/jpeg" or "image/png" or "image/gif" or "image/webp" or "image/heic" or "image/heif"))
                return null;

            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            while (true)
            {
                var read = await input.ReadAsync(buffer, cancellationToken);
                if (read == 0) break;
                if (output.Length + read > MaximumReceiptBytes) return null;
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }

            var bytes = output.ToArray();
            if (!ImageSniffer.IsAllowedImage(bytes))
                return null;
            return new CloudinaryReceiptContent(bytes, contentType);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Cloudinary] Receipt retrieval failed for asset {PublicId}", receipt.Path);
            return null;
        }
    }

    private static string NormalizeFileType(string? format)
    {
        if (string.IsNullOrWhiteSpace(format)) return "";
        var value = format.Trim().ToLowerInvariant();
        if (value.StartsWith("image/", StringComparison.Ordinal)) value = value[6..];
        return value is "jpg" or "jpeg" ? "jpg" : value;
    }
}

/// <summary>Validated image bytes and media type returned by the server-side receipt downloader.</summary>
public sealed record CloudinaryReceiptContent(byte[] Bytes, string ContentType);
