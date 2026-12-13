using Iso20022.Api.Services.Rag;
using Microsoft.AspNetCore.Mvc;

namespace Iso20022.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RagController : ControllerBase
{
    private readonly RagService _rag;

    public RagController(RagService rag) => _rag = rag;

    /// <summary>Ingest ISO 20022 spec text (chunk → embed → store in ChromaDB).</summary>
    [HttpPost("ingest")]
    public async Task<IActionResult> Ingest([FromBody] IngestRequest req, CancellationToken ct)
    {
        if (!_rag.IsConfigured)
            return BadRequest(new { error = "RAG not configured. Set OPENROUTER_API_KEY and CHROMA_BASE_URL." });
        if (string.IsNullOrWhiteSpace(req?.Text))
            return BadRequest(new { error = "text is required" });

        var chunks = TextChunker.Chunk(req.Text, req.ChunkSize ?? 300, req.Overlap ?? 50);
        var msg = await _rag.IngestAsync(chunks, ct);
        return Ok(new { message = msg, chunkCount = chunks.Count });
    }

    /// <summary>Ask a question grounded in the ISO 20022 spec retrieved from ChromaDB.</summary>
    [HttpPost("ask")]
    public async Task<IActionResult> Ask([FromBody] AskRequest req, CancellationToken ct)
    {
        if (!_rag.IsConfigured)
            return BadRequest(new { error = "RAG not configured. Set OPENROUTER_API_KEY and CHROMA_BASE_URL." });
        if (string.IsNullOrWhiteSpace(req?.Question))
            return BadRequest(new { error = "question is required" });

        var (answer, context) = await _rag.AskAsync(req.Question, req.TopK ?? 5, ct);
        return Ok(new { answer, context = context.Select(h => h.Document).ToList() });
    }
}

public record IngestRequest(string Text, int? ChunkSize, int? Overlap);
public record AskRequest(string Question, int? TopK);