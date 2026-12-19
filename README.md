# GalNet

GalNet is a .NET engine, visual editor, and cross-platform player foundation for visual novels and narrative games. It separates authoring content, runtime execution, presentation, and application hosting so each layer can evolve independently.

For the Chinese project overview, see [README.zh-CN.md](README.zh-CN.md).

## What GalNet Provides

### Visual story authoring

The Editor includes a node graph, Group editor, Entry parameter panels, asset management, variables, characters, localization tables, presentation presets, external debugging, and content packaging. Graphs express linear scenes, choices, and conditional routes. Groups organize reusable story segments.

![GalNet Editor node graph](docs/_assets/editor-node-graph.jpg)

### Runtime and presentation

The runtime supports dialogue, text cards, character sprites and variants, audio, video, scene targets, transitions, masks, weather particles, shader effects, variables, saves, dialogue history, and Gallery content. `GameTestCase` is both a runnable showcase and a regression content project for the built-in presentation library.

### Localization and debugging

Project text, resource names, and character content can be maintained in multilingual tables. The Headless CLI provides non-GUI inspection, querying, editing, compilation, and export. Host debugging covers save/build, runtime mapping, log forwarding, variable inspection, and content hot reload.

![GalNet localization table and runtime preview](docs/_assets/editor-localization-and-preview.jpg)

### Cross-platform player applications

The CrossPlatform Sample shares player pages and presentation state across desktop, Android, iOS, and Browser entry projects. The repository contains build integration for Windows x64, Linux x64, Android, iOS, macOS, and Browser. Windows and Linux have independent runtime evidence. Android has dual-ABI, NativeAOT, content payload, and 16 KB ELF alignment checks. macOS, iOS, and Browser still require platform-specific device, signing, or browser capability validation. See [Platform Support and Validation](docs/manual/sample/platform-support.md).

![GalNet Sample runtime](docs/_assets/player-showcase.jpg)

### Separate content and applications

Content can be checked and exported independently, then combined with a target application. The application supplies Entry execution and platform capabilities. Content packages do not carry a contract DLL identity manifest. This keeps story content, player UI, media backends, and release matrices independently maintainable.

The project is under active development. Public APIs, project formats, and editor workflows may change. Start with the [Quick Start](docs/quick-start/README.md) or browse the [documentation home](docs/README.md). Documentation describes the corresponding source revision.

## Requirements

- .NET SDK `10.0.401`, or a newer patch in the same `10.0.4xx` feature band, as specified by [`global.json`](global.json).
- Windows is the primary development and ordinary CI environment. Other platform prerequisites and validation scope are documented in [Platform Support and Validation](docs/manual/sample/platform-support.md).
- Native audio builds require the target platform toolchain. Mobile and Browser projects require their corresponding workloads. See [Requirements](docs/quick-start/requirements.md).

## Repository Map

```text
src/          Engine, Editor, Headless, and CrossPlatform Sample
test/         Tests and fixtures split by production boundary
Templates/    Standalone GameApp template
docs/         Quick starts, manuals, specifications, and glossary
features/     Feature requirements, designs, plans, and summaries
scripts/      Build, validation, release, maintenance, and documentation tools
GameTestCase/ Editable showcase story and smoke-test content
```

Use the [Editor manual](docs/manual/editor/README.md) for authoring, the [Sample manual](docs/manual/sample/README.md) for the default player, and the [extension manual](docs/manual/extensions/README.md) for custom hosts. Module boundaries and test responsibilities are documented in the [architecture specification](docs/spec/architecture/README.md).

## Build and Test

From the repository root:

```powershell
pwsh -NoProfile -File scripts/ci/Invoke-CI.ps1 -Stage BuildTest
```

This performs the configured locked restore, build, and serial test run. See [Build and Test](docs/manual/development/build-and-test.md) for formatting, coverage, and local CI details.

## Run the Samples

The following scripts build and run the repository `GameTestCase` by default:

```powershell
.\scripts\samples\run-headless-sample.ps1
.\scripts\samples\run-cross-platform-sample.ps1
```

The Headless sample runs in a terminal. The CrossPlatform Desktop entry opens a desktop window. Both scripts support `-Project`, `-BuildOutput`, and `-SkipBuild` for existing content.

## Development Workflow

Larger features and architectural changes use `features/F-YYYYMMDD-NN-short-slug/` for requirements, design, implementation phases, and verification summaries. Current implementation facts belong in `docs/spec/`, operational guidance belongs in `docs/manual/`, and feature directories retain history rather than replacing the current documentation. The Wiki is generated from `docs/` by the [documentation sync tool](docs/manual/development/documentation.md).

GalNet is released under the [MIT License](LICENSE).
