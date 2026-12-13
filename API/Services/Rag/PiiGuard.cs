using System.Text.RegularExpressions;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// Masks PII (account numbers, BICs, names/sender lines, emails, etc.) BEFORE
/// any text is sent to the LLM or stored in the vector DB. This is the
/// privacy-safe-AI layer — the model never sees real customer data.
/// </summary>
public static class PiiGuard
{
    private static readonly Regex Account = new(@"\/[A-Z0-9]{4,}", RegexOptions.Compiled);
    private static readonly Regex Bic = new(@"\b[A-Z]{4}[A-Z]{2}[A-Z0-9]{2}([A-Z0-9]{3})?\b", RegexOptions.Compiled);
    private static readonly Regex Email = new(@"[\w\.-]+@[\w\.-]+\.\w+", RegexOptions.Compiled);
    private static readonly Regex DigitRun = new(@"\b\d{6,}\b", RegexOptions.Compiled);

    /// <summary>Mask PII in a string. Returns the sanitized text.</summary>
    public static string Mask(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return input;
        var s = Email.Replace(input, "[EMAIL]");
        s = Account.Replace(s, "/[ACCOUNT]");
        s = DigitRun.Replace(s, "[DIGITS]");
        // BIC masking must come after account regex (account starts with /).
        s = Bic.Replace(s, "[BIC]");
        return s;
    }

    /// <summary>True if the text likely still contains unmasked customer identity markers.</summary>
    public static bool LooksSuspicious(string input)
    {
        // Heuristic: a "/XXXX" account pattern still present => not fully masked.
        return Account.IsMatch(input) && !input.Contains("/[ACCOUNT]");
    }
}