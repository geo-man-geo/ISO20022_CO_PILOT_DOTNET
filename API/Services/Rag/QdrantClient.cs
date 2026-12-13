using System.Text;
using System.Text.Json;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// Thin client for Qdrant (hosted cloud cluster). Creates a collection, upserts
/// points with embeddings, and runs K-NN similarity search.
///
/// Config (env): QDRANT_URL, QDRANT_API_KEY, QDRANT_CLUSTER_ID, QDRANT_COLLECTION,
/// QDRANT_VECTOR_SIZE (default 1536 for text-embedding-3-small).
/// </summary>
public class QdrantClient
{
    private readonly HttpClient _http;
    private readonly string _collection;
    private readonly int _vectorSize;

    public QdrantClient(string baseUrl, string apiKey, string collection, int vectorSize)
    {
        _collection = collection;
        _vectorSize = vectorSize;
        _http = new HttpClient();
        _http.BaseAddress = new Uri(baseUrl.TrimEnd('/'));
        // Qdrant cloud uses the "api-key" header (or Authorization: Bearer).
        _http.DefaultRequestHeaders.Add("api-key", apiKey);
    }

    public bool IsConfigured => !string.IsNullOrEmpty(_http.BaseAddress?.ToString());

    /// <summary>Ensure the collection exists with the right vector params (idempotent).</summary>
    public async Task EnsureCollectionAsync(CancellationToken ct = default)
    {
        // Create/update collection. Qdrant PUT /collections/{name} with vectors config.
        var payload = new
        {
            vectors = new
            {
                size = _vectorSize,
                distance = "Cosine"
            }
        };
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PutAsync($"/collections/{_collection}", content, ct);
        // 200=created, or already exists. Treat non-2xx (other than already-exists) as error.
        if (!resp.IsSuccessStatusCode && (int)resp.StatusCode != 409)
            resp.EnsureSuccessStatusCode();
    }

    /// <summary>Upsert points (id → vector → payload/document).</summary>
    public async Task UpsertAsync(IReadOnlyList<string> ids, IReadOnlyList<string> documents,
        IReadOnlyList<float[]> embeddings, CancellationToken ct = default)
    {
        var points = new List<object>();
        for (int i = 0; i < ids.Count; i++)
        {
            points.Add(new
            {
                id = PointId(ids[i]),
                vector = embeddings[i],
                payload = new { document = documents[i] }
            });
        }
        var payload = new { points };
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PutAsync($"/collections/{_collection}/points", content, ct);
        resp.EnsureSuccessStatusCode();
    }

    /// <summary>Semantic search: return the top-N closest payload documents.</summary>
    public async Task<List<string>> SearchAsync(float[] queryEmbedding, int limit = 4, CancellationToken ct = default)
    {
        var payload = new
        {
            vector = queryEmbedding,
            limit,
            with_payload = true
        };
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync($"/collections/{_collection}/points/search", content, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync(ct);

        using var doc = JsonDocument.Parse(body);
        var results = new List<string>();
        if (doc.RootElement.TryGetProperty("result", out var res))
        {
            foreach (var p in res.EnumerateArray())
            {
                if (p.TryGetProperty("payload", out var pl) &&
                    pl.TryGetProperty("document", out var d))
                {
                    results.Add(d.GetString() ?? "");
                }
            }
        }
        return results;
    }

    /// <summary>Stable numeric point id from a string (Qdrant accepts uint64 or uuid).</summary>
    private static ulong PointId(string s)
    {
        // Simple FNV-1a 64-bit hash for deterministic point ids.
        ulong hash = 14695981039346656037UL;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(s))
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }
        return hash;
    }
}