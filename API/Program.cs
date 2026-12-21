using Iso20022.Api.Services;
using Iso20022.Api.Services.Rag;

// Load .env (repo root) for LOCAL runs — Docker reads .env itself via compose.
// Guards: only set env vars that aren't already set; never print secrets.
var envPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".env");
if (File.Exists(envPath) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("QDRANT_URL")))
{
    foreach (var line in File.ReadAllLines(envPath))
    {
        var t = line.Trim();
        if (t.Length == 0 || t.StartsWith("#") || !t.Contains('=')) continue;
        if (t.StartsWith("export ", StringComparison.OrdinalIgnoreCase)) t = t["export ".Length..].Trim();
        var eq = t.IndexOf('=');
        if (eq <= 0) continue;
        var key = t[..eq].Trim();
        var val = t[(eq + 1)..].Trim().Trim('"').Trim('\'');
        // Don't override already-present env vars (Docker precedence intact).
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            Environment.SetEnvironmentVariable(key, val);
    }
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddControllers();
builder.Services.AddSingleton<Iso20022Service>();

// --- Logging (added on local) ---
builder.Logging.AddConsole();
builder.Logging.SetMinimumLevel(LogLevel.Information);

// --- RAG configuration is read from environment inside the DI registrations below ---

builder.Services.AddSingleton(sp => new OpenRouterClient(
    Environment.GetEnvironmentVariable("OPENROUTER_API_KEY") ?? "",
    Environment.GetEnvironmentVariable("OPENROUTER_BASE_URL") ?? "https://openrouter.ai/api/v1",
    Environment.GetEnvironmentVariable("OPENROUTER_MODEL") ?? "deepseek/deepseek-v4-flash-0731",
    Environment.GetEnvironmentVariable("OPENROUTER_EMBED_MODEL") ?? "openai/text-embedding-3-small"));

builder.Services.AddSingleton(sp =>
{
    // Qdrant cloud: https://<cluster-id>.cloud.qdrant.io  (endpoint includes cluster id)
    var clusterId = Environment.GetEnvironmentVariable("QDRANT_CLUSTER_ID") ?? "";
    var qdrantUrl = Environment.GetEnvironmentVariable("QDRANT_URL")
                    ?? (string.IsNullOrEmpty(clusterId) ? "" : $"https://{clusterId}.cloud.qdrant.io");
    var qdrantKey = Environment.GetEnvironmentVariable("QDRANT_API_KEY") ?? "";
    var collection = Environment.GetEnvironmentVariable("QDRANT_COLLECTION") ?? "iso20022_spec";
    var vectorName = Environment.GetEnvironmentVariable("QDRANT_VECTOR_NAME") ?? "iso20022-vector";
    var vectorSize = int.TryParse(Environment.GetEnvironmentVariable("QDRANT_VECTOR_SIZE"), out var vs) ? vs : 1536;

    return new QdrantClient(qdrantUrl, qdrantKey, collection, vectorName, vectorSize);
});

builder.Services.AddSingleton(sp => new RagService(
    sp.GetService<OpenRouterClient>()!,
    sp.GetService<QdrantClient>()!,
    Environment.GetEnvironmentVariable("QDRANT_COLLECTION") ?? "iso20022_spec"));

// Docs folder for internal ingestion. Create if missing.
var docsPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "docs");
if (!Directory.Exists(docsPath)) Directory.CreateDirectory(docsPath);

builder.Services.AddSingleton(sp => new DocIngestService(
    sp.GetService<OpenRouterClient>()!,
    sp.GetService<QdrantClient>()!,
    docsPath));

builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.MapControllers();

// --- INTERNAL startup: ingest docs/ (skipping ones already flagged), seed if empty ---
using (var scope = app.Services.CreateScope())
{
    var rag = scope.ServiceProvider.GetService<RagService>();
    var docIngest = scope.ServiceProvider.GetService<DocIngestService>();
    var logger = scope.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("RagIngest");

    if (rag != null && docIngest != null && docIngest.IsConfigured)
    {
        // Fire-and-forget so a slow Qdrant first-start doesn't delay API.
        _ = Task.Run(async () =>
        {
            try
            {
                var report = await docIngest.SyncAsync(logger!);

                if (report.Ingested.Count == 0 && !Directory.EnumerateFiles(docIngest.DocsPath).Any())
                {
                    // docs/ empty → seed built-in corpus (deterministic ids → idempotent).
                    await rag.IngestAsync(SeedCorpus.Chunks(), "_seed");
                    logger?.LogInformation("docs/ empty — seeded built-in corpus.");
                }
                else
                {
                    logger?.LogInformation(
                        "RAG ingest summary: {New} new, {Skipped} skipped, {Total} file(s).",
                        report.Ingested.Count, report.Skipped.Count, report.TotalFiles);
                }

                // Log final Qdrant state (points, indexed, schema, doc flags).
                if (report.Qdrant != null)
                {
                    logger?.LogInformation(
                        "Qdrant final: points={Points} indexed={Indexed} schemaOk={SchemaOk} docsInStore={DocCount}",
                        report.Qdrant.PointsCount, report.Qdrant.IndexedVectorsCount,
                        report.Qdrant.PointsCount == report.Qdrant.IndexedVectorsCount,
                        report.Qdrant.DocNames.Count);
                    logger?.LogInformation("Docs vectorized in Qdrant: {Docs}", string.Join(", ", report.Qdrant.DocNames));
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning("RAG ingest deferred/failed: {Message}", ex.Message);
            }
        });
    }
    else
    {
        app.Logger.LogInformation("RAG not configured — using template explainer only.");
    }
}

app.Run();