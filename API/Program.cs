using Iso20022.Api.Services;
using Iso20022.Api.Services.Rag;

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

// --- INTERNAL startup seed: populate RAG grounding if configured (non-fatal) ---
using (var scope = app.Services.CreateScope())
{
    var rag = scope.ServiceProvider.GetService<RagService>();
    if (rag != null && rag.IsConfigured)
    {
        try
        {
            // Fire-and-forget so a slow Qdrant first-start doesn't delay API.
            _ = Task.Run(async () =>
            {
                await rag.IngestAsync(SeedCorpus.Chunks());
                app.Logger.LogInformation("RAG internal seed complete.");
            });
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning("RAG seed deferred/failed: {Message}", ex.Message);
        }
    }
    else
    {
        app.Logger.LogInformation("RAG not configured — using template explainer only.");
    }
}

app.Run();