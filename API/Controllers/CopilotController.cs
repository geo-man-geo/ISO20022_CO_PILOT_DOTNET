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
    /// ADAPTIVE detection: the MT type is determined from the Qdrant knowledge
    /// base FIRST (embed → retrieve spec chunks → grounded LLM classification),
    /// and only falls back to code heuristics if RAG is unavailable or returns
    /// nothing. INTERNAL RAG also improves the error message when the template
    /// isn't good enough. The user only ever sees the result, never RAG plumbing.
    /// </summary>
    [HttpPost("translate")]
    public async Task<IActionResult> Translate([FromBody] TranslateRequest req, CancellationToken ct)
    {
        _logger.LogInformation(" =========== Copilot Translate Request =========== ");

        if (string.IsNullOrWhiteSpace(req?.Mt103))
            return BadRequest(new { error = "MT103 text is required" });

        var result = _service.Run(req.Mt103);

        // 1. Adaptive MT-type detection: Qdrant knowledge base first.
        var ragMtType = await _rag.DetectMtTypeAsync(req.Mt103, ct);
        var mtType = ragMtType ?? result.MtType;   // RAG wins; code heuristic is fallback
        result.MtType = mtType;
        result.MtInfo = mtType != null ? MtCodeRegistry.Find(mtType) : null;

        // 2. Internal RAG: better, spec-grounded error message if there are issues.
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
}

public record TranslateRequest(string Mt103);