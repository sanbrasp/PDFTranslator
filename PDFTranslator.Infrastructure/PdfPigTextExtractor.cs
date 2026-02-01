using PDFTranslator.Core;
using UglyToad.PdfPig;

namespace PDFTranslator.Infrastructure;

public sealed class PdfPigTextExtractor : ITextExtractor
{
    public string ExtractText(string pdfPath)
    {
        if (string.IsNullOrWhiteSpace(pdfPath))
            throw new ArgumentException("PDF path must not be empty.", nameof(pdfPath));
        if (!File.Exists(pdfPath))
            throw new FileNotFoundException("PDF file not found.", pdfPath);

        var sb = new System.Text.StringBuilder();
        using var document = PdfDocument.Open(pdfPath);

        foreach (var page in document.GetPages())
        {
            var text = page.Text;
            if (!string.IsNullOrWhiteSpace(text))
            {
                sb.AppendLine(text.Trim());
                sb.AppendLine(); // blank line between pages
            }
        }

        return sb.ToString().TrimEnd();
    }
}