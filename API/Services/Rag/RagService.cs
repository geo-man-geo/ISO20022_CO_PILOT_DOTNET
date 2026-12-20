using System.Text;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// INTERNAL RAG orchestrator. Powers better AI error messages AND adaptive MT
/// message-type detection, both grounded in the spec docs ingested into Qdrant.
/// Never exposed to end users.
/// </summary>
public class RagService
{
    private readonly OpenRouterClient _llm;
    private readonly QdrantClient _qdrant;
    private readonly string _collection;

    public RagService(OpenRouterClient llm, QdrantClient qdrant, string collection)
    {
        _llm = llm;
        _qdrant = qdrant;
        _collection = collection;
    }

    public bool IsConfigured => _llm.IsConfigured && _qdrant.IsConfigured;

    /// <summary>Internal: insert spec chunks so RAG has grounding. (No public endpoint.)</summary>
    public async Task<string> IngestAsync(IEnumerable<string> chunks, string docName = "_seed", CancellationToken ct = default)
    {
        await _qdrant.EnsureCollectionAsync(ct);

        var list = chunks.ToList();
        var ids = list.Select((_, i) => $"{docName}#{i}").ToList();
        var docs = list.Select(c => PiiGuard.Mask(c)).ToList();

        var embeddings = new List<float[]>();
        foreach (var d in docs)
            embeddings.Add(await _llm.EmbedAsync(d, ct));

        await _qdrant.UpsertAsync(ids, docs, embeddings, docName, ct);
        return $"Upserted {list.Count} chunks into Qdrant collection (doc '{docName}').";
    }

    /// <summary>
    /// ADAPTIVE MT-type detection: embed the message → retrieve the most relevant
    /// spec chunks from Qdrant → have the LLM classify the MT type grounded ONLY
    /// in that context. Returns the detected code (e.g. "MT940") or null if RAG
    /// is unconfigured / retrieval fails — so the caller falls back to code heuristics.
    /// </summary>
    public async Task<string?> DetectMtTypeAsync(string rawMessage, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        try
        {
            // 1. Mask PII before it leaves the server.
            var safeInput = PiiGuard.Mask(rawMessage);

            // 2. Embed the message itself and find the closest spec chunks.
            var qEmbed = await _llm.EmbedAsync(safeInput, ct);
            var hits = await _qdrant.SearchAsync(qEmbed, 5, ct);
            if (hits.Count == 0) return null;

            var context = string.Join("\n\n---\n\n", hits);

            // 3. Grounded classification: the LLM may ONLY pick from the context.
            var system = "You are an ISO 20022 / SWIFT MT classification expert. " +
                         "Given a payment/statement message and spec context, identify the SWIFT MT " +
                         "message type (e.g. MT103, MT202, MT940, MT942, MT900, MT910, MT950). " +
                         "Answer with ONLY the MT code (e.g. 'MT940'). If the context is insufficient, " +
                         "answer 'UNKNOWN'. Never invent codes.";

            var user = $"MESSAGE (PII-masked):\n{safeInput}\n\n"
                       + $"SPEC CONTEXT (from knowledge base):\n{context}\n\n"
                       + "What is the SWIFT MT message type? Answer with only the code.";

            var answer = (await _llm.ChatAsync(system, user, ct))?.Trim();
            if (string.IsNullOrWhiteSpace(answer) || answer.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase))
                return null;

            // Normalize: strip any punctuation/filler, keep "MTnnn" (+ optional STP/COVT).
            var m = System.Text.RegularExpressions.Regex.Match(answer, @"MT\d{3}(?:\s+(?:STP|COVT))?", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? m.Value.ToUpperInvariant() : null;
        }
        catch
        {
            // On any failure, fall back to code heuristics — never break the flow.
            return null;
        }
    }

    /// <summary>
    /// Internal: generate a better, spec-grounded error message for a failed
    /// translation. Returns null if RAG is unconfigured or retrieval fails, so
    /// the caller can fall back to the template.
    /// </summary>
    public async Task<string?> EnhanceErrorAsync(string failedMt103, IReadOnlyList<string> issues, CancellationToken ct = default)
    {
        if (!IsConfigured) return null;

        try
        {
            // 1. Mask PII before it leaves the server.
            var safeInput = PiiGuard.Mask(failedMt103);

            // 2. Build a query from the validation issues (internal).
            var query = "ISO 20022 pacs.008 error: " + string.Join("; ", issues);

            // 3. Embed + retrieve the most relevant spec chunks from Qdrant.
            var qEmbed = await _llm.EmbedAsync(query, ct);
            var hits = await _qdrant.SearchAsync(qEmbed, 4, ct);
            if (hits.Count == 0) return null;

            var context = string.Join("\n\n---\n\n", hits);

            // 4. Grounded prompt — LLM may only answer from the spec context.
            var system = "You are an ISO 20022 payments operations expert. Write a precise, "
                         + "actionable error message for a failed payment. Use ONLY the provided "
                         + "spec context. If the context does not cover an issue, say so instead of "
                         + "inventing rules. Keep it under 120 words, plain language, and suggest the exact fix.";

            var user = $"PAYMENT (PII-masked):\n{safeInput}\n\n"
                       + $"VALIDATION ISSUES:\n{string.Join("\n", issues)}\n\n"
                       + $"SPEC CONTEXT:\n{context}\n\n"
                       + "Write the improved error message.";

            return await _llm.ChatAsync(system, user, ct);
        }
        catch
        {
            // On any failure (embed, Qdrant, LLM), fall back to template — never break the flow.
            return null;
        }
    }
}
