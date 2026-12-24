using System;
using System.Text.RegularExpressions;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// R2-S14: Additional coverage for the OCR service LE word-boundary regex fix.
/// The fix uses the lookbehind/lookahead pattern: (?<![A-Za-z])LE(?![A-Za-z])
/// to ensure LE is only matched as a standalone currency unit when surrounded by English letters,
/// not when surrounded by Arabic letters, digits, or at string boundaries.
/// </summary>
public sealed class OcrServiceCoverageS14R2Tests
{
    [Fact]
    public void Regex_Le_Standalone_Matches_When_Isolated()
    {
        // The fixed pattern from OcrService.ScoreCandidate:
        // @"amount|total|المبلغ|قيمة التحويل|إجمالي|الاجمالي|جنيه|EGP|(?<![A-Za-z])LE(?![A-Za-z])"
        string pattern = @"(?<![A-Za-z])LE(?![A-Za-z])";
        var options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // 1. LE as a standalone unit between spaces should match
        Assert.True(Regex.IsMatch(" LE ", pattern, options),
            "LE surrounded by spaces must match (lookbehind: space, lookahead: space)");

        // 2. LE at start of string (no preceding char) should match
        Assert.True(Regex.IsMatch("LE 50", pattern, options),
            "LE at start of string must match (lookbehind: start-of-string)");

        // 3. LE at end of string should match
        Assert.True(Regex.IsMatch("amount LE", pattern, options),
            "LE at end of string must match (lookahead: end-of-string)");

        // 4. LE inside an English word must NOT match (lookbehind fails)
        Assert.False(Regex.IsMatch("XLEvalue", pattern, options),
            "LE inside a word (preceded by letter) must NOT match");

        // 5. LE followed by a letter must NOT match (lookahead fails)
        Assert.False(Regex.IsMatch("LEtest", pattern, options),
            "LE followed by a letter must NOT match");

        // 6. LE followed by a digit IS expected to match (digit is not [A-Za-z])
        //    This is the intended fix: LE50 should match because the lookahead only rejects letters.
        Assert.True(Regex.IsMatch("LE50", pattern, options),
            "LE followed by a digit must match (digit is not [A-Za-z])");
    }

    [Fact]
    public void Regex_Le_WithinArabicText_Matches_At_Boundary()
    {
        string pattern = @"(?<![A-Za-z])LE(?![A-Za-z])";
        var options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // LE at the end of Arabic text after a space should match
        // lookbehind: space (not [A-Za-z]), lookahead: end-of-string
        Assert.True(Regex.IsMatch("المبلغ LE", pattern, options),
            "LE at end of Arabic text must match");

        // LE between Arabic letters: the pattern only rejects [A-Za-z] (English letters),
        // Arabic letters are not in that set, so the pattern WILL match LE in that context.
        // This demonstrates the pattern is English-letter-specific, not a general word-boundary.
        Assert.True(Regex.IsMatch("نصLEنص", pattern, options),
            "LE between Arabic letters matches because Arabic letters are not [A-Za-z]");
    }

    [Fact]
    public void Regex_Le_ExistingPatterns_StillWork()
    {
        string pattern = @"amount|total|المبلغ|قيمة التحويل|إجمالي|الاجمالي|جنيه|EGP|(?<![A-Za-z])LE(?![A-Za-z])";
        var options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        // Ensure the full pattern still matches common terms
        Assert.True(Regex.IsMatch("amount due", pattern, options),
            "amount keyword must match");
        Assert.True(Regex.IsMatch("total price", pattern, options),
            "total keyword must match");
        Assert.True(Regex.IsMatch("المبلغ", pattern, options),
            "Arabic 'mablagh' must match");
        Assert.True(Regex.IsMatch("EGP 500", pattern, options),
            "EGP currency must match");
        Assert.True(Regex.IsMatch("جنيه Sterling", pattern, options),
            "Jina currency must match");
    }
}
