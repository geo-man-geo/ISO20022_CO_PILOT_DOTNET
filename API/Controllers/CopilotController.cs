using Iso20022.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Iso20022.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CopilotController : ControllerBase
{
    private readonly Iso20022Service _service;

    public CopilotController(Iso20022Service service) => _service = service;

    /// <summary>Translate + validate an MT103 message.</summary>
    [HttpPost("translate")]
    public IActionResult Translate([FromBody] TranslateRequest req)
    {
        if (string.IsNullOrWhiteSpace(req?.Mt103))
            return BadRequest(new { error = "MT103 text is required" });

        return Ok(_service.Run(req.Mt103));
    }

    /// <summary>Health check.</summary>
    [HttpGet("health")]
    public IActionResult Health() => Ok(new { status = "ok" });
}

public record TranslateRequest(string Mt103);