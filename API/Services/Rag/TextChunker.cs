namespace Iso20022.Api.Services.Rag;

/// <summary>Simple text chunker for RAG ingestion (no external libs).</summary>
public static class TextChunker
{
    /// <summary>Split text into overlapping chunks of approx size tokens/words.</summary>
    public static List<string> Chunk(string text, int chunkSize = 300, int overlap = 50)
    {
        var words = text.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        var chunks = new List<string>();
        int i = 0;
        while (i < words.Length)
        {
            var take = Math.Min(chunkSize, words.Length - i);
            var chunk = string.Join(" ", words.Skip(i).Take(take));
            chunks.Add(chunk);
            i += chunkSize - overlap; // overlap keeps continuity
        }
        return chunks;
    }
}