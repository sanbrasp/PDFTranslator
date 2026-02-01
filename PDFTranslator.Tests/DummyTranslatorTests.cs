using System.Threading.Tasks;
using PDFTranslator.Infrastructure;
using Xunit;

namespace PDFTranslator.Tests;

public class DummyTranslatorTests
{
    [Fact]
    public async Task Echoes_Input_Text()
    {
        var t = new DummyTranslator();
        var input = "Hello world!";
        var output = await t.TranslateAsync(input, "no");
        Assert.Equal(input, output);
    }
}