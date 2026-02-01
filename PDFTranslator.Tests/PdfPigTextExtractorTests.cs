using System.IO;
using PDFTranslator.Infrastructure;
using Xunit;

namespace PDFTranslator.Tests;

public class PdfPigTextExtractorTests
{
    [Fact]
    public void Throws_When_File_Not_Found()
    {
        var extractor = new PdfPigTextExtractor();
        var missingPath = "this-file-does-not-exist-123.pdf";

        var ex = Assert.Throws<FileNotFoundException>(() => extractor.ExtractText(missingPath));
        Assert.Contains("this-file-does-not-exist-123.pdf", ex.FileName ?? string.Empty);
    }
}