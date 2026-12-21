using System.Text;
using System.Text.Json;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// Thin client for Qdrant (hosted cloud cluster).
///
/// KEY: this collection uses a NAMED dense vector "iso20022-vector" (size 1536,
/// Cosine) plus an optional sparse vector. So all upsert + search calls must be
/// addressed to the named dense vector, and the collection must NOT be
/// re-created if it already exists.
///
/// Config (env): QDRANT_URL, QDRANT_API_KEY, QDRANT_COLLECTION,
/// QDRANT_VECTOR_NAME (default "iso20022-vector"), QDRANT_VECTOR_SIZE (1536).
/// </summary>
public class QdrantClient
{
    private readonly HttpClient _http;
    private readonly string _collection;
    private readonly string _vectorName;
    private readonly int _vectorSize;
    private readonly string _apiKeyToken;

    public QdrantClient(string baseUrl, string apiKey, string collection, string vectorName, int vectorSize)
    {
        _collection = collection;
        _vectorName = vectorName;
        _vectorSize = vectorSize;
        _apiKeyToken = apiKey;
        _http = new HttpClient();
        // Guard against empty base URL (e.g. .env not loaded in local Rider runs).
        if (!string.IsNullOrWhiteSpace(baseUrl))
            _http.BaseAddress = new Uri(baseUrl.TrimEnd('/'));
        if (!string.IsNullOrWhiteSpace(apiKey))
            _http.DefaultRequestHeaders.Add("api-key", apiKey);
    }

    public bool IsConfigured => !string.IsNullOrEmpty(_http.BaseAddress?.ToString()) && !string.IsNullOrEmpty(_apiKeyToken);
    public string Collection => _collection;

    /// <summary>
    /// Ensure the collection exists. If it already exists (your case), do nothing —
    /// do NOT overwrite its config. Only create when genuinely missing.
    /// </summary>
    public async Task EnsureCollectionAsync(CancellationToken ct = default)
    {
        var exists = await CollectionExistsAsync(ct);
        if (exists) return;

        var payload = new
        {
            vectors = new Dictionary<string, object>
            {
                [_vectorName] = new
                {
                    size = _vectorSize,
                    distance = "Cosine"
                }
            },
            on_disk_payload = true
        };
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PutAsync($"/collections/{_collection}", content, ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task<bool> CollectionExistsAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"/collections/{_collection}", ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Upsert points addressed to the NAMED dense vector, tagged with a doc_name flag.</summary>
    public async Task UpsertAsync(IReadOnlyList<string> ids, IReadOnlyList<string> documents,
        IReadOnlyList<float[]> embeddings, string docName, CancellationToken ct = default)
    {
        var points = new List<object>();
        for (int i = 0; i < ids.Count; i++)
        {
            points.Add(new
            {
                id = PointId(ids[i]),
                vector = new Dictionary<string, object>
                {
                    [_vectorName] = embeddings[i]   // named vector key
                },
                payload = new { document = documents[i], doc_name = docName }
            });
        }
        var payload = new { points };
        var json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        var resp = await _http.PutAsync($"/collections/{_collection}/points", content, ct);
        resp.EnsureSuccessStatusCode();
    }

    /// <summary>Semantic search on the NAMED dense vector.</summary>
    public async Task<List<string>> SearchAsync(float[] queryEmbedding, int limit = 4, CancellationToken ct = default)
    {
        var payload = new
        {
            vector = new Dictionary<string, object>
            {
                [_vectorName] = queryEmbedding   // named vector key
            },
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

    private static ulong PointId(string s)
    {
        ulong hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(s))
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }
        return hash;
    }

    /// <summary>
    /// Scroll ALL points in the collection and return the set of distinct doc_name
    /// payload values. This is the internal "ingested flag" — docs whose name is
    /// already present are treated as already ingested and skipped.
    /// </summary>
    public async Task<HashSet<string>> GetIngestedDocNamesAsync(CancellationToken ct = default)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? lastId = null;

        while (true)
        {
            var payload = new Dictionary<string, object>
            {
                ["with_payload"] = new[] { "doc_name" },
                ["with_vector"] = false,
                ["limit"] = 100
            };
            if (lastId != null) payload["offset"] = PointId(lastId);

            var json = JsonSerializer.Serialize(payload);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            var resp = await _http.PostAsync($"/collections/{_collection}/points/scroll", content, ct);
            resp.EnsureSuccessStatusCode();
            var body = await resp.Content.ReadAsStringAsync(ct);

            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("result", out var res) ||
                !res.TryGetProperty("points", out var points) || points.GetArrayLength() == 0)
                break;

            string? nextLast = null;
            foreach (var p in points.EnumerateArray())
            {
                if (p.TryGetProperty("payload", out var pl) &&
                    pl.TryGetProperty("doc_name", out var dn))
                    set.Add(dn.GetString() ?? "");

                if (p.TryGetProperty("id", out var id))
                    nextLast = id.ToString();
            }
            if (nextLast == null || nextLast == lastId) break;
            lastId = nextLast;
        }

        return set;
    }

    /// <summary>
    /// Fetch live collection health from Qdrant: status, points_count,
    /// indexed_vectors_count. Returns null if not configured or the call fails.
    /// </summary>
    public async Task<QdrantStatus?> GetStatusAsync(CancellationToken ct = default)
    {
        if (!IsConfigured) return null;
        try
        {
            using var resp = await _http.GetAsync($"/collections/{_collection}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            var body = await resp.Content.ReadAsStringAsync(ct);

            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("result", out var r)) return null;

            var status = new QdrantStatus { Collection = _collection };
            if (r.TryGetProperty("status", out var st)) status.Status = st.GetString();
            if (r.TryGetProperty("points_count", out var pc)) status.PointsCount = pc.GetInt64();
            if (r.TryGetProperty("indexed_vectors_count", out var iv)) status.IndexedVectorsCount = iv.GetInt64();
            if (r.TryGetProperty("optimizer_status", out var os)) status.OptimizerStatus = os.GetString();

            // Attach the list of doc_names already present (per-doc vectorized flag).
            status.DocNames = (await GetIngestedDocNamesAsync(ct)).OrderBy(x => x).ToList();
            return status;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>Snapshot of Qdrant collection health for logging / an ingest-status view.</summary>
public class QdrantStatus
{
    public string Collection { get; set; } = "";
    public string? Status { get; set; }
    public long PointsCount { get; set; }
    public long IndexedVectorsCount { get; set; }
    public string? OptimizerStatus { get; set; }
    public List<string> DocNames { get; set; } = new();
}