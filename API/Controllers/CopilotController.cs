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
    /// Translate + validate an MT103 message. INTERNAL RAG is used to generate a
    /// better AI error message when the template explainer isn't good enough.
    /// The user only ever sees the improved error — never the RAG plumbing.
    /// Also detects the MT message type and attaches its registry info.
    /// </summary>
    [HttpPost("translate")]
    public async Task<IActionResult> Translate([FromBody] TranslateRequest req, CancellationToken ct)
    {
        _logger.LogInformation(" =========== Copilot Translate Request =========== ");

        if (string.IsNullOrWhiteSpace(req?.Mt103))
            return BadRequest(new { error = "MT103 text is required" });

        var result = _service.Run(req.Mt103);

        // Internal RAG: if there are issues (template may not be good enough),
        // try to generate a better, spec-grounded error message. Falls back to
        // the template silently if RAG is unconfigured or retrieval fails.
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