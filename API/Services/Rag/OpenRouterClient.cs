using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Iso20022.Api.Services.Rag;

/// <summary>
/// Thin client for OpenRouter (OpenAI-compatible). Handles chat completions
/// and embeddings. Uses your existing OpenRouter key.
/// </summary>
public class OpenRouterClient
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly string _baseUrl;
    private readonly string _model;
    private readonly string _embedModel;

    public OpenRouterClient(string apiKey, string baseUrl, string model, string embedModel)
    {
        _apiKey = apiKey;
        _baseUrl = baseUrl;
        _model = model;
        _embedModel = embedModel;
        _http = new HttpClient();
        _http.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
    }

    public bool IsConfigured => !string.IsNullOrEmpty(_apiKey);

    public async Task<string> ChatAsync(string system, string user, CancellationToken ct = default)
    {
        var req = new
        {
            model = _model,
            temperature = 0.2,
            messages = new[]
            {
                new { role = "system", content = system },
                new { role = "user", content = user }
            }
        };
        var json = JsonSerializer.Serialize(req);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync($"{_baseUrl}/chat/completions", content, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        var req = new { model = _embedModel, input = text };
        var json = JsonSerializer.Serialize(req);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await _http.PostAsync($"{_baseUrl}/embeddings", content, ct);
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        var arr = doc.RootElement.GetProperty("data")[0].GetProperty("embedding");
        var list = new List<float>();
        foreach (var e in arr.EnumerateArray()) list.Add(e.GetSingle());
        return list.ToArray();
    }
}