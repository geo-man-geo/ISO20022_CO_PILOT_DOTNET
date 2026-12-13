using System.Text;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// RAG orchestrator: embed a question, retrieve the most relevant ISO 20022
/// spec chunks from ChromaDB, build a grounded prompt, and answer via
/// OpenRouter. Every external call gets PII-masked input.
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

    public async Task<string> IngestAsync(IEnumerable<string> chunks, CancellationToken ct = default)
    {
        await _chroma.GetOrCreateCollectionAsync(_collection, ct);

        var list = chunks.ToList();
        var ids = list.Select((_, i) => $"chunk-{DateTime.UtcNow:yyyyMMddHHmmss}-{i}").ToList();
        var docs = list.Select(c => PiiGuard.Mask(c)).ToList();

        // Embed all chunks via OpenRouter. (Batch-friendly; here sequential for clarity.)
        var embeddings = new List<float[]>();
        foreach (var d in docs)
        {
            embeddings.Add(await _llm.EmbedAsync(d, ct));
        }
        await _chroma.AddAsync(ids, docs, embeddings, ct);
        return $"Ingested {list.Count} chunks into collection '{_collection}'.";
    }

    /// <summary>Ask a question grounded in retrieved spec chunks.</summary>
    public async Task<(string Answer, List<ChromaHit> Context)> AskAsync(string question, int topK = 5, CancellationToken ct = default)
    {
        // 1. Mask PII in the question before it leaves the server.
        var safeQuestion = PiiGuard.Mask(question);

        // 2. Embed the question.
        var qEmbed = await _llm.EmbedAsync(safeQuestion, ct);

        // 3. Retrieve top-K relevant chunks from ChromaDB.
        var hits = await _chroma.QueryAsync(qEmbed, topK, ct);

        // 4. Build a grounded prompt (LLM can only answer from supplied context).
        var context = string.Join("\n\n---\n\n", hits.Select(h => h.Document));
        var system = "You are an ISO 20022 payments expert. Answer ONLY from the provided spec context. " +
                     "If the context doesn't contain the answer, say 'Not found in the spec context.' " +
                     "Never invent rules. Cite the relevant part.";

        var user = $"SPEC CONTEXT:\n{context}\n\nQUESTION: {safeQuestion}\n\nAnswer clearly.";

        // 5. Call the LLM.
        var answer = await _llm.ChatAsync(system, user, ct);
        return (answer, hits);
    }
}