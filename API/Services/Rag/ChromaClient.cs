using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// Thin client for ChromaDB's HTTP API. Creates a collection, adds documents
/// with embeddings, and runs K-NN similarity searches.
/// </summary>
public class ChromaClient
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private string? _collection;

    public ChromaClient(string baseUrl)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient();
        // Chroma can be behind an API key; optional header.
        // var key = Environment.GetEnvironmentVariable("CHROMA_API_KEY");
        // if (!string.IsNullOrEmpty(key)) _http.DefaultRequestHeaders.Add("X-Chroma-Token", key);
    }

    public bool IsConfigured => !string.IsNullOrEmpty(_baseUrl);

    public async Task<string> GetOrCreateCollectionAsync(string name, CancellationToken ct = default)
    {
        // Try get, else create.
        try
        {
            var r = await _http.GetAsync($"{_baseUrl}/api/v1/collections/{name}", ct);
            if (r.IsSuccessStatusCode)
            {
                _collection = name;
                return name;
            }
        }
        catch { }

        var body = JsonSerializer.Serialize(new { name });
        using var content = new StringContent(body, Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync($"{_baseUrl}/api/v1/collections", content, ct);
        // Chroma returns 200 on existing too.
        resp.EnsureSuccessStatusCode();
        _collection = name;
        return name;
    }

    public async Task AddAsync(IReadOnlyList<string> ids, IReadOnlyList<string> documents,
        IReadOnlyList<float[]>? embeddings, CancellationToken ct = default)
    {
        if (_collection is null) throw new InvalidOperationException("Collection not initialized");
        var payload = new Dictionary<string, object>
        {
            ["ids"] = ids,
            ["documents"] = documents
        };
        if (embeddings is not null)
        {
            payload["embeddings"] = embeddings.Select(e => (object)e).ToArray();
        }
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync($"{_baseUrl}/api/v1/collections/{_collection}/add", content, ct);
        resp.EnsureSuccessStatusCode();
    }

    public async Task<List<ChromaHit>> QueryAsync(float[] queryEmbedding, int nResults = 5, CancellationToken ct = default)
    {
        if (_collection is null) throw new InvalidOperationException("Collection not initialized");
        var payload = new { query_embeddings = new[] { queryEmbedding }, n_results = nResults, include = new[] { "documents", "distances" } };
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PostAsync($"{_baseUrl}/api/v1/collections/{_collection}/query", content, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync(ct);

        using var doc = JsonDocument.Parse(body);
        var hits = new List<ChromaHit>();
        // Chroma returns arrays: { documents: [[...]], distances: [[...]] }
        if (doc.RootElement.TryGetProperty("documents", out var docs) && docs.GetArrayLength() > 0)
        {
            var docArr = docs[0];
            var distArr = doc.RootElement.TryGetProperty("distances", out var dist) ? dist[0] : default;
            int i = 0;
            foreach (var d in docArr.EnumerateArray())
            {
                double? distance = null;
                if (distArr.ValueKind != JsonValueKind.Undefined && i < distArr.GetArrayLength())
                    distance = distArr[i].GetDouble();
                hits.Add(new ChromaHit(d.GetString() ?? "", distance));
                i++;
            }
        }
        return hits;
    }
}

public record ChromaHit(string Document, double? Distance);