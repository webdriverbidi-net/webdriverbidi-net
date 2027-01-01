# WebDriverBiDi.NET Documentation

This directory contains the documentation source for WebDriverBiDi.NET, built using [DocFX](https://dotnet.github.io/docfx/).

## Structure

```
docs/
├── index.md                # Documentation home page
├── winston.md              # Project mascot page
├── toc.yml                 # Main table of contents
├── docfx.json              # DocFX configuration
├── articles/               # Conceptual documentation
│   ├── getting-started.md
│   ├── coding-agents.md
│   ├── browser-setup.md
│   ├── first-application.md
│   ├── core-concepts.md
│   ├── quick-reference.md
│   ├── protocol-reference.md
│   ├── common-pitfalls.md
│   ├── architecture.md
│   ├── events-observables.md
│   ├── remote-values.md
│   ├── modules/            # Module-specific guides
│   │   ├── browser.md
│   │   ├── browsing-context.md
│   │   ├── script.md
│   │   ├── network.md
│   │   ├── input.md
│   │   ├── log.md
│   │   ├── session.md
│   │   ├── storage.md
│   │   ├── emulation.md
│   │   ├── permissions.md
│   │   ├── bluetooth.md
│   │   ├── webextension.md
│   │   ├── speculation.md
│   │   ├── user-agent-client-hints.md
│   │   ├── digital-credentials.md
│   │   ├── vendor-extensions.md
│   │   └── additional-modules.md
│   ├── examples/           # Example tutorials
│   │   ├── common-scenarios.md
│   │   ├── form-submission.md
│   │   ├── network-interception.md
│   │   ├── console-monitoring.md
│   │   └── preload-scripts.md
│   ├── advanced/           # Advanced use case guides
│   │   ├── analyzers.md
│   │   ├── observability.md
│   │   ├── webdriverbidi-logging.md
│   │   ├── webdriverbidi-extensions.md
│   │   ├── api-design.md
│   │   ├── error-handling.md
│   │   ├── performance.md
│   │   ├── connection-management.md
│   │   ├── custom-modules.md
│   │   └── aot-compatibility.md
│   └── toc.yml             # Articles table of contents
├── specs/                  # Design documents and specifications for maintainers (not published)
├── api/                    # API reference
│   └── index.md            # API reference home
├── code/                   # Compilable snippets included in articles (see code/README.md)
│   ├── README.md
│   ├── DocsReadmeSamples.cs
│   ├── IndexSamples.cs
│   ├── PackageReadmeSamples.cs
│   ├── QuickReferenceRowSamples.cs
│   ├── QuickReferenceSamples.cs
│   ├── WebDriverBiDi.DocSnippets.csproj
│   ├── advanced/
│   ├── api/
│   ├── api-design/
│   ├── architecture/
│   ├── common-pitfalls/
│   ├── core-concepts/
│   ├── error-handling/
│   ├── events-observables/
│   ├── examples/
│   ├── modules/
│   ├── remote-values/
│   ├── script/
│   └── skill/
├── images/                 # Mascot image and favicon
├── templates/              # Custom DocFX template
├── tools/                  # validate-doc-regions.sh and generate-llms.cs (both run by CI on doc changes)
└── _site/                  # Generated documentation (gitignored)
```

## Building the Documentation

### Prerequisites

Install DocFX:

```bash
dotnet tool install -g docfx
```

### Build

From the repository root:

```bash
dotnet build src/WebDriverBiDi/WebDriverBiDi.csproj --configuration Release
dotnet build src/WebDriverBiDi.Logging/WebDriverBiDi.Logging.csproj --configuration Release
dotnet build src/WebDriverBiDi.Extensions/WebDriverBiDi.Extensions.csproj --configuration Release
dotnet build src/WebDriverBiDi.Chromium/WebDriverBiDi.Chromium.csproj --configuration Release
dotnet build src/WebDriverBiDi.Firefox/WebDriverBiDi.Firefox.csproj --configuration Release
dotnet build docs/code/WebDriverBiDi.DocSnippets.csproj
docfx metadata docs/docfx.json
docfx build docs/docfx.json
dotnet run docs/tools/generate-llms.cs -- docs https://webdriverbidi-net.github.io/webdriverbidi-net/
```

These steps:
1. Build the library and the logging, extensions, Chromium, and Firefox packages in Release (`docfx metadata` reads the API surface from their `bin/Release/netstandard2.0` builds; the snippets project builds only their `net11.0` flavour, so without these steps those namespaces are missing from the generated API reference)
2. Compile the documentation code samples in `docs/code/` (every `[!code-csharp]` region must compile)
3. Extract API documentation from XML comments (`docfx metadata`)
4. Process markdown files and generate the complete documentation site in `docs/_site/` (`docfx build`)
5. Write `llms.txt` and `llms-full.txt` into `docs/_site/` (`docs/tools/generate-llms.cs`): an index of the articles for language models, and every article in one Markdown file with its code samples expanded. They are published with the site, at its root.

### Serve Locally

To preview the documentation (also from the repository root):

```bash
docfx serve docs/_site
```

Then open your browser to `http://localhost:8080`.

### Build and Serve in One Step

From the repository root:

```bash
docfx docs/docfx.json --serve
```

## Writing Documentation

### Markdown Files

- Use standard Markdown syntax
- Fenced code blocks should specify their language (for example, ` ```bash ` or ` ```xml `); C# examples do not go inline — see [Code Examples](#code-examples) below
- Use relative links for cross-references
- Include practical examples

### Code Examples

Do not paste code into markdown. Put it in a `.cs` file under `docs/code/` inside a `#region Name` /
`#endregion` block and reference it with `[!code-csharp[Title](code/File.cs#Name)]`, so that it compiles
with the `WebDriverBiDi.DocSnippets` project and `docs/tools/validate-doc-regions.sh` (run in CI) can check
that every reference points at an existing region. See [code/README.md](code/README.md). For example:

[!code-csharp[Complete Runnable Example](code/DocsReadmeSamples.cs#CompleteRunnableExample)]

The exception is a fragment that could never compile on its own: a list of member names, a signature
sketch, a declaration quoted from the library, or code written deliberately to trip an analyzer. Such a
fragment may stay in the markdown, but the line directly above its fence must carry a marker naming the
reason, `<!-- inline-csharp: why this cannot be a compiled region -->`, so the exception is a deliberate
choice rather than an oversight. `validate-doc-regions.sh` fails on any unmarked C# fence, including one that is indented or inside a blockquote.

Two places cannot use a region reference at all, and have rules of their own.

The READMEs packed into the NuGet packages (`src/*/README.md`) are rendered by nuget.org, which knows nothing of DocFX, so their samples are written out in full. Each fence names the region it mirrors on the line above it,
`<!-- readme-csharp: docs/code/PackageReadmeSamples.cs#RegionName -->` (the path is relative to the
repository root, because a package's reader has only the README). `validate-doc-regions.sh` then compares
the fence with that region, ignoring indentation and line breaks, and checks that every `using` directive
the fence shows is one the region's file declares. A fence that could not compile carries the
`inline-csharp` marker instead. The agent skill files under `skills/` are read as plain files too, and follow
the same rule.

The quick reference states its code in table cells, which DocFX cannot fill from a region. Every row's
code is therefore duplicated in `docs/code/QuickReferenceRowSamples.cs`, and the script requires the row
to appear there verbatim, whitespace aside. Add the row and its counterpart together; a row whose code is
a sketch rather than a statement opts out with `<!-- not-compiled: reason -->` in the same cell.

### Cross-References

Link to other documentation:

```markdown
See [Core Concepts](core-concepts.md) for more information.
See the [API Reference](../api/index.md) for complete details.
```

### API Documentation

API documentation is generated from XML comments in the source code. To improve API docs:

1. Edit the XML comments in `src/WebDriverBiDi/**/*.cs`
2. Rebuild the project
3. Rebuild documentation

## Documentation Guidelines

### Style

- **Be concise**: Get to the point quickly
- **Be practical**: Include working examples
- **Be complete**: Cover common scenarios
- **Be accurate**: Test all code examples

### Structure

- Start with overview/context
- Provide examples early
- Include troubleshooting sections
- Link to related topics

### Code Examples

- Live in `docs/code/` as compiled `#region` snippets, referenced from markdown (see above)
- Must compile against the current library; a region may be a method body fragment, in which case the prose should say what the reader must add (usings, variables)
- Handle errors appropriately
- Show output/results when helpful

### Screenshots

If adding screenshots:

1. Place in `docs/images/`
2. Reference with relative path: `![Description](images/screenshot.png)`
3. Keep file sizes reasonable

## Contributing

To contribute to documentation:

1. Edit markdown files in `docs/articles/`
2. Test locally with `docfx serve`
3. Submit a pull request

For API documentation changes:

1. Edit XML comments in source files
2. Verify with IntelliSense
3. Rebuild documentation to test

## Configuration

### docfx.json

Key configuration sections:

- **metadata**: API documentation extraction settings
- **build.content**: Files to include in build
- **build.template**: Visual theme (currently `default` + `modern` + the custom `templates/webdriverbidi` overrides)

### Customization

To customize the appearance:

1. Edit the existing custom template in `templates/webdriverbidi/` (it is already referenced from `docfx.json`)
2. Add a further template directory to the `template` array in `docfx.json` if you need a separate one
3. See [DocFX templating docs](https://dotnet.github.io/docfx/docs/template.html)

## Publishing

Documentation is published automatically. Pushing a release tag (`vX.Y.Z`) runs `.github/workflows/release.yml`,
whose `build-docs` job builds the site exactly as described above and whose `deploy-docs` job publishes it to
GitHub Pages with `actions/deploy-pages`. The `_site/` directory is gitignored and must not be committed; merges
to `main` between releases do not change the published site.

To publish changes to the documentation alone, run the Release workflow by hand (Actions, Release, Run workflow)
on `main`: it validates, builds, and publishes the site from that commit, without tests or packages, so do it only
while `main` describes the released API.

## Troubleshooting

### "Command not found: docfx"

Install DocFX globally:
```bash
dotnet tool install -g docfx
```

### "File not found" errors

Ensure all referenced files exist and paths are correct. Check:
- Link targets exist
- Paths use forward slashes
- No typos in filenames

### API documentation not generating

1. Ensure project builds successfully
2. Check XML documentation is enabled in `.csproj`
3. Verify `docfx.json` metadata section is correct

### Changes not appearing

From the repository root:

1. Clear the `docs/_site` folder: `rm -rf docs/_site`
2. Rebuild: `docfx build docs/docfx.json`
3. Hard refresh in browser (Ctrl+F5)

## Resources

- [DocFX Documentation](https://dotnet.github.io/docfx/)
- [Markdown Guide](https://www.markdownguide.org/)
- [DocFX Template Documentation](https://dotnet.github.io/docfx/tutorial/intro_template.html)

## Questions?

For questions about the documentation:

- Open an issue: https://github.com/webdriverbidi-net/webdriverbidi-net/issues
- Tag with `documentation` label
