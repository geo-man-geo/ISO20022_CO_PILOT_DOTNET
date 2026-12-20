namespace Iso20022.Api.Services;

/// <summary>
/// Registry of legacy SWIFT MT codes with their use case and the ISO 20022 MX
/// counterpart. Used to detect the message type of an incoming MT message and
/// to answer "what is this MT code?" lookups.
/// </summary>
public sealed record MtCodeInfo(string Code, string Name, string UseCase, string MxCounterpart);

public class MtCodeRegistry
{
    private static readonly Dictionary<string, MtCodeInfo> All = new(StringComparer.OrdinalIgnoreCase)
    {
        // --- Payment Initiation (Customer → Bank) ---
        ["MT103"] = new("MT103", "Single Customer Credit Transfer", "Standard cross-border payment (the one the co-pilot parses)", "pacs.008"),
        ["MT103 STP"] = new("MT103 STP", "Straight-Through Payment", "Simplified MT103 for high-volume domestic payments", "pacs.008 (STP)"),
        ["MT202"] = new("MT202", "General Financial Institution Transfer", "Bank-to-bank transfer (internal movement of funds)", "pacs.009"),
        ["MT202 COVT"] = new("MT202 COVT", "Cover Payment", "Sent alongside MT103 to fund the correspondent bank", "pacs.009 (COV)"),
        ["MT205"] = new("MT205", "Status Message", "Notifies a financial institution of the status of a payment", "pacs.002"),

        // --- Payment Status & Reporting ---
        ["MT199"] = new("MT199", "Free-format Message", "General communication between banks (e.g. 'Where is my payment?')", "— (proprietary)"),
        ["MT190"] = new("MT190", "Financial Institution Message", "Status updates, queries, or responses", "— (proprietary)"),
        ["MT299"] = new("MT299", "Free-format Message (Bank-to-Bank)", "Similar to MT199 but for interbank use", "— (proprietary)"),
        ["MT940"] = new("MT940", "Customer Statement", "End-of-day account statement sent to corporate clients", "camt.053"),
        ["MT950"] = new("MT950", "Customer Statement Confirmation", "Confirms the MT940 statement", "camt.053"),
        ["MT900"] = new("MT900", "Debit Advice", "Confirms a debit to the account", "camt.054"),
        ["MT910"] = new("MT910", "Credit Advice", "Confirms a credit to the account", "camt.054"),

        // --- Securities & Trade Finance ---
        ["MT500"] = new("MT500", "Issue of a Documentary Credit", "Opening a Letter of Credit", "— (trade)"),
        ["MT520"] = new("MT520", "Application for a Transfer", "Transferring a Letter of Credit to a supplier", "— (trade)"),
        ["MT540"] = new("MT540", "Settlement of a Documentary Credit", "Payment under a Letter of Credit", "— (trade)"),
        ["MT300"] = new("MT300", "Confirmation of a Trade Finance Facility", "Confirming credit limits for trade", "— (trade)"),

        // --- Cash Management ---
        ["MT942"] = new("MT942", "Intraday Statement Message", "Real-time intraday balance update", "camt.052"),
    };

    /// <summary>All known MT codes (for reference endpoints / docs).</summary>
    public static IReadOnlyCollection<MtCodeInfo> AllCodes => All.Values.OrderBy(c => c.Code).ToList();

    /// <summary>Look up a single MT code; null if unknown.</summary>
    public static MtCodeInfo? Find(string code) =>
        All.TryGetValue(code.Trim().ToUpperInvariant(), out var info) ? info : null;

    /// <summary>
    /// Detect the MT message type from raw message text. Looks for the classic
    /// MT header "{1:...}{2:...}{4:...}", a leading "MTnnn" token, or falls back
    /// to a heuristic for header-less demo messages.
    /// Returns e.g. "MT103", or null if not recognizable.
    /// </summary>
    public static string? DetectMtType(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        // Classic SWIFT header form: {2:O103...} or {2:I103...}
        var m = System.Text.RegularExpressions.Regex.Match(text, @"\{2:[OI](\d{3})\}");
        if (m.Success) return "MT" + m.Groups[1].Value;

        // Plain "MT103 ..." token (e.g. "MT103 STP")
        m = System.Text.RegularExpressions.Regex.Match(text, @"\bMT(\d{3})(?:\s+STP)?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (m.Success)
        {
            var stp = text.Contains("STP", StringComparison.OrdinalIgnoreCase) ? " STP" : "";
            return "MT" + m.Groups[1].Value + stp;
        }

        // Heuristic fallback for header-less demo messages: classic MT103 payment
        // fields (:20: + :32A: + :50: + :59:) strongly indicate an MT103.
        if (text.Contains(":32A:") && text.Contains(":50:") && text.Contains(":59:"))
            return "MT103";

        return null;
    }
}
