using Iso20022.Api.Services;

namespace Iso20022.Api.Models;

/// <summary>MT103 parsed fields.</summary>
public class Mt103Fields
{
    public string SenderRef { get; set; } = "";
    public string ValueDateAmount { get; set; } = "";
    public string ValueDate { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal Amount { get; set; }
    public string OrderingCustomer { get; set; } = "";
    public string BeneficiaryCustomer { get; set; } = "";
    public string AccountWithInstitution { get; set; } = "";
    public string DetailsOfCharges { get; set; } = "";
}

/// <summary>ISO 20022 pacs.008 mapped structure.</summary>
public class Pacs008
{
    public string MsgId { get; set; } = "";
    public string CreDtTm { get; set; } = "";
    public int NbOfTxs { get; set; } = 1;
    public decimal IntrBkSttlmAmt { get; set; }
    public string SttlmMtd { get; set; } = "CLRG";
    public string CCY { get; set; } = "";
    public string Dbtr { get; set; } = "";
    public string DbtrAcct { get; set; } = "";
    public string Cdtr { get; set; } = "";
    public string CdtrAcct { get; set; } = "";
    public string CdtrBIC { get; set; } = "";
    public string CdtrBankName { get; set; } = "";
}

/// <summary>Co-pilot response: validation + score + explanation + detected MT type.</summary>
public class CoPilotResult
{
    public int Completeness { get; set; }
    public List<string> Issues { get; set; } = new();
    public Pacs008 Mapped { get; set; } = new();
    public string Explainer { get; set; } = "";

    /// <summary>Detected MT message type (e.g. "MT103") or null.</summary>
    public string? MtType { get; set; }

    /// <summary>Registry info for the detected MT code (name, use case, MX counterpart).</summary>
    public MtCodeInfo? MtInfo { get; set; }
}