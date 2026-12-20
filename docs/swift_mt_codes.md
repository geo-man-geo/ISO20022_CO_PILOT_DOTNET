# SWIFT MT Codes — Quick Reference

Legacy SWIFT (MT / ISO 15022) message codes and their use cases. Each MT maps to
an ISO 20022 MX message — knowing this table is instant credibility in payments
interviews and essential context for the co-pilot's MT → ISO 20022 mapping.

## 1. Payment Initiation (Customer → Bank)

| MT Code | Name | Use Case |
|---------|------|----------|
| MT103 | Single Customer Credit Transfer | Standard cross-border payment (the one the co-pilot parses) |
| MT103 STP | Straight-Through Payment | Simplified MT103 for high-volume domestic payments |
| MT202 | General Financial Institution Transfer | Bank-to-bank transfer (internal movement of funds) |
| MT202 COVT | Cover Payment | Sent alongside MT103 to fund the correspondent bank |
| MT205 | Status Message | Notifies a financial institution of the status of a payment |

## 2. Payment Status & Reporting

| MT Code | Name | Use Case |
|---------|------|----------|
| MT199 | Free-format Message | General communication between banks (e.g. "Where is my payment?") |
| MT190 | Financial Institution Message | Status updates, queries, or responses |
| MT299 | Free-format Message (Bank-to-Bank) | Similar to MT199 but for interbank use |
| MT940 | Customer Statement | End-of-day account statement sent to corporate clients |
| MT950 | Customer Statement Confirmation | Confirms the MT940 statement |
| MT900 | Debit Advice | Confirms a debit to the account |
| MT910 | Credit Advice | Confirms a credit to the account |

## 3. Securities & Trade Finance

| MT Code | Name | Use Case |
|---------|------|----------|
| MT500 | Issue of a Documentary Credit | Opening a Letter of Credit |
| MT520 | Application for a Transfer | Transferring a Letter of Credit to a supplier |
| MT540 | Settlement of a Documentary Credit | Payment under a Letter of Credit |
| MT300 | Confirmation of a Trade Finance Facility | Confirming credit limits for trade |

## 4. Cash Management

| MT Code | Name | Use Case |
|---------|------|----------|
| MT940 | Statement Message | Daily account statement |
| MT942 | Intraday Statement Message | Real-time intraday balance update |
| MT950 | Statement Confirmation | Confirms the MT940 |
| MT940 + MT942 | Combined | End-of-day + intraday statements |

## Why This Matters for ISO 20022 Mapping

Each MT message maps to a specific ISO 20022 MX message:

| MT (legacy) | MX (ISO 20022) | Message purpose |
|-------------|----------------|-----------------|
| MT103 | pacs.008 | FIToFI Customer Credit Transfer |
| MT202 | pacs.009 | Financial Institution Credit Transfer |
| MT940 | camt.053 | Bank-to-Customer Account Statement |
| MT942 | camt.052 | Bank-to-Customer Account Report (intraday) |
| MT900 / MT910 | camt.054 | Debit/Credit Notification |
| MT950 | camt.053 | Statement Confirmation (same family) |
| MT199 / MT299 | (various / proprietary) | Free-format interbank communication |

> The co-pilot's core translation — **MT103 → pacs.008** — is the single most
> common migration path banks work on. Master it and the rest of the mapping
> table follows the same field-mapping pattern.
