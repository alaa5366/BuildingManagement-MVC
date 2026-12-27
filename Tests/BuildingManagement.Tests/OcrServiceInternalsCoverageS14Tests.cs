using System.Reflection;
using BuildingManagementMvc.Services;
using Tesseract;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the private static helpers on OcrService (stream reading, candidate scoring and
/// receipt-quality heuristics) directly through reflection. In production these run inside
/// Tesseract OCR passes, which require the downloaded traineddata models; invoking them in
/// isolation keeps these tests deterministic and model-free.
/// </summary>
public sealed class OcrServiceInternalsCoverageS14Tests
{
    private const string CompleteReceiptText =
        "Transfer receipt total amount EGP 1,250.75 reference TX-001 completed successfully and accepted.";

    private static readonly Type ServiceType = typeof(OcrService);

    [Fact]
    public void ReadFully_RewindsASeekableStreamBeforeReading()
    {
        using var stream = new MemoryStream([10, 20, 30, 40]);
        stream.Position = 2;

        var bytes = ReadFully(stream);

        Assert.Equal(new byte[] { 10, 20, 30, 40 }, bytes);
    }

    [Fact]
    public void ReadFully_ReadsANonSeekableStreamToTheEnd()
    {
        using var stream = new NonSeekableStream(new MemoryStream([10, 20, 30, 40]));

        var bytes = ReadFully(stream);

        Assert.Equal(new byte[] { 10, 20, 30, 40 }, bytes);
    }

    [Fact]
    public void ReadFully_ReturnsAnEmptyArrayForAnEmptyStream()
    {
        using var stream = new MemoryStream();

        Assert.Empty(ReadFully(stream));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ScoreCandidate_ReturnsZeroForBlankText(string text)
    {
        Assert.Equal(0d, ScoreCandidate(text, 0.9f));
    }

    [Fact]
    public void ScoreCandidate_ReturnsZeroForNullText()
    {
        Assert.Equal(0d, ScoreCandidate(null!, 0.9f));
    }

    [Fact]
    public void ScoreCandidate_UsesConfidenceAndTextLengthForPlainText()
    {
        const string text = "plain receipt text";

        var score = ScoreCandidate(text, 0.5f);

        Assert.Equal(0.325d + (text.Length / 500d) * 0.08d, score, 6);
    }

    [Fact]
    public void ScoreCandidate_ClampsConfidenceToTheUnitRange()
    {
        const string text = "x";

        Assert.Equal(0.65d + (text.Length / 500d) * 0.08d, ScoreCandidate(text, 2.5f), 6);
        Assert.Equal((text.Length / 500d) * 0.08d, ScoreCandidate(text, -1f), 6);
    }

    [Fact]
    public void ScoreCandidate_AppliesTheLengthBonusUpToItsMaximum()
    {
        Assert.Equal(0.08d, ScoreCandidate(new string('x', 1000), 0f), 6);
    }

    [Fact]
    public void ScoreCandidate_RewardsAmountKeywords()
    {
        Assert.Equal(
            ScoreCandidate("xxxxx", 0f) + 0.10d,
            ScoreCandidate("total", 0f),
            6);
    }

    [Fact]
    public void ScoreCandidate_RewardsReferenceKeywords()
    {
        Assert.Equal(
            ScoreCandidate("xxxxxxxxx", 0f) + 0.07d,
            ScoreCandidate("reference", 0f),
            6);
    }

    [Fact]
    public void ScoreCandidate_RewardsStatusKeywords()
    {
        Assert.Equal(
            ScoreCandidate("xxxxxxxxxx", 0f) + 0.10d,
            ScoreCandidate("successful", 0f),
            6);
    }

    [Fact]
    public void ScoreCandidate_RewardsArabicAmountReferenceAndStatusKeywords()
    {
        const string arabic = "المبلغ رقم العملية نجاح";

        var expected = (arabic.Length / 500d) * 0.08d + 0.10d + 0.07d + 0.10d;

        Assert.Equal(expected, ScoreCandidate(arabic, 0f), 6);
    }

    [Fact]
    public void ScoreCandidate_PrefersTextWithAParseableAmountWhenConfidenceIsComparable()
    {
        const string withoutAmount = "Transaction Successful\nReference 602478885511" + " xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx";
        const string withAmount = "Transaction Successful\n1,702 EcP\nReference 602478885511" + " xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx";

        Assert.True(ScoreCandidate(withAmount, 0.76f) > ScoreCandidate(withoutAmount, 0.76f));
    }

    [Fact]
    public void ScoreCandidate_PrefersParseableAmountEvenWhenBaseScoreIsLower()
    {
        // A noisier, longer text without a parseable amount can outscore a shorter
        // text whose amount the parser can extract (e.g. "200 Ecp" vs text without it).
        const string withoutAmount = "Transaction Successful\nReference 497199410017\n24 Dec 2026 04:58 PM" + " xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx";
        const string withAmount = "Transaction Successful\n200 Ecp\nReference 497199410017\n24 Dec 2026 04:58 PM" + " xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx";

        Assert.True(ScoreCandidate(withAmount, 0.70f) > ScoreCandidate(withoutAmount, 0.90f));
    }

    [Fact]
    public void IsGoodEnough_RejectsLowConfidence()
    {
        Assert.False(IsGoodEnough(CompleteReceiptText, 0.9d, 0.5f));
    }

    [Fact]
    public void IsGoodEnough_RejectsShortText()
    {
        Assert.False(IsGoodEnough("total successful", 0.9d, 0.9f));
    }

    [Fact]
    public void IsGoodEnough_RequiresAnAmountIndicator()
    {
        Assert.False(IsGoodEnough(Pad("reference TX-001"), 0.9d, 0.9f));
    }

    [Fact]
    public void IsGoodEnough_RequiresAReferenceOrStatusIndicator()
    {
        Assert.False(IsGoodEnough(Pad("total"), 0.9d, 0.9f));
    }

    [Fact]
    public void IsGoodEnough_RejectsAWeakOverallScore()
    {
        Assert.False(IsGoodEnough(CompleteReceiptText, 0.67d, 0.9f));
    }

    [Fact]
    public void IsGoodEnough_AcceptsAConfidentCompleteReceiptAtTheBoundaries()
    {
        Assert.True(IsGoodEnough(CompleteReceiptText, 0.68d, 0.78f));
    }

    [Fact]
    public void IsGoodEnough_AcceptsAnArabicReceipt()
    {
        Assert.True(IsGoodEnough(Pad("المبلغ مرجع نجاح"), 0.9d, 0.9f));
    }

    private static string Pad(string text) => new string('x', 60) + " " + text;

    private static byte[] ReadFully(Stream stream) =>
        (byte[])InvokeStatic(nameof(ReadFully), stream)!;

    private static double ScoreCandidate(string text, float confidence) =>
        (double)InvokeStatic(nameof(ScoreCandidate), text, confidence)!;

    private static bool IsGoodEnough(string text, double score, float confidence)
    {
        var method = GetMethod(nameof(IsGoodEnough));
        var argument = Activator.CreateInstance(
            method.GetParameters()[0].ParameterType,
            text,
            score,
            confidence,
            "test-variant",
            PageSegMode.Auto,
            null)!;

        return (bool)method.Invoke(null, [argument])!;
    }

    private static object? InvokeStatic(string name, params object?[] arguments) =>
        GetMethod(name).Invoke(null, arguments);

    private static MethodInfo GetMethod(string name) =>
        ServiceType.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException($"OcrService.{name} was not found.");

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
}
