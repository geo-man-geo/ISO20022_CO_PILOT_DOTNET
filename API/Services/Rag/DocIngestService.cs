using System.Text;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// INTERNAL doc ingestion: reads files from the `docs/` folder, but ONLY ingests
/// those whose `doc_name` is not already flagged in Qdrant. This avoids re-embedding
/// (and re-spending tokens on) docs that were ingested on a previous run.
/// </summary>
public class DocIngestService
{
    private readonly OpenRouterClient _llm;
    private readonly QdrantClient _qdrant;
    private readonly string _docsPath;

    public string DocsPath => _docsPath;

    public DocIngestService(OpenRouterClient llm, QdrantClient qdrant, string docsPath)
    {
        _llm = llm;
        _qdrant = qdrant;
        _docsPath = docsPath;
    }

    public bool IsConfigured => _llm.IsConfigured && _qdrant.IsConfigured;

    /// <summary>
    /// Ingest every doc in `docs/` that isn't already flagged in Qdrant.
    /// Returns a summary of ingested vs skipped.
    /// </summary>
    public async Task<(int Ingested, int Skipped, List<string> NewFlags)> SyncAsync(CancellationToken ct = default)
    {
        if (!Directory.Exists(_docsPath))
            return (0, 0, new List<string>());

        var files = Directory.GetFiles(_docsPath, "*.*")
            .Where(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                     || f.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Get the current "ingested flags" from Qdrant.
        var ingested = await _qdrant.GetIngestedDocNamesAsync(ct);

        int done = 0, skipped = 0;
        var newFlags = new List<string>();

        foreach (var file in files)
        {
            var docName = Path.GetFileName(file);   // e.g. pacs008_fields.md

            // Token-saver: skip if already ingested (flag present in Qdrant).
            if (ingested.Contains(docName))
            {
                skipped++;
                continue;
            }

            var text = File.ReadAllText(file, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text)) { skipped++; continue; }

            var chunks = TextChunker.Chunk(text);
            var ids = chunks.Select((_, i) => $"{docName}#{i}").ToList();
            var docs = chunks.Select(c => PiiGuard.Mask(c)).ToList();

            // Embed each chunk (this is the token spend we're avoiding on re-runs).
            var embeddings = new List<float[]>();
            foreach (var d in docs)
                embeddings.Add(await _llm.EmbedAsync(d, ct));

            // Upsert with the doc_name flag so future runs skip it.
            await _qdrant.UpsertAsync(ids, docs, embeddings, docName, ct);

            newFlags.Add(docName);
            done++;
        }

        return (done, skipped, newFlags);
    }
}