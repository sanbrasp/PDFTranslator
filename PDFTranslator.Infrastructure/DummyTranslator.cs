using PDFTranslator.Core;

namespace PDFTranslator.Infrastructure;

public sealed class DummyTranslator : ITranslator
{
    public Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken ct = default)
    {
        // Prototype: pass-through. Replace with a real provider later.
        return Task.FromResult(text);
    }
}