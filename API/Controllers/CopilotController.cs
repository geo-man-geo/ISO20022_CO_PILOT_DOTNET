using Iso20022.Api.Services;
using Iso20022.Api.Services.Rag;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Iso20022.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CopilotController : ControllerBase
{
    private readonly Iso20022Service _service;
    private readonly RagService _rag;
    private readonly ILogger<Iso20022Service> _logger;

    public CopilotController(Iso20022Service service, RagService rag, ILogger<Iso20022Service> logger)
    {
        _service = service;
        _rag = rag;
        _logger = logger;
    }

    /// <summary>
    /// Translate + validate an MT message.
    ///
    /// ADAPTIVE detection with correct precedence:
    ///  1. Deterministic field-signature heuristics run FIRST (they correctly
    ///     ignore literal "MTnnn" tokens inside narrative/reference text, and
    ///     read structure like :25:+:60F:+:61:+:62F: -> MT940).
    ///  2. RAG (Qdrant knowledge base) is consulted ONLY when heuristics return
    ///     nothing — so it stays adaptive for any message type not hardcoded,
    ///     without being fooled on known ones (and without wasting LLM tokens).
    /// INTERNAL RAG also improves the error message when templates aren't enough.
    /// </summary>
    [HttpPost("translate")]
    public async Task<IActionResult> Translate([FromBody] TranslateRequest req, CancellationToken ct)
    {
        _logger.LogInformation(" =========== Copilot Translate Request =========== ");

        if (string.IsNullOrWhiteSpace(req?.Mt103))
            return BadRequest(new { error = "MT103 text is required" });

        var result = _service.Run(req.Mt103);

        // 1. Deterministic heuristic MT type is already set by _service.Run()
        //    (result.MtType). It wins for known types (correctly ignores literal
        //    "MTnnn" tokens inside narrative/reference text).
        if (result.MtType == null)
        {
            // 2. Adaptive: heuristics didn't recognize it -> consult the Qdrant
            //    knowledge base (embed -> retrieve -> grounded LLM classification).
            var ragMtType = await _rag.DetectMtTypeAsync(req.Mt103, ct);
            result.MtType = ragMtType;
        }
        result.MtInfo = result.MtType != null ? MtCodeRegistry.Find(result.MtType) : null;

        // 3. Internal RAG: better, spec-grounded error message if there are issues.
        if (result.Issues.Count > 0)
        {
            var enhanced = await _rag.EnhanceErrorAsync(req.Mt103, result.Issues, ct);
            if (!string.IsNullOrWhiteSpace(enhanced))
            {
                result.Explainer = enhanced;
            }
        }

        return Ok(result);
    }

    /// <summary>Health check.</summary>
    [HttpGet("health")]
    public IActionResult Health()
    {
        _logger.LogInformation(" =========== Copilot Health Check ========= ");
        return Ok(new { status = "ok" });
    }

    /// <summary>Reference: all known SWIFT MT codes (name, use case, MX counterpart).</summary>
    [HttpGet("mtcodes")]
    public IActionResult MtCodes() => Ok(MtCodeRegistry.AllCodes);

    /// <summary>Reference: look up a single MT code.</summary>
    [HttpGet("mtcodes/{code}")]
    public IActionResult MtCode(string code)
    {
        var info = MtCodeRegistry.Find(code);
        return info == null ? NotFound(new { error = $"Unknown MT code: {code}" }) : Ok(info);
    }

    /// <summary>
    /// Ingest status: per-file vectorization state + live Qdrant cluster status.
    /// Tells you which docs/ files are vectorized, skipped, and the cluster health.
    /// </summary>
    [HttpGet("ingest-status")]
    public async Task<IActionResult> IngestStatus(CancellationToken ct)
    {
        var docIngest = HttpContext.RequestServices.GetService<DocIngestService>();
        if (docIngest == null || !docIngest.IsConfigured)
            return BadRequest(new { error = "RAG/ingest not configured. Set OPENROUTER_API_KEY + QDRANT_* in .env." });

        var logger = HttpContext.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("RagIngest");
        var report = await docIngest.SyncAsync(logger!, ct);

        return Ok(new
        {
            totalFiles = report.TotalFiles,
            ingested = report.Ingested.Select(f => new { file = f.DocName, status = "vectorized", chunks = f.ChunkCount }),
            skipped = report.Skipped.Select(f => new { file = f.DocName, status = "skipped" }),
            qdrant = report.Qdrant == null ? null : new
            {
                collection = report.Qdrant.Collection,
                status = report.Qdrant.Status,
                points = report.Qdrant.PointsCount,
                indexedVectors = report.Qdrant.IndexedVectorsCount,
                schemaOk = report.Qdrant.PointsCount == report.Qdrant.IndexedVectorsCount,
                docsInStore = report.Qdrant.DocNames
            }
        });
    }
}

public record TranslateRequest(string Mt103);