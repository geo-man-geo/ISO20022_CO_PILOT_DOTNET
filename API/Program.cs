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

builder.Services.AddSingleton(sp => new ChromaClient(
    Environment.GetEnvironmentVariable("CHROMA_BASE_URL") ?? "http://chroma:8000"));

builder.Services.AddSingleton(sp => new RagService(
    sp.GetService<OpenRouterClient>()!,
    sp.GetService<ChromaClient>()!,
    Environment.GetEnvironmentVariable("CHROMA_COLLECTION") ?? "iso20022_spec"));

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
            // Fire-and-forget so a slow Chroma first-start doesn't delay API.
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