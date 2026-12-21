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
    /// Returns per-file statuses + the Qdrant cluster status, and logs each file
    /// (name + ingested/skipped + chunk count) so you can confirm vectorization.
    /// </summary>
    public async Task<IngestReport> SyncAsync(ILogger logger, CancellationToken ct = default)
    {
        var report = new IngestReport();

        // 0. Always capture Qdrant cluster status (health of the vector store).
        report.Qdrant = await _qdrant.GetStatusAsync(ct);
        if (report.Qdrant != null)
        {
            logger.LogInformation(
                "Qdrant status: collection={Collection} status={Status} points={Points} indexed={Indexed} optimizer={Optimizer}",
                report.Qdrant.Collection, report.Qdrant.Status, report.Qdrant.PointsCount,
                report.Qdrant.IndexedVectorsCount, report.Qdrant.OptimizerStatus);
        }

        if (!Directory.Exists(_docsPath))
        {
            logger.LogWarning("Docs folder not found: {Path}", _docsPath);
            return report;
        }

        var files = Directory.GetFiles(_docsPath, "*.*")
            .Where(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                     || f.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Get the current "ingested flags" from Qdrant.
        var ingested = report.Qdrant?.DocNames != null
            ? new HashSet<string>(report.Qdrant.DocNames, StringComparer.OrdinalIgnoreCase)
            : await _qdrant.GetIngestedDocNamesAsync(ct);

        foreach (var file in files)
        {
            var docName = Path.GetFileName(file);   // e.g. pacs008_fields.md

            if (ingested.Contains(docName))
            {
                report.Skipped.Add(new FileIngest(docName, false, 0));
                logger.LogInformation("Ingest SKIP (already vectorized): {Doc}", docName);
                continue;
            }

            var text = File.ReadAllText(file, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text))
            {
                report.Skipped.Add(new FileIngest(docName, false, 0));
                logger.LogWarning("Ingest SKIP (empty file): {Doc}", docName);
                continue;
            }

            var chunks = TextChunker.Chunk(text);
            var ids = chunks.Select((_, i) => $"{docName}#{i}").ToList();
            var docs = chunks.Select(c => PiiGuard.Mask(c)).ToList();

            var embeddings = new List<float[]>();
            foreach (var d in docs)
                embeddings.Add(await _llm.EmbedAsync(d, ct));

            await _qdrant.UpsertAsync(ids, docs, embeddings, docName, ct);

            report.Ingested.Add(new FileIngest(docName, true, chunks.Count));
            logger.LogInformation("Ingest OK (vectorized): {Doc} -> {Chunks} chunks", docName, chunks.Count);
        }

        report.Qdrant = await _qdrant.GetStatusAsync(ct);
        return report;
    }
}

/// <summary>Per-file ingest result.</summary>
public record FileIngest(string DocName, bool Ingested, int ChunkCount);

/// <summary>Aggregate ingest report (files + qdrant status).</summary>
public class IngestReport
{
    public List<FileIngest> Ingested { get; set; } = new();
    public List<FileIngest> Skipped { get; set; } = new();
    public QdrantStatus? Qdrant { get; set; }
    public int TotalFiles => Ingested.Count + Skipped.Count;
}