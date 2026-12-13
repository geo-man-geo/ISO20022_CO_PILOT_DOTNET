namespace Iso20022.Api.Services.Rag;

/// <summary>
/// INTERNAL built-in seed corpus of ISO 20022 / pacs.008 facts. Used to give the
/// RAG layer grounding at startup so it can write better error messages without
/// any public ingest step. Safe, small, factual snippets.
/// </summary>
public static class SeedCorpus
{
    public static IEnumerable<string> Chunks() => new[]
    {
        "pacs.008 is a FinancialInstitutionToFinancialInstitutionCustomerCreditTransfer. It instructs the movement of funds between two banks, crediting a beneficiary customer.",
        "Mandatory pacs.008 fields include MsgId (a unique message reference), CreDtTm (creation date-time), NbOfTxs (number of transactions), IntrBkSttlmAmt (inter-bank settlement amount), SttlmMtd (settlement method), Dbtr (debtor), and Cdtr (creditor).",
        "Settlement method (SttlmMtd) in pacs.008 indicates how the transfer is settled. CLRG means settlement is done through a clearing system. COV means payment is settled by cover (a separate corresponding transfer).",
        "pacs.002 is a FIToFIPaymentStatusReport. It reports the status of a payment instruction, including whether it was accepted, rejected, or requires further processing. Rejections carry a reason code under an external status-reason code.",
        "For cross-border and high-value payments, ISO 20022 MX messages (pacs/camt/pain) replace legacy SWIFT MT formats. MT103 (customer transfer) maps to pacs.008; MT202 maps to pacs.009.",
        "A BIC (Bank Identifier Code), the ISO 9362 identifier, uniquely identifies a financial institution, e.g. CHASUS33 for JPMorgan Chase. It is essential in field 57 (AccountWithInstitution) to identify the creditor's bank.",
        "Genuine ISO 20022 messages must be schema-valid XML. Missing or non-conforming fields cause a message to be rejected, lowering straight-through processing (STP) and requiring manual remediation.",
        "Debtor (Dbtr) and Creditor (Cdtr) blocks carry the parties' names and accounts. Account numbers must be present as structured fields; a message with a party name but no account is incomplete and typically rejected.",
        "The inter-bank settlement amount (IntrBkSttlmAmt) plus currency (CCY) define the value being settled. A zero or missing amount, or a missing currency, is a mandatory-field failure.",
        "Reason codes in pacs.002 (external payment status reason codes) explain rejections, e.g. invalid account, insufficient funds, or references-unspecified. Explaining these to operations quickly is critical to remediation turnaround."
    };
}