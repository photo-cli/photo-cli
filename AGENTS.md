# AGENTS.md

This file provides guidance to AI coding assistants working with code in this repository.

## Overview

photo-cli is a .NET 10 CLI tool that reads EXIF metadata from photos, reverse-geocodes GPS coordinates via Google Maps / OpenStreetMap / BigDataCloud / LocationIq, and organizes photos into structured folders with SQLite storage and CSV export. It also exposes an MCP server so LLMs can query archived photo metadata directly.

## Repository Layout

```
Directory.Build.props   — properties shared by every project (target framework, nullable, authors)
Directory.Packages.props — every NuGet package version (central package management)
src/
  PhotoCli/             — main executable and dotnet tool (PhotoCli.csproj)
    Models/             — CLI-only models: enums of the copy/info/address/list verbs, CSV DTOs, ExitCode
    Options/            — strongly-typed CLI argument classes per subcommand
      Validators/       — FluentValidation rules for each Options class
    Runners/            — one IConsoleRunner per subcommand
    Services/
      Contracts/        — interfaces of the CLI-only services (CSV report, folder organizing, console writer)
      Implementations/  — their implementations
    Skills/             — agent skill written by the `skill` verb (embedded resources)
    Utils/              — extensions, constants, path helpers, logging
    Program.cs          — entry point: CommandLine parser + DI setup
  PhotoCli.Archive/     — archive library (PhotoCli.Archive.csproj, namespaces PhotoCli.Archive.*), not packaged
    McpTools/           — MCP tools: ArchiveQueryMcpTools (read-only) and ArchiveLocalMcpTools (open_*, stdio only)
    Models/             — EF Core entities, ArchiveDbContext, migrations, ArchiveSchema, query results, Photo / ExifData, reverse geocode responses,
                          the enums of the archive options, ArchivePipelineResult
    Options/            — ToolOptions, ToolOptionsRaw, ArchiveDatabaseOptions, IArchivePipelineOptions, reverse geocode options, ApiKeyStore
    Services/           — DbService, PhotoImageService, ArchivePathResolver, ProcessLauncher, and the archive pipeline with its steps: ArchivePipeline,
                          photo collecting, EXIF parsing, hashing / copying / verifying (FileService), naming, grouping, reverse geocoding and its cache
    Utils/              — Constants, StaticOptions, GeoMath, SecretGenerator, AppSettingsLocation, AddArchiveReadServices / AddArchiveLocalServices /
                          AddArchiveWriteServices
tests/
  PhotoCli.Tests/       — the test project (PhotoCli.Tests.csproj), covering both src projects
    UnitTests/          — fast, fully mocked tests
    IntegrationTests/   — tests against real SQLite / file system
    EndToEndTests/      — full CLI invocation tests
    Fakes/              — fake implementations shared across test categories
    Utils/              — MockFileSystemHelper, MockHttpClient, etc.
```

## Commands

```bash
# Build
dotnet build --configuration Release

# Run all tests
dotnet test --configuration Release --no-build

# Run a single test class
dotnet test --configuration Release --no-build --filter "FullyQualifiedName~ArchiveRunnerUnitTests"

# Run a single test method
dotnet test --configuration Release --no-build --filter "FullyQualifiedName~ArchiveRunnerUnitTests.MethodName"

# Skip the tests calling the real reverse geocode services (they need the PHOTO_CLI_*_API_KEY environment variables)
dotnet test --configuration Release --no-build --filter "Category!=LiveApi"

# Run with coverage
dotnet test --configuration Release --no-build /p:CollectCoverage=true /p:CoverletOutputFormat=opencover
```

## Architecture

**Request flow:** CLI arguments → `Program.cs` (CommandLine parser + DI setup) → Runner → Services → file system / SQLite / HTTP

**Key layers:**

- **Runners** (`src/PhotoCli/Runners/`) — `ArchiveRunner`, `CopyRunner`, `InfoRunner`, `AddressRunner`, `ListRunner`, `SettingsRunner`, `SkillRunner`. Each implements `IConsoleRunner`.
- **Archive pipeline** (`src/PhotoCli.Archive/Services/Implementations/ArchivePipeline.cs`, `IArchivePipeline`) — everything the `archive` verb does to a folder of photos: collect, read EXIF, check, hash, reverse geocode, name, copy, verify, save photos and albums. `ArchiveRunner` only runs it and maps its `ArchivePipelineStatus` to an exit code (`ArchiveRunner.ExitCodeOf`; a test fails for a status without one). Applications that reference the library run the same pipeline (`AddArchiveWriteServices`), so a change to the archive step belongs there, with its options in `IArchivePipelineOptions`; it reports progress only through `IConsoleWriter`.
- **Options** (`src/PhotoCli/Options/`) — strongly-typed argument classes per subcommand; FluentValidation validators in `Options/Validators/`.
- **Services** — business logic behind interfaces. In `src/PhotoCli.Archive/Services/`, shared by the verbs and the pipeline: `IExifParserService` (MetadataExtractor library), `IReverseGeocodeFetcherService`, `IFileNamerService`, `IFileService`, `IDbService` (EF Core + SQLite). In `src/PhotoCli/Services/`, CLI only: `ICsvService`, `IExifOrganizerService`, `IFolderRenamerService`, `IConsoleWriter`'s console implementation.
- **Models** — EF Core entities (`PhotoEntity`, `AlbumEntity`), `ArchiveDbContext`, `ExifData` and the enums of naming, photo grouping and the archive options in `src/PhotoCli.Archive/Models/`; CSV DTOs, `ExitCode` and the enums of the copy/info/address/list verbs in `src/PhotoCli/Models/`.
- **McpTools** (`src/PhotoCli.Archive/McpTools/`) — thin wrappers around services; each public method maps to one MCP tool exposed to LLMs.

**PhotoCli.Archive** is not packaged: the CLI references it, and other applications that read a photo-cli archive, or add photos to one, reference it from a checkout of this repository (`ProjectReference`). Keep it free of CLI concerns (CommandLineParser, FluentValidation, CsvHelper); a change to its public types or the archive schema can break those applications. A new EF Core migration must also update `ArchiveSchema.LatestMigrationId` (a test checks it, another one fails when the model and the migrations differ).

**Package versions** live in `Directory.Packages.props` (central package management): add a `PackageVersion` there and reference the package without a version in the `.csproj`.

## Code Style

Rules are enforced via `.editorconfig` at the repo root:

- **Indentation:** tabs (displayed as 4 spaces)
- **Line endings:** LF (Unix)
- **Max line length:** 200 characters
- **Naming:** PascalCase for types and public members; camelCase for parameters and locals
- **Nullability:** nullable reference types enabled — annotate and handle `null` explicitly
- **Braces:** always use braces for control-flow blocks, even single-line

## Testing

Three test categories — keep them separate:

| Category | What it tests | Mocking strategy |
|---|---|---|
| `UnitTests` | Single class in isolation | Moq for all dependencies |
| `IntegrationTests` | Multiple layers together | Real SQLite (in-memory or temp file); `MockFileSystem` for I/O |
| `EndToEndTests` | Full CLI invocation | Real file system, real SQLite |

**Utilities available in `tests/PhotoCli.Tests/Utils/`:**
- `MockFileSystemHelper` — builds `MockFileSystem` instances with pre-populated photo files
- `MockHttpClient` — intercepts HTTP calls to reverse-geocode APIs
- `MockLoggerExtensions` — asserts on `ILogger` invocations
- `CsvFileHelper` — parses CSV output for assertions

Use **AwesomeAssertions** (the Apache 2.0 fork of FluentAssertions, same API) for all assertions. Use **Moq** for mocks. Test class names follow `<Subject>UnitTests` / `<Subject>IntegrationTests` / `<Subject>EndToEndTests`.

A test that calls a real reverse geocode service gets `[Trait(TestCategories.Category, TestCategories.LiveApi)]`. Pull request builds skip those tests (they have no API keys); pushes and releases run them.

## Key Patterns

### Adding a new subcommand

1. Create `src/PhotoCli/Options/FooOptions.cs` (inherit from base options if applicable)
2. Create `src/PhotoCli/Options/Validators/FooOptionsValidator.cs` (FluentValidation `AbstractValidator<FooOptions>`)
3. Create `src/PhotoCli/Runners/FooRunner.cs` implementing `IConsoleRunner`
4. Register options, validator, and runner in `Program.cs`
5. Add `tests/PhotoCli.Tests/UnitTests/FooRunnerUnitTests.cs`

### Adding a new service

1. Define the interface in `src/PhotoCli/Services/Contracts/IFooService.cs` (or `src/PhotoCli.Archive/Services/Contracts/` when it only works on the archive)
2. Implement in `src/PhotoCli/Services/Implementations/FooService.cs` (or the matching `PhotoCli.Archive` folder)
3. Register in `Program.cs` DI container
4. Inject via constructor — never instantiate services directly

### Adding an MCP tool

1. Add a public method to `src/PhotoCli.Archive/McpTools/ArchiveQueryMcpTools.cs` when it only reads the archive, or `ArchiveLocalMcpTools.cs` when it acts on the host machine (starts processes, writes files). Local tools are registered only on the stdio transport; never put them in the query class, which other applications expose over the network.
2. Decorate with the appropriate MCP tool attribute
3. Delegate to an existing runner or service — MCP tools are thin facades only
   Check arguments and bound results with `McpToolFormatting` (dates, coordinates, limits, list caps): the query tools are reachable by remote clients.
4. Add tests in `tests/PhotoCli.Tests/UnitTests/ArchiveQueryMcpToolsUnitTests.cs` or `ArchiveLocalMcpToolsUnitTests.cs`

## Do Not

- **Do not use `System.IO` directly.** Always use `System.IO.Abstractions` (`IFileSystem`) so tests can use `MockFileSystem`.
- **Do not skip FluentValidation.** Every `Options` class must have a corresponding validator; validate before the runner executes.
- **Do not inject concrete types.** Register and inject via interfaces so tests can substitute fakes or mocks.
- **Do not add logic to MCP tool methods.** They are facades; put business logic in services or runners.
- **Do not hardcode paths or API keys.** Use `IOptions<T>`, `appsettings.json`, or environment variables.
