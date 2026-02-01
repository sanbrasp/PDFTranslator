# Contributing to PDFTranslator

Thank you for your interest in contributing! This document explains how to set up the project, propose changes, and follow our conventions so reviews go smoothly.

## Table of Contents
- [Ways to Contribute](#ways-to-contribute)
- [Project Setup](#project-setup)
- [Branching & Workflow](#branching--workflow)
- [Commit Messages](#commit-messages)
- [Coding Standards](#coding-standards)
- [Testing](#testing)
- [Pull Requests](#pull-requests)
- [Security](#security)
- [License](#license)

## Ways to Contribute
- Fix bugs or improve error handling
- Add features (e.g., real translation providers, output to PDF)
- Improve documentation (README, examples, troubleshooting)
- Write or expand unit tests

## Project Setup
Requirements:
- .NET 10 SDK
- JetBrains Rider (or your preferred IDE)

Build & run:
```bash
dotnet build
dotnet run --project PDFTranslator.Cli -- -i "sample.pdf" -o "output.txt" -t "en" --provider dummy
```
```bash
dotnet test
```