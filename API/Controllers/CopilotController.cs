using Iso20022.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Iso20022.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CopilotController : ControllerBase
{
    private readonly Iso20022Service _service;
    private readonly ILogger<Iso20022Service> _logger;

    public CopilotController(Iso20022Service service, ILogger<Iso20022Service> logger)
    {
        _service = service;
        _logger = logger;
    }

    /// <summary>Translate + validate an MT103 message.</summary>
    [HttpPost("translate")]
    public IActionResult Translate([FromBody] TranslateRequest req)
    {
        _logger.LogInformation(" =========== Copilot Translate Request =========== ");

        if (string.IsNullOrWhiteSpace(req?.Mt103))
            return BadRequest(new { error = "MT103 text is required" });

        return Ok(_service.Run(req.Mt103));
    }

    /// <summary>Health check.</summary>
    [HttpGet("health")]
    public IActionResult Health()
    {
        _logger.LogInformation(" =========== Copilot Health Check ========= ");
        return Ok(new { status = "ok" });
    }
}

public record TranslateRequest(string Mt103);