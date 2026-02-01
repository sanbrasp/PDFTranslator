using System.Net.Http;
using System.Text;
using System.Text.Json;
using PDFTranslator.Core;

namespace PDFTranslator.Infrastructure;

public sealed class LibreTranslateTranslator : ITranslator
{
    private readonly string _baseUrl;
    private readonly string? _apiKey;

    private static readonly HttpClient _http = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public LibreTranslateTranslator(string baseUrl, string? apiKey = null)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey;
    }

    public async Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        // If the text is basically empty, nothing to translate (avoid no-op confusion).
        var textTrim = text.Trim();
        if (textTrim.Length == 0) return string.Empty;

        // 1) Get what the server supports (codes like "nb"/"no")
        var supported = await GetSupportedLanguageCodesAsync(ct).ConfigureAwait(false); // GET /languages
        // 2) Detect majority language from multiple snippets (mode)
        var detected = await DetectMajorityAsync(textTrim, ct).ConfigureAwait(false);   // POST /detect on multiple samples

        // 3) Normalize both source & target to what the server supports
        var target = NormalizeToSupported(targetLanguage, supported);
        string source = string.IsNullOrWhiteSpace(detected) ? "auto" : NormalizeToSupported(detected!, supported);

        // 4) First attempt: translate in batches with source (auto or detected)
        var chunks = ChunkText(textTrim, maxChunkChars: 4000);
        var translated = await TranslateBatchedAsync(chunks, source, target, ct).ConfigureAwait(false);

        // 5) If it still looks unchanged:
        if (LooksUnchanged(textTrim, translated))
        {
            // If we used auto but have a detected lang: try explicit detected→target
            if (source == "auto" && !string.IsNullOrWhiteSpace(detected))
            {
                var forced = await TranslateBatchedAsync(chunks, NormalizeToSupported(detected!, supported), target, ct).ConfigureAwait(false);
                if (!LooksUnchanged(textTrim, forced)) return forced;
            }

            // If detected == target (e.g., en) or detect was inconclusive, try forcing Norwegian once
            // Typical scenario: Norwegian text misdetected as en → we force nb (then no) once.
            if (!string.Equals(target, "nb", StringComparison.OrdinalIgnoreCase) && supported.Contains("nb"))
            {
                var nbForced = await TranslateBatchedAsync(chunks, "nb", target, ct).ConfigureAwait(false);
                if (!LooksUnchanged(textTrim, nbForced)) return nbForced;
            }
            if (supported.Contains("no"))
            {
                var noForced = await TranslateBatchedAsync(chunks, "no", target, ct).ConfigureAwait(false);
                if (!LooksUnchanged(textTrim, noForced)) return noForced;
            }
        }

        return translated;
    }

    // ---- network helpers ----

    private async Task<HashSet<string>> GetSupportedLanguageCodesAsync(CancellationToken ct)
    {
        using var res = await _http.GetAsync($"{_baseUrl}/languages", ct).ConfigureAwait(false); // GET /languages (docs)
        res.EnsureSuccessStatusCode();
        await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var items = await JsonSerializer.DeserializeAsync<List<LangItem>>(stream, _json, ct).ConfigureAwait(false) ?? new();
        return items.Select(i => i.code)
                    .Where(c => !string.IsNullOrWhiteSpace(c))
                    .Select(c => c!.Trim().ToLowerInvariant())
                    .ToHashSet();
    }

    private async Task<string?> DetectAsync(string text, CancellationToken ct)
    {
        var payload = new Dictionary<string, object?> { ["q"] = text }; // POST /detect with { q }
        if (_apiKey is not null) payload["api_key"] = _apiKey;

        using var content = new StringContent(JsonSerializer.Serialize(payload, _json), Encoding.UTF8, "application/json");
        using var res = await _http.PostAsync($"{_baseUrl}/detect", content, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode) return null;

        await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var items = await JsonSerializer.DeserializeAsync<List<DetectItem>>(stream, _json, ct).ConfigureAwait(false);
        return items?.FirstOrDefault()?.language;
    }

    private async Task<string?> DetectMajorityAsync(string fullText, CancellationToken ct)
    {
        // Take up to 5 evenly-distributed snippets (1000 chars each) and vote the mode
        const int maxSamples = 5;
        const int window = 1000;

        var len = fullText.Length;
        var positions = EvenlySpacedPositions(len, maxSamples);
        var votes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var pos in positions)
        {
            var take = Math.Min(window, len - pos);
            if (take <= 0) continue;
            var snippet = fullText.Substring(pos, take);
            var lang = await DetectAsync(snippet, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(lang)) continue;
            votes.TryGetValue(lang!, out int count);
            votes[lang!] = count + 1;
        }

        if (votes.Count == 0) return null;
        return votes.OrderByDescending(kv => kv.Value).First().Key; // mode
    }

    private static IEnumerable<int> EvenlySpacedPositions(int length, int samples)
    {
        if (length <= 0 || samples <= 0) yield break;
        var step = Math.Max(1, length / samples);
        for (int i = 0; i < length; i += step) yield return i;
    }

    private async Task<string> TranslateOnceAsync(string text, string source, string target, CancellationToken ct)
    {
        var payload = new Dictionary<string, object?>
        {
            ["q"] = text,
            ["source"] = source,
            ["target"] = target,
            ["format"] = "text"
        };
        if (_apiKey is not null) payload["api_key"] = _apiKey;

        using var content = new StringContent(JsonSerializer.Serialize(payload, _json), Encoding.UTF8, "application/json");
        using var res = await _http.PostAsync($"{_baseUrl}/translate", content, ct).ConfigureAwait(false); // POST /translate (docs)

        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new InvalidOperationException($"LibreTranslate error {(int)res.StatusCode}: {body}");
        }

        await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var root = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var tt = root.RootElement.GetProperty("translatedText");
        return tt.ValueKind == JsonValueKind.String
            ? tt.GetString() ?? string.Empty
            : string.Join("\n\n", tt.EnumerateArray().Select(e => e.GetString() ?? string.Empty));
    }

    private async Task<string> TranslateBatchedAsync(List<string> chunks, string source, string target, CancellationToken ct)
    {
        if (chunks.Count == 1) return await TranslateOnceAsync(chunks[0], source, target, ct).ConfigureAwait(false);

        var payload = new Dictionary<string, object?>
        {
            ["q"] = chunks, // batch: q: string[]
            ["source"] = source,
            ["target"] = target,
            ["format"] = "text"
        };
        if (_apiKey is not null) payload["api_key"] = _apiKey;

        using var content = new StringContent(JsonSerializer.Serialize(payload, _json), Encoding.UTF8, "application/json");
        using var res = await _http.PostAsync($"{_baseUrl}/translate", content, ct).ConfigureAwait(false); // batch POST (docs)

        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new InvalidOperationException($"LibreTranslate error {(int)res.StatusCode}: {body}");
        }

        await using var stream = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var root = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        var tt = root.RootElement.GetProperty("translatedText");

        if (tt.ValueKind == JsonValueKind.Array)
            return string.Join("\n\n", tt.EnumerateArray().Select(e => e.GetString() ?? string.Empty));

        // Defensive: tolerate single string
        return tt.ValueKind == JsonValueKind.String ? (tt.GetString() ?? string.Empty) : string.Empty;
    }

    // ---- text processing helpers ----

    private static bool LooksUnchanged(string original, string translated)
    {
        // Compare ignoring whitespace collapse; if identical, consider unchanged
        string norm(string s) => string.Join(' ', (s ?? "").Split(default(string[]), StringSplitOptions.RemoveEmptyEntries));
        return string.Equals(norm(original), norm(translated), StringComparison.Ordinal);
    }

    private static List<string> ChunkText(string text, int maxChunkChars)
    {
        // Paragraph-aware chunking
        var paragraphs = text.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.None);
        var chunks = new List<string>();
        var sb = new StringBuilder();

        foreach (var para in paragraphs)
        {
            var p = para.TrimEnd();
            if (p.Length == 0)
            {
                if (sb.Length > 0 && sb[^1] != '\n') sb.Append('\n');
                sb.Append('\n');
                continue;
            }

            if (sb.Length + p.Length + 2 <= maxChunkChars)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append(p);
            }
            else
            {
                if (sb.Length > 0) { chunks.Add(sb.ToString()); sb.Clear(); }
                if (p.Length <= maxChunkChars) sb.Append(p);
                else foreach (var piece in SplitHard(p, maxChunkChars)) chunks.Add(piece);
            }
        }

        if (sb.Length > 0) chunks.Add(sb.ToString());
        if (chunks.Count == 0) chunks.Add(string.Empty);
        return chunks;
    }

    private static IEnumerable<string> SplitHard(string text, int maxLen)
    {
        var sentences = text.Split(new[] { ". ", "? ", "! " }, StringSplitOptions.None);
        var sb = new StringBuilder();
        foreach (var s in sentences)
        {
            var add = sb.Length == 0 ? s : (". " + s);
            if (sb.Length + add.Length > maxLen)
            {
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
                if (add.Length <= maxLen) sb.Append(add);
                else
                {
                    for (int i = 0; i < add.Length; i += maxLen)
                        yield return add.Substring(i, Math.Min(maxLen, add.Length - i));
                }
            }
            else sb.Append(add);
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    // ---- normalization & DTOs ----

    private string NormalizeToSupported(string code, HashSet<string> supported)
    {
        var c = (code ?? "").Trim().ToLowerInvariant();
        if (supported.Contains(c)) return c;

        // alias between nb <-> no if only one is present on server
        if (c == "nb" && supported.Contains("no")) return "no";
        if (c == "no" && supported.Contains("nb")) return "nb";

        return c;
    }

    private sealed record LangItem(string code, string name);
    private sealed record DetectItem(string language, double confidence);
}