using Microsoft.Extensions.DependencyInjection; // DI container
using PDFTranslator.Core; // Interfaces
using PDFTranslator.Infrastructure; // Implementations
using System.Globalization; // Culture-insensitive comparisons
using System.Net.Http;     // For HttpClient in detection helper
using System.Text;         // For StringContent encoding
using System.Text.Json;    // For JSON (serialize/deserialize)
using System.Collections.Generic; // for List<DetectItem>
using System.Linq;                // for FirstOrDefault()

namespace PDFTranslator.Cli;

internal static class Program
{
    private static int Main(string[] args) // Entry point
    {
        try
        {
            var options = ParseArgs(args); // parse CLI options
            if (options == null) // missing required inputs → show help
            {
                PrintHelp();
                return 1;
            }

            // Normalize language code for LibreTranslate (map 'no' → 'nb')
            var normalizedLang = NormalizeLanguage(options.TargetLanguage); // ensure target code matches provider expectations

            // Compose DI
            var services = new ServiceCollection(); // create container
            services.AddSingleton<ITextExtractor, PdfPigTextExtractor>(); // register PDF extractor

            // Choose translator provider
            switch ((options.Provider ?? "libre").ToLower(CultureInfo.InvariantCulture)) // default to 'libre' for real translation
            {
                case "libre":
                    {
                        // Resolve base URL and key from CLI or environment, with a sensible free default
                        var baseUrl =
                            options.LibreUrl
                            ?? Environment.GetEnvironmentVariable("LIBRETRANSLATE_URL")
                            ?? "http://localhost:5000"; // public demo, usually no key needed
                        var apiKey =
                            options.LibreKey
                            ?? Environment.GetEnvironmentVariable("LIBRETRANSLATE_API_KEY"); // optional key (if your instance requires)
                        services.AddSingleton<ITranslator>(sp => new LibreTranslateTranslator(baseUrl, apiKey)); // register real translator
                        break;
                    }
                case "dummy":
                    services.AddSingleton<ITranslator, DummyTranslator>(); // echo translator
                    break;
                default:
                    Console.Error.WriteLine($"Unknown provider: {options.Provider}. Use 'libre' or 'dummy'."); // guard invalid provider
                    return 2;
            }

            using var provider = services.BuildServiceProvider(); // build DI container

            var extractor = provider.GetRequiredService<ITextExtractor>(); // resolve extractor
            var translator = provider.GetRequiredService<ITranslator>(); // resolve translator

            Console.WriteLine("Reading PDF...");
            var rawText = extractor.ExtractText(options.InputPath);

            // Optional info: if using 'libre', detect likely source language, but DO NOT skip translation.
            if (string.Equals(options.Provider ?? "libre", "libre", StringComparison.OrdinalIgnoreCase))
            {
                var detectBaseUrl =
                    options.LibreUrl
                    ?? Environment.GetEnvironmentVariable("LIBRETRANSLATE_URL")
                    ?? "http://localhost:5000"; // typically overridden to http://localhost:5000

                var detected = DetectLanguageViaLibre(rawText, detectBaseUrl);
                if (!string.IsNullOrWhiteSpace(detected))
                {
                    Console.WriteLine($"Detected source language: '{detected}' (will translate to '{normalizedLang}')");
                }
            }

            Console.WriteLine($"Translating to '{normalizedLang}' using '{(options.Provider ?? "libre")}' provider...");
            var translated = translator.TranslateAsync(rawText, normalizedLang).GetAwaiter().GetResult();

            // Compute output path:
            //  - If user provided -o, we still avoid overwrite by uniquifying.
            //  - If -o is omitted, write next to the input as: <name>.translated.<lang>.txt (and uniquify).
            var defaultOutput = BuildDefaultOutputPath(options.InputPath, normalizedLang); // propose default path
            var requested = options.OutputPath; // could be null/empty
            var finalOutput = EnsureUniquePath(!string.IsNullOrWhiteSpace(requested) ? requested! : defaultOutput); // pick & uniquify

            Console.WriteLine("Writing output..."); // status
            var outDir = Path.GetDirectoryName(finalOutput); // get target directory
            if (!string.IsNullOrWhiteSpace(outDir) && !Directory.Exists(outDir)) // ensure dir exists
                Directory.CreateDirectory(outDir); // create it

            File.WriteAllText(finalOutput, translated); // save translated text

            Console.WriteLine($"Done. Output written to: {finalOutput}"); // success
            return 0; // ok
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message); // show error message
            return 99; // generic error code
        }
    }

    private static void PrintHelp() // Help text (note: -o is now optional; new flags shown)
    {
        Console.WriteLine("PDFTranslator - Extract and translate PDF text");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  PDFTranslator.Cli -i <input.pdf> -t <lang> [-o <output.txt>] [--provider libre|dummy] [--libre-url <url>] [--libre-key <key>]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  -i, --input        Path to input PDF file (required)");
        Console.WriteLine("  -t, --target       Target language code (e.g., en, nb, de) (required)");
        Console.WriteLine("  -o, --output       Output text file (optional). If omitted, a unique file is generated next to input.");
        Console.WriteLine("  --provider         Translator provider: 'libre' (real, default) or 'dummy'.");
        Console.WriteLine("  --libre-url        LibreTranslate base URL (optional). Defaults to $LIBRETRANSLATE_URL or https://translate.argosopentech.com.");
        Console.WriteLine("  --libre-key        LibreTranslate API key (optional). Defaults to $LIBRETRANSLATE_API_KEY.");
        Console.WriteLine();
    }

    private static string NormalizeLanguage(string code) // Map 'no' to 'nb' for Norwegian Bokmål
        => string.Equals(code, "no", StringComparison.OrdinalIgnoreCase) ? "nb" : code; // friendly normalization

    private static string BuildDefaultOutputPath(string inputPath, string lang) // Build <name>.translated.<lang>.txt
    {
        var dir = Path.GetDirectoryName(inputPath) ?? ""; // directory of input
        var name = Path.GetFileNameWithoutExtension(inputPath); // filename without extension
        var candidate = $"{name}.translated.{lang}.txt"; // base output filename
        return Path.Combine(dir, candidate); // build path
    }

    private static string EnsureUniquePath(string path) // Avoid overwriting existing files
    {
        if (!File.Exists(path)) return path; // if free, use it

        var dir = Path.GetDirectoryName(path) ?? ""; // extract dir
        var name = Path.GetFileNameWithoutExtension(path); // extract name
        var ext = Path.GetExtension(path); // extract extension

        for (int i = 2; ; i++) // start at (2) like common OS behavior
        {
            var candidate = Path.Combine(dir, $"{name} ({i}){ext}"); // try name (i)
            if (!File.Exists(candidate)) return candidate; // return first available
        }
    }

    private static Options? ParseArgs(string[] args) // Simple arg parser; now -o is optional; adds --libre-url / --libre-key
    {
        if (args.Length == 0) return null; // no args → show help

        string? input = null, output = null, target = null, provider = "libre"; // defaults (provider=libre)
        string? libreUrl = null, libreKey = null; // optional provider settings

        for (int i = 0; i < args.Length; i++) // iterate args
        {
            var arg = args[i]; // current token

            switch (arg)
            {
                case "-i":
                case "--input":
                    input = NextValue(args, ref i); // read path value
                    break;
                case "-o":
                case "--output":
                    output = NextValue(args, ref i); // read output value (optional)
                    break;
                case "-t":
                case "--target":
                    target = NextValue(args, ref i); // read language code
                    break;
                case "--provider":
                    provider = NextValue(args, ref i) ?? "libre"; // read provider name
                    break;
                case "--libre-url":
                    libreUrl = NextValue(args, ref i); // read LibreTranslate base URL
                    break;
                case "--libre-key":
                    libreKey = NextValue(args, ref i); // read LibreTranslate API key
                    break;
                case "-h":
                case "--help":
                    return null; // ask to print help
                default:
                    // Unknown tokens ignored (keeps parser minimal)
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(input) || string.IsNullOrWhiteSpace(target)) // required: input + target
        {
            return null; // invalid → show help
        }

        return new Options // package parsed values
        {
            InputPath = input!,
            OutputPath = output, // can be null
            TargetLanguage = target!,
            Provider = provider!,
            LibreUrl = libreUrl,
            LibreKey = libreKey
        };
    }

    private static string? NextValue(string[] args, ref int i) // helper to read the next token
    {
        if (i + 1 < args.Length) { i++; return args[i]; } // advance & return
        return null; // missing value → null
    }
    
    private static string? DetectLanguageViaLibre(string text, string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var sample = text.Length > 2000 ? text.Substring(0, 2000) : text;

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var payload = new { q = sample };
        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var content = new StringContent(json, Encoding.UTF8, "application/json");

        try
        {
            var url = (baseUrl ?? "").TrimEnd('/') + "/detect";
            using var res = http.PostAsync(url, content).GetAwaiter().GetResult();
            if (!res.IsSuccessStatusCode) return null;

            using var stream = res.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
            var result = JsonSerializer.Deserialize<List<DetectItem>>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var lang = result?.FirstOrDefault()?.language;
            return NormalizeLanguage(lang ?? "");
        }
        catch
        {
            return null;
        }
    }

    private sealed class DetectItem
    {
        public string language { get; init; } = "";
        public double confidence { get; init; }
    }

    private sealed class Options // DTO for parsed args
    {
        public string InputPath { get; init; } = ""; // required
        public string? OutputPath { get; init; } // optional
        public string TargetLanguage { get; init; } = ""; // required
        public string Provider { get; init; } = "libre"; // default provider
        public string? LibreUrl { get; init; } // optional flag/env
        public string? LibreKey { get; init; } // optional flag/env
    }
}