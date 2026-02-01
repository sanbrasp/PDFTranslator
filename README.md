# PDFTranslator

A small CLI tool that extracts text from a PDF and (optionally) translates it.

---

## About
This program allows the user to input a PDF file and have it translated to English.  
This might simplify workflows for users who are more comfortable working 
with English task descriptions and documents.  
WIP - Will be buggy.  
Created by 1st year backend programming student on their second
semester of a 4 semester long course - be gentle.

AI has been used as a sparring partner, learning tool, for suggestions, 
documentation assistance, and ease of repetition (less writing, more coding).

This program is first and foremost a personal learning project and 
not intended to be a perfect work of art.  
However, suggestions, advice, collabs, etc. are warmly welcome.

---

## Requirements
- .NET 10 SDK
- JetBrains Rider (optional; any IDE works)

---

## Quick Start

```bash
dotnet build
dotnet run --project src/PDFTranslator.Cli -- -i "sample.pdf" -o "output.txt" -t "en" --provider dummy
```

---

## Acknowledgements
This project was developed with assistance from Microsoft M365 Copilot, used primarily to:

Generate initial project scaffolding ideas and folder structure.
Draft example implementations (e.g., DummyTranslator, PdfPigTextExtractor) in C#.
Provide troubleshooting guidance for Rider, .NET SDK project setup, NuGet references, and xUnit configuration.
Offer recommendations for architecture, naming, and clean code organization.
Suggest documentation text (including this section).

All code has been reviewed, modified, or rewritten by the human developer before inclusion.
Copilot was used as a supportive tool — not an autonomous code generator — and responsibility for all design decisions, 
final code, and validation remains with the project author.

External libraries acknowledged:

- UglyToad.PdfPig — PDF text extraction
- xUnit — Unit testing framework
- Microsoft.Extensions.DependencyInjection — Lightweight dependency injection

---

