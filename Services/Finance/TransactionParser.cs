using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Extracts payment fields from OCR text produced by bank, wallet and instant-transfer receipts.
/// Values remain guesses: this parser never authorizes or posts a payment.
/// </summary>
public class TransactionParser
{
    private static readonly Regex AmountLabelRegex = new(
        @"(?:amount|transfer\s+amount|payment\s+amount|total\s+amount|paid\s+amount|المبلغ(?:\s+المحول)?|قيمة\s+التحويل|مبلغ\s+التحويل|إجمالي\s+المبلغ|اجمالي\s+المبلغ)\s*[:：\-]?\s*(?<amount>[0-9٠-٩۰-۹][0-9٠-٩۰-۹,٬.٫]*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex CurrencyAmountRegex = new(
        @"(?<amount>[0-9٠-٩۰-۹](?:[0-9٠-٩۰-۹,٬.٫]*[0-9٠-٩۰-۹])?)(?:\s*)(?<![\p{L}])(?:E[GC]P|LE\b|L\.E\b|ج\.?م\.?|جنيه(?:\s+مصري)?|Egyptian\s+Pounds?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex AmountCurrencyPrefixRegex = new(
        @"(?<![\p{L}])(?:EGP|LE\b|L\.E\b|ج\.?م\.?|جنيه(?:\s+مصري)?|Egyptian\s+Pounds?)(?:\s|[\u200E\u200F\u061C])*[:：\-]?\s*(?<amount>[0-9٠-٩۰-۹][0-9٠-٩۰-۹,٬.٫]*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Bilingual instant-transfer receipts often render the amount line before its
    // "Transfer Amount" label because of right-to-left layout ordering.
    private static readonly Regex AmountBeforeLabelRegex = new(
        @"(?<![\d.,/٫٬-])(?<amount>[0-9]{1,3}(?:[,٬][0-9]{3})+(?:[.٫][0-9]{1,2})?|[0-9]{2,7}(?:[.,٫٬][0-9]{1,2})?)(?![\d.,/٫٬-])[^\d]{0,20}(?:transfer\s+amount|payment\s+amount|total\s+amount|amount|المبلغ(?:\s+المحول)?|قيمة\s+التحويل|مبلغ\s+التحويل|إجمالي\s+المبلغ|اجمالي\s+المبلغ)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Arabic wallet screens often show a comma-grouped amount next to a garbled
    // currency glyph (e.g. "60,000 5", "معع5,000"). Comma grouping is strong
    // enough to distinguish amounts from plain account or reference numbers.
    private static readonly Regex CommaGroupedAmountRegex = new(
        @"(?<![\d.,/٫٬-])(?<amount>[0-9]{1,3}(?:[,٬][0-9]{3})+(?:[.٫][0-9]{1,2})?)(?![\d.,/٫٬-])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Two-to-three-glyph OCR renderings of "ج.م" glued to a plain integer (e.g. "مجع500").
    private static readonly Regex GarbledCurrencyPrefixAmountRegex = new(
        @"(?<![\p{L}\d])(?:مجع|معع|مج|مع)\s*(?<amount>[0-9]{2,7})(?![\d.,٫٬])",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex ReferenceLabelRegex = new(
        @"(?:reference(?:\s*(?:no\.?|number|id))?|ref\.?\s*(?:no\.?|number)?|transaction\s*(?:id|no\.?|number)|txn\s*(?:id|no\.?)|payment\s*id|رقم\s*(?:العملية|المرجع|التحويل|الإيصال)|رقم\s*العمليه|مرجع\s*العملية)\s*[:：#\-]?\s*(?<reference>[A-Z0-9][A-Z0-9\-/]{5,})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex DateRegex = new(
        @"(?<date>\b(?:[0-3]?\d[/-][01]?\d[/-](?:20)?\d{2}|(?:20\d{2})[/-][01]?\d[/-][0-3]?\d|[0-3]?\d\s+(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)\s+20\d{2}(?:\s+\d{1,2}:\d{2}\s*(?:AM|PM)?)?)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex SuccessRegex = new(
        @"transaction\s+successful|payment\s+successful|transfer\s+successful|successfully\s+(?:sent|transferred|paid)|\bsuccess\b|\bcompleted\b|\bpaid\b|\bapproved\b|تم\s+(?:التحويل|الدفع|تنفيذ\s+العملية)\s+بنجاح|تمت\s+(?:العملية|عملية\s+التحويل)(?:\s+بنجاح)?|ناجح(?:ة)?|مكتمل(?:ة)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex FailureRegex = new(
        @"transaction\s+failed|payment\s+failed|transfer\s+failed|\bfailed\b|\bdeclined\b|\brejected\b|\bunsuccessful\b|\bnot\s+completed\b|\bnot\s+successful\b|فشل(?:ت)?|غير\s+ناجح(?:ة)?|مرفوض(?:ة)?|تعذر\s+(?:التحويل|الدفع|إتمام)|لم\s+تتم\s+(?:العملية|عملية\s+التحويل)|لم\s+يكتمل|لم\s+ي[تن]م\s+تنفيذ|يرجى\s+المحاولة",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex PendingRegex = new(
        @"\bpending\b|\bprocessing\b|\bin\s+progress\b|\binitiated\b|under\s+review|قيد\s*التنفيذ|قيد\s*الإنتظار|جار(?:ي|ية)\s+التنفيذ|تحت\s+المعالجة|معلقة|قيد\s+المراجعة",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Parses OCR text without treating an uncertain status as a successful payment.</summary>
    public TransactionData? Parse(string ocrText)
    {
        if (string.IsNullOrWhiteSpace(ocrText))
            return null;

        var normalized = NormalizeDigits(ocrText).Replace("\r", "");
        var data = new TransactionData { RawText = ocrText };

        // Try amount extractors in descending reliability order. A comma-grouped
        // number (e.g. "7,250") is a strong currency-formatting signal, so it is
        // preferred over a bare integer that merely happens to sit before an
        // "Amount" label in an RTL receipt layout.
        var amount = TryExtractAmount(normalized);
        data.Amount = amount;

        var accountMatch = Regex.Match(normalized, @"(?<![A-Z0-9])(80202\d{10,14})(?!\d)", RegexOptions.IgnoreCase);
        if (accountMatch.Success)
            data.RecipientAccount = accountMatch.Groups[1].Value;
        else
        {
            var ibanMatch = Regex.Match(normalized, @"\bEG\d{2}([0-9]{14,30})\b", RegexOptions.IgnoreCase);
            if (ibanMatch.Success)
                data.RecipientAccount = ibanMatch.Groups[1].Value;
        }

        var referenceMatch = ReferenceLabelRegex.Match(normalized);
        if (referenceMatch.Success)
            data.Reference = referenceMatch.Groups["reference"].Value.Trim();
        else
        {
            // When OCR garbles the "Reference" label, skip the recipient account so
            // it is never reported as the transaction reference.
            foreach (Match fallback in Regex.Matches(normalized, @"(?<!\d)(\d{10,18})(?!\d)"))
            {
                var candidate = fallback.Groups[1].Value;
                // Egyptian mobile numbers identify the recipient, not the transaction.
                if (Regex.IsMatch(candidate, @"^01[0125][0-9]{8}$") ||
                    candidate == data.RecipientAccount ||
                    candidate == data.Amount.ToString(CultureInfo.InvariantCulture))
                    continue;

                data.Reference = candidate;
                break;
            }
        }

        var dateMatch = DateRegex.Match(normalized);
        if (dateMatch.Success)
            data.Date = dateMatch.Groups["date"].Value.Trim();

        // Failure has precedence: a receipt may contain both a generic "success"
        // heading and a later explicit failure/reversal status.
        data.IsFailed = FailureRegex.IsMatch(normalized);
        data.IsPending = !data.IsFailed && PendingRegex.IsMatch(normalized);
        data.IsSuccessful = !data.IsFailed && !data.IsPending && SuccessRegex.IsMatch(normalized);
        data.Status = data.IsFailed ? "FAILED"
            : data.IsPending ? "PENDING"
            : data.IsSuccessful ? "SUCCESS"
            : "UNKNOWN";

        var fromMatch = Regex.Match(normalized, @"From\s*:?\s*([^\n]+)", RegexOptions.IgnoreCase);
        if (fromMatch.Success)
            data.From = fromMatch.Groups[1].Value.Trim();

        return data;
    }

    private static string NormalizeDigits(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(character switch
            {
                >= '٠' and <= '٩' => (char)('0' + character - '٠'),
                >= '۰' and <= '۹' => (char)('0' + character - '۰'),
                '٫' => '.',
                '٬' => ',',
                '：' => ':',
                _ => character
            });
        }
        return builder.ToString();
    }

    private static decimal TryExtractAmount(string normalized)
    {
        // 1. Explicit label:value (e.g. "Amount: 1678", "المبلغ: 200").
        if (TryMatch(AmountLabelRegex, normalized, out var a)) return a;
        // 2. Value immediately followed by a currency (e.g. "200 Ecp", "500 EGP").
        if (TryMatch(CurrencyAmountRegex, normalized, out a)) return a;
        // 3. Currency immediately followed by value (e.g. "EGP 1000").
        if (TryMatch(AmountCurrencyPrefixRegex, normalized, out a)) return a;
        // 4. Comma-grouped number — strong currency-formatting signal (e.g. "7,250").
        if (TryMatch(CommaGroupedAmountRegex, normalized, out a)) return a;
        // 5. Value sitting right before an "Amount" label (RTL layout ordering).
        if (TryMatch(AmountBeforeLabelRegex, normalized, out a)) return a;
        // 6. Garbled Arabic currency prefix glued to an integer (e.g. "مجع500").
        if (TryMatch(GarbledCurrencyPrefixAmountRegex, normalized, out a)) return a;
        // 7. Decimal-only fallback — restricted to avoid dates/references.
        if (Regex.Match(normalized,
                @"(?<![\d])(?<amount>\d{1,7}[.,٫]\d{1,2})(?![\d])",
                RegexOptions.CultureInvariant) is { Success: true } m &&
            TryParseAmount(m.Groups["amount"].Value, out a))
            return a;

        return 0m;
    }

    private static bool TryMatch(Regex regex, string text, out decimal amount)
    {
        amount = 0m;
        var match = regex.Match(text);
        return match.Success && TryParseAmount(match.Groups["amount"].Value, out amount);
    }

    private static bool TryParseAmount(string value, out decimal amount)
    {
        amount = 0m;
        var text = Regex.Replace(value.Trim(), @"\s+", "");
        if (text.Length == 0)
            return false;

        var lastComma = text.LastIndexOf(',');
        var lastDot = text.LastIndexOf('.');
        var decimalSeparator = Math.Max(lastComma, lastDot);
        var hasDecimal = decimalSeparator >= 0 && text.Length - decimalSeparator - 1 is 1 or 2;

        if (hasDecimal)
        {
            var whole = Regex.Replace(text[..decimalSeparator], @"[,\.]", "");
            var fraction = Regex.Replace(text[(decimalSeparator + 1)..], @"[,\.]", "");
            text = whole + "." + fraction;
        }
        else
        {
            text = Regex.Replace(text, @"[,\.]", "");
        }

        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount)
            && amount > 0m;
    }
}

/// <summary>Parsed fields of a transfer receipt. These are OCR suggestions, not payment authorization.</summary>
public class TransactionData
{
    public decimal Amount { get; set; }
    public string Reference { get; set; } = "";
    public string Date { get; set; } = "";
    public bool IsSuccessful { get; set; }
    public bool IsFailed { get; set; }
    public bool IsPending { get; set; }
    public string Status { get; set; } = "UNKNOWN";
    public string RecipientAccount { get; set; } = "";
    public string From { get; set; } = "";
    public string RawText { get; set; } = "";
    public bool IsValid => Amount > 0 && !string.IsNullOrEmpty(Reference);
}
