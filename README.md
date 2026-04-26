# pweb-lab5

go2web is a C# command line tool for basic web access from terminal:

- request a URL and print a readable response
- search a term and print top results
- optionally open one of those results directly from CLI

The project intentionally avoids HttpClient/WebRequest and performs HTTP/HTTPS manually over TCP sockets.

## Project version

- Language: C#
- Target framework: .NET 9 (net9.0)
- Runtime support tested on: Windows

## Required CLI

- go2web -u <URL>
- go2web -s <search-term>
- go2web -h

## Extended CLI

- go2web -s <search-term> --open <n>

This opens the nth search result and prints its readable response body.

## Features implemented

### Core requirements

- Manual HTTP and HTTPS requests using TcpClient and SslStream
- Human-readable output by removing HTML tags and formatting text
- Top 10 search results for a query
- Help command and argument validation

### Extra features

- Redirect handling (301, 302, 303, 307, 308)
- File-based cache with 5-minute TTL
- Content negotiation through Accept header (JSON and HTML)
- JSON pretty-print formatting

## Repository layout

- go2web/Program.cs: CLI entry point and command routing
- go2web/RawHttpClient.cs: low-level HTTP/HTTPS client, redirect logic, cache
- go2web/SearchService.cs: search request and result parsing
- go2web/ContentFormatter.cs: response formatting for HTML, JSON, and text
- go2web.cmd: Windows wrapper to run go2web as a command
- enable-go2web.ps1: one-time script to enable command usage in shell

## Build

From repository root:

dotnet build .\go2web\go2web.csproj

## Run options

### Option 1: dotnet run (dev mode)

dotnet run --project .\go2web\go2web.csproj -- -h
dotnet run --project .\go2web\go2web.csproj -- -u https://example.com
dotnet run --project .\go2web\go2web.csproj -- -s "c# documentation"
dotnet run --project .\go2web\go2web.csproj -- -s "c# documentation" --open 1

### Option 2: executable path

.\go2web\bin\Debug\net9.0\go2web.exe -h

### Option 3: go2web command shortcut

Run once:

.\enable-go2web.ps1

Then use:

go2web -h
go2web -u https://example.com
go2web -s "c# documentation"

If command is not recognized in an older terminal, open a new terminal window.



## Submission checklist

- Create a feature branch and open a PR (do not push directly to main)
- Keep multiple clean commits (avoid one giant commit)
- Add a demo GIF to repository (recommended: docs/go2web-demo.gif)
- Present the project in class

## Demo GIF

Add GIF and embed here before final submission:

![go2web demo](docs/go2web-demo.gif)