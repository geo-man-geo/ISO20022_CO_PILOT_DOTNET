using System.Text;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// INTERNAL RAG orchestrator — used only to power better AI-generated error
/// messages when the template-based explainer isn't good enough. Never exposed
/// to end users.
///
/// Flow: given a failed MT103 + its validation issues, embed the context,
/// retrieve relevant ISO 20022 spec chunks from ChromaDB, and ask OpenRouter to
/// write a grounded, specific error message the ops team can act on.
/// </summary>
public class RagService
{
    private readonly OpenRouterClient _llm;
    private readonly ChromaClient _chroma;
    private readonly string _collection;

    public RagService(OpenRouterClient llm, ChromaClient chroma, string collection)
    {
        _llm = llm;
        _chroma = chroma;
        _collection = collection;
    }

    public bool IsConfigured => _llm.IsConfigured && _chroma.IsConfigured;

    /// <summary>Internal: insert spec chunks so RAG has grounding. (No public endpoint.)</summary>
    public async Task<string> IngestAsync(IEnumerable<string> chunks, CancellationToken ct = default)
    {
        await _chroma.GetOrCreateCollectionAsync(_collection, ct);

        var list = chunks.ToList();
        var ids = list.Select((_, i) => $"chunk-{DateTime.UtcNow:yyyyMMddHHmmss}-{i}").ToList();
        var docs = list.Select(c => PiiGuard.Mask(c)).ToList();

        var embeddings = new List<float[]>();
        foreach (var d in docs)
            embeddings.Add(await _llm.EmbedAsync(d, ct));

        await _chroma.AddAsync(ids, docs, embeddings, ct);
        return $"Ingested {list.Count} chunks into collection '{_collection}'.";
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

            // 3. Embed + retrieve the most relevant spec chunks.
            var qEmbed = await _llm.EmbedAsync(query, ct);
            var hits = await _chroma.QueryAsync(qEmbed, 4, ct);
            if (hits.Count == 0) return null;

            var context = string.Join("\n\n---\n\n", hits.Select(h => h.Document));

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
            // On any failure (embed, Chroma, LLM), fall back to template — never break the flow.
            return null;
        }
    }
}