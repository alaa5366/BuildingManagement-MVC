using System.Buffers.Binary;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers OcrService input handling that does not require the Tesseract language models:
/// empty and non-seekable streams, unsupported image payloads, images whose dimensions are
/// invalid or exceed the OCR pixel limit, and the missing-model short circuit. Real
/// recognition is covered by OcrServiceImageTests because it depends on traineddata models.
/// </summary>
public sealed class OcrServiceInputCoverageS14Tests
{
    [Fact]
    public void ExtractText_ReturnsEmptyForAnEmptySeekableStream()
    {
        var service = CreateService();
        using var stream = new MemoryStream();

        Assert.Equal(string.Empty, service.ExtractText(stream));
    }

    [Fact]
    public void ExtractText_ReturnsEmptyForAnEmptyNonSeekableStream()
    {
        var service = CreateService();
        using var stream = new NonSeekableStream(new MemoryStream());

        Assert.Equal(string.Empty, service.ExtractText(stream));
    }

    [Fact]
    public void ExtractText_ReturnsEmptyForUnsupportedImageBytes()
    {
        var service = CreateService();
        using var stream = new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8]);

        Assert.Equal(string.Empty, service.ExtractText(stream));
    }

    [Fact]
    public void ExtractText_ReturnsEmptyWhenTheLanguageModelsAreMissing()
    {
        var service = CreateService();
        using var stream = new MemoryStream(CreatePngHeaderWithEmptyData(12, 12));

        Assert.Equal(string.Empty, service.ExtractText(stream));
    }

    [Theory]
    [InlineData(0, 12)]
    [InlineData(12, 0)]
    [InlineData(6000, 5001)]
    public void ExtractText_ReturnsEmptyWhenImageDimensionsAreInvalidOrOverTheLimit(int width, int height)
    {
        var service = CreateService();
        using var stream = new MemoryStream(CreatePngHeaderWithEmptyData(width, height));

        Assert.Equal(string.Empty, service.ExtractText(stream));
    }

    private static OcrService CreateService() =>
        new(
            new TestEnvironment(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))),
            NullLogger<OcrService>.Instance);

    /// <summary>
    /// Builds a structurally valid PNG (signature, IHDR, empty IDAT and IEND) so Skia can
    /// create a codec for it while the pixel data itself stays trivial.
    /// </summary>
    private static byte[] CreatePngHeaderWithEmptyData(int width, int height)
    {
        using var stream = new MemoryStream();
        stream.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
        header[8] = 8; // bit depth
        header[9] = 6; // RGBA color type
        WriteChunk(stream, "IHDR", header);
        WriteChunk(stream, "IDAT", [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01]);
        WriteChunk(stream, "IEND", []);

        return stream.ToArray();
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        stream.Write(length);

        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes);
        stream.Write(data);

        Span<byte> crc = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, ComputeCrc32(typeBytes, data));
        stream.Write(crc);
    }

    private static uint ComputeCrc32(byte[] type, byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in type)
            crc = Update(crc, value);
        foreach (var value in data)
            crc = Update(crc, value);
        return crc ^ 0xFFFFFFFFu;

        static uint Update(uint current, byte value)
        {
            current ^= value;
            for (var bit = 0; bit < 8; bit++)
                current = (current & 1) != 0 ? (current >> 1) ^ 0xEDB88320u : current >> 1;
            return current;
        }
    }

    private sealed class NonSeekableStream(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class TestEnvironment(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "BuildingManagement.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
