using Microsoft.Extensions.DependencyInjection;
using PDFTranslator.Core;
using PDFTranslator.Infrastructure;

namespace PDFTranslator.Cli;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            var options = ParseArgs(args);
            if (options == null)
            {
                PrintHelp();
                return 1;
            }

            var services = new ServiceCollection();

            // Register implementations
            services.AddSingleton<ITextExtractor, PdfPigTextExtractor>();

            // Choose translator based on option
            if (string.Equals(options.Provider, "dummy", StringComparison.OrdinalIgnoreCase))
            {
                services.AddSingleton<ITranslator, DummyTranslator>();
            }
            else
            {
                Console.Error.WriteLine($"Unknown provider: {options.Provider}. Only 'dummy' is available in this prototype.");
                return 2;
            }

            using var provider = services.BuildServiceProvider();

            var extractor = provider.GetRequiredService<ITextExtractor>();
            var translator = provider.GetRequiredService<ITranslator>();

            Console.WriteLine("Reading PDF...");
            var rawText = extractor.ExtractText(options.InputPath);

            Console.WriteLine($"Translating to '{options.TargetLanguage}' using '{options.Provider}' provider...");
            var translated = translator.TranslateAsync(rawText, options.TargetLanguage).GetAwaiter().GetResult();

            Console.WriteLine("Writing output...");
            var outDir = Path.GetDirectoryName(options.OutputPath);
            if (!string.IsNullOrWhiteSpace(outDir) && !Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            File.WriteAllText(options.OutputPath, translated);

            Console.WriteLine($"Done. Output written to: {options.OutputPath}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 99;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("PDFTranslator - Extract and translate PDF text");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  PDFTranslator.Cli -i <input.pdf> -o <output.txt> -t <lang> [--provider dummy]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  -i, --input       Path to input PDF file");
        Console.WriteLine("  -o, --output      Path to output text file");
        Console.WriteLine("  -t, --target      Target language code (e.g., en, no, de)");
        Console.WriteLine("  --provider        Translator provider. Default: dummy");
    }

    private static Options? ParseArgs(string[] args)
    {
        if (args.Length == 0) return null;

        string? input = null, output = null, target = null, provider = "dummy";

        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];

            switch (arg)
            {
                case "-i":
                case "--input":
                    input = NextValue(args, ref i);
                    break;
                case "-o":
                case "--output":
                    output = NextValue(args, ref i);
                    break;
                case "-t":
                case "--target":
                    target = NextValue(args, ref i);
                    break;
                case "--provider":
                    provider = NextValue(args, ref i) ?? "dummy";
                    break;
                case "-h":
                case "--help":
                    return null;
                default:
                    // Unknown args ignored for now
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(input) ||
            string.IsNullOrWhiteSpace(output) ||
            string.IsNullOrWhiteSpace(target))
        {
            return null;
        }

        return new Options
        {
            InputPath = input!,
            OutputPath = output!,
            TargetLanguage = target!,
            Provider = provider!
        };
    }

    private static string? NextValue(string[] args, ref int i)
    {
        if (i + 1 < args.Length) { i++; return args[i]; }
        return null;
    }

    private sealed class Options
    {
        public string InputPath { get; init; } = "";
        public string OutputPath { get; init; } = "";
        public string TargetLanguage { get; init; } = "";
        public string Provider { get; init; } = "dummy";
    }
}