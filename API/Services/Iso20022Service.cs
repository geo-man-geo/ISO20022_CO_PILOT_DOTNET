using System.Globalization;
using System.Text.RegularExpressions;
using Iso20022.Api.Models;

namespace Iso20022.Api.Services;

/// <summary>
/// MT103 → ISO 20022 pacs.008 translation & validation engine.
/// </summary>
public class Iso20022Service
{
    private static readonly string[] RequiredFields =
    {
        "MsgId", "IntrBkSttlmAmt", "SttlmMtd", "Dbtr", "DbtrAcct",
        "Cdtr", "CdtrAcct", "CCY"
    };

    private static readonly Dictionary<string, string> Bics = new()
    {
        ["HSBCUS3M"] = "HSBC Bank USA",
        ["DEUTDEFF"] = "Deutsche Bank (Frankfurt)",
        ["SBININBB"] = "State Bank of India",
        ["CHASUS33"] = "JPMorgan Chase"
    };

    /// <summary>Parse an MT103 text into structured fields.</summary>
    public Mt103Fields Parse(string text)
    {
        var f = new Mt103Fields();
        var tags = new (string tag, Action<string> set)[]
        {
            ("20", v => f.SenderRef = v),
            ("32A", v => f.ValueDateAmount = v),
            ("50", v => f.OrderingCustomer = v),
            ("59", v => f.BeneficiaryCustomer = v),
            ("57", v => f.AccountWithInstitution = v),
            ("71A", v => f.DetailsOfCharges = v)
        };

        foreach (var (tag, set) in tags)
        {
            var m = Regex.Match(text, $":{tag}:([^\r\n]+)");
            if (m.Success) set(m.Groups[1].Value.Trim());
        }

        // Split 32A: YYMMDD + CCY + amount (cents)
        var va = f.ValueDateAmount;
        if (va.Length >= 9)
        {
            f.ValueDate = va[..6];
            f.Currency = va.Substring(6, 3);
            if (va.Length > 9 && decimal.TryParse(va[9..], NumberStyles.Any, CultureInfo.InvariantCulture, out var amt))
                f.Amount = amt / 100m;
        }

        return f;
    }

    /// <summary>Map parsed MT103 fields onto pacs.008 structure.</summary>
    public Pacs008 Map(Mt103Fields f)
    {
        var sender = SplitSlash(f.OrderingCustomer);
        var benf = SplitSlash(f.BeneficiaryCustomer);
        var bank = SplitSlash(f.AccountWithInstitution);
        var bic = bank.Value?.Split(' ')[0] ?? "";

        return new Pacs008
        {
            MsgId = f.SenderRef,
            CreDtTm = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            NbOfTxs = 1,
            IntrBkSttlmAmt = f.Amount,
            SttlmMtd = "CLRG",
            CCY = f.Currency,
            Dbtr = sender.Value?.Trim().Length > 0
                ? sender.Value.Trim()
                : sender.Name ?? "",
            DbtrAcct = sender.Name ?? "",
            Cdtr = benf.Value?.Trim().Length > 0
                ? benf.Value.Trim()
                : benf.Name ?? "",
            CdtrAcct = benf.Name ?? "",
            CdtrBIC = bic,
            CdtrBankName = Bics.GetValueOrDefault(bic, "Unknown bank")
        };
    }

    /// <summary>Validate required fields and score completeness 0-100.</summary>
    public (List<string> Issues, int Completeness) Validate(Pacs008 p, Mt103Fields f)
    {
        var issues = new List<string>();

        if (string.IsNullOrEmpty(p.MsgId)) issues.Add("MsgId (message reference) is missing — required");
        if (p.IntrBkSttlmAmt <= 0) issues.Add("Interbank settlement amount is missing");
        if (string.IsNullOrEmpty(p.CCY)) issues.Add("Currency (CCY) is missing");
        if (string.IsNullOrEmpty(p.Dbtr)) issues.Add("Debtor (Dbtr) is missing");
        else if (string.IsNullOrEmpty(p.DbtrAcct)) issues.Add("Debtor account (/xx1234) is missing — only name present");
        if (string.IsNullOrEmpty(p.Cdtr)) issues.Add("Creditor (Cdtr) is missing");
        else if (string.IsNullOrEmpty(p.CdtrAcct)) issues.Add("Creditor account (/yy5678) is missing — only name present");
        if (string.IsNullOrEmpty(p.CdtrBIC)) issues.Add("Creditor bank BIC (field 57) missing or unparsed");

        int present = RequiredFields.Count(k => !string.IsNullOrEmpty(k switch
        {
            "IntrBkSttlmAmt" => p.IntrBkSttlmAmt > 0 ? "x" : "",
            _ => GetProp(p, k)
        }));
        var completeness = (int)Math.Round(100.0 * present / RequiredFields.Length);
        return (issues, completeness);
    }

    public string Explain(Pacs008 p, IReadOnlyCollection<string> issues) =>
        issues.Count == 0
            ? "✓ Payment maps cleanly to ISO 20022 — ready to submit."
            : $"⚠ {issues.Count} field(s) need attention before submission."
        + $" This is a {p.SttlmMtd} settlement for {p.IntrBkSttlmAmt:N2} {p.CCY} from {p.Dbtr} to {p.Cdtr} at {p.CdtrBankName} (BIC {(string.IsNullOrEmpty(p.CdtrBIC) ? "none" : p.CdtrBIC)}).";

    /// <summary>Run the full pipeline.</summary>
    public CoPilotResult Run(string mt103Text)
    {
        var parsed = Parse(mt103Text);
        var mapped = Map(parsed);
        var (issues, completeness) = Validate(mapped, parsed);

        // Detect the MT message type + its registry info (name, use case, MX).
        var mtType = MtCodeRegistry.DetectMtType(mt103Text);
        var mtInfo = mtType != null ? MtCodeRegistry.Find(mtType) : null;

        return new CoPilotResult
        {
            Completeness = completeness,
            Issues = issues,
            Mapped = mapped,
            Explainer = Explain(mapped, issues),
            MtType = mtType,
            MtInfo = mtInfo
        };
    }

    // --- helpers ---
    private static (string? Name, string? Value) SplitSlash(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return (null, null);
        var idx = raw.IndexOf('/');
        if (idx < 0) return (null, raw.Trim());
        return (raw[(idx + 1)..].Trim(), raw[..idx].Trim());
    }

    private static string GetProp(Pacs008 p, string name) => name switch
    {
        "MsgId" => p.MsgId,
        "SttlmMtd" => p.SttlmMtd,
        "Dbtr" => p.Dbtr,
        "DbtrAcct" => p.DbtrAcct,
        "Cdtr" => p.Cdtr,
        "CdtrAcct" => p.CdtrAcct,
        "CCY" => p.CCY,
        _ => ""
    };
}