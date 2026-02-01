using System.Net.Http; // HttpClient for HTTP calls
using System.Text; // Encoding for request content
using System.Text.Json; // JSON (serialize/deserialize)
using PDFTranslator.Core; // ITranslator interface

namespace PDFTranslator.Infrastructure; // Keep implementations under Infrastructure

public sealed class LibreTranslateTranslator : ITranslator // Real translator implementing ITranslator
{
    private readonly string _baseUrl; // Base URL of the LibreTranslate instance
    private readonly string? _apiKey; // Optional API key (some instances require it)
    private static readonly HttpClient _http = new(); // Reuse a single HttpClient instance
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web); // JSON settings with web defaults

    public LibreTranslateTranslator(string baseUrl, string? apiKey = null) // Constructor accepts URL and optional key
    {
        _baseUrl = baseUrl.TrimEnd('/'); // Ensure no trailing slash so we can append "/translate"
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey; // Normalize empty values to null
    }

    public async Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken ct = default) // ITranslator impl
    {
        if (string.IsNullOrEmpty(text)) return string.Empty; // Nothing to translate → empty result

        // Build request payload as a dictionary so we can omit api_key when not provided
        var payload = new Dictionary<string, object?> // JSON body map
        {
            ["q"] = text, // the text to translate
            ["source"] = "auto", // let server detect source language
            ["target"] = targetLanguage, // normalized target language (handled by caller)
            ["format"] = "text" // plain text; use "html" if you want HTML preservation
        };
        if (_apiKey is not null) payload["api_key"] = _apiKey; // include api_key only when we have one

        // Serialize the payload and send POST /translate
        using var content = new StringContent(JsonSerializer.Serialize(payload, _jsonOptions), Encoding.UTF8, "application/json"); // JSON request
        using var res = await _http.PostAsync($"{_baseUrl}/translate", content, ct).ConfigureAwait(false); // POST to /translate

        if (!res.IsSuccessStatusCode) // Non-2xx → throw with body for debugging
        {
            var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false); // read response text
            throw new InvalidOperationException($"LibreTranslate error {(int)res.StatusCode}: {body}"); // surface status + body
        }

        // Parse JSON: { "translatedText": "..." }
        await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false); // read response stream
        var dto = await JsonSerializer.DeserializeAsync<LibreResponse>(stream, _jsonOptions, ct).ConfigureAwait(false); // deserialize
        return dto?.translatedText ?? string.Empty; // return translated text or empty if somehow null
    }

    private sealed record LibreResponse(string translatedText); // DTO for response shape
}