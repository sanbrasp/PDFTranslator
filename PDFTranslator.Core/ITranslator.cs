namespace PDFTranslator.Core;

public interface ITranslator
{
    /// <summary>
    /// Translates the given text into the target language (BCP-47 code, e.g., "en", "no", "de").
    /// </summary>
    Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken ct = default);
}