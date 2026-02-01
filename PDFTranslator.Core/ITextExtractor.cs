namespace PDFTranslator.Core;

public interface ITextExtractor
{
    /// <summary>
    /// Extracts plain text from a PDF file at the given path.
    /// </summary>
    string ExtractText(string pdfPath);
}