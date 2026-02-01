# PDFTranslator

A small CLI tool that extracts text from a PDF and (optionally) translates it.

## Requirements
- .NET 10 SDK
- JetBrains Rider (optional; any IDE works)

## Quick Start

```bash
dotnet build
dotnet run --project src/PDFTranslator.Cli -- -i "sample.pdf" -o "output.txt" -t "en" --provider dummy