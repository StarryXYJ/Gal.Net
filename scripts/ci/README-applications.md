# Desktop application publish matrix

`publish-applications.py` builds the real Editor, embedded CLI, and selected CrossPlatform players with the SDK range in `global.json` (Player by default): `10.0.401` or a later patch in the same feature band. It uses the separate `Desktop/<rid>` restore graph, locked restore followed by `publish --no-restore`, and the ordinary self-contained profile (no AOT, trimming, single file or R2R). The CrossPlatform host must carry the pinned SDL native payload and notices. Android has a separate Native AOT publish gate.

```sh
python scripts/ci/publish-applications.py --rid win-x64 --out output/game-raw --pak path/to/game.galpak
python scripts/release/cross-platform-release.py desktop --raw output/game-raw --out output/game-bundle --game-only
# Add --debug to enable game debugging, or --framework to omit the .NET runtime.
# For linux-x64, prepare the Linux media directory and pass --media to the packaging command.
```

Python 3.11+, a compatible SDK from `global.json`, CMake and a native C compiler are required. The default builds miniaudio on the matching native host. Windows can supply the library built by the existing project target:

```powershell
python scripts/ci/publish-applications.py --rid win-x64 --out output/application-publish --native-audio src/Infrastructure/GalNet.Media.Miniaudio/obj/native/win-x64/galnet_miniaudio.dll
```

For cross-host publishing, explicitly supply `--native-audio` for the target architecture. `--dotnet` selects an isolated SDK executable; `--repository` supports a clean checkout/snapshot. `--flavors` selects explicit modes for maintenance and release. A maintainer can explicitly use `--update-locks` when creating a new RID graph. CI never uses that option.

Use an empty output directory. Each SDK/native step has a separate log and exit code. `application-publish.json` records every published file/hash, native audio provenance and SDK version. Validation checks target PE/ELF/Mach-O headers, the self-contained runtime, the Editor's default Entry registration DLLs, and private SDL SHA256/notices. Game app DLLs remain ordinary publish files; their identity is not compared with exported content. CLI uses its root Core/Builtins; the Editor package supplies DefaultContracts for authoring.

CrossPlatform explicitly compiles debug/launch capabilities for its selected flavor. Player outputs reject optional debugging/protocol/Developer Tools dependencies; Developer outputs require them. Neither flavor distributes PDBs: external session debugging is protocol-based rather than source-level stepping. The report records flavor/capabilities; project contract DLLs are ordinary application files and are not compared across flavors.

`--pak` selects Player plus Bound and installs the verified package into the raw output; the `--game-only` packaging step includes it in the game archive. `--bind-game` is the CI preset that exports GameTestCase; Player is an intermediate whose contract DLLs supply Entry registrations to the exporter. No contract DLL or contract identity list is added to the game package. Add `--debug` to select Player plus BoundDeveloper, or use `--flavors` for explicit release modes. `--deployment FrameworkDependent` omits the .NET runtime, while application and native dependencies remain required.

On Windows x64, add `--live2d-demo` to build and export the same Haru demo used by CI:

```powershell
python scripts/ci/publish-applications.py --target win-x64 --output output/local-live2d --bind-game --live2d-demo --package-apphosts
python scripts/release/cross-platform-release.py desktop --raw output/local-live2d --output output/local-live2d-bundle --demo-only
```

The first command downloads the pinned Cubism Native SDK from Live2D, verifies its SHA-256 and reuses it on later runs. The SDK is stored in the Git-ignored `output/live2d-sdk/`. `python scripts/ci/live2d_demo.py` also imports Haru into the Git-ignored `GameTestCase/Assets/Live2D/Haru/` for normal authoring; it preserves and rejects conflicting existing files. The generated Core DLL is in `output/live2d-sdk/Live2DCubismCore.dll`. The release fixture adds its demo story to `output/local-live2d/game-source/GameTestCase`, and the exported `.galpak` is in `output/local-live2d/game-package/`. Output directories for publishing must be empty. Downloading and using the SDK and sample require the applicable [SDK](https://www.live2d.com/en/sdk/download/native/) and [sample model](https://www.live2d.com/en/learn/sample/model-terms/) terms. `--live2d-sdk path/to/CubismSdkForNative-5-r.1.zip` can instead use an existing, hash-verified archive.

`--flavors Developer Player Bound --bind-game` additionally exports GameTestCase using the actual Player contract closure and compiles a Bound host with the inspected project identity. Developer enables debugging and external launch arguments; Player disables debugging but permits external content; Bound disables both and rejects another project's content. `GalNetPlayerMode` is shared with NuGet consumers; see the [release manual](../../docs/manual/publishing/engine-release.md). `--deployment FrameworkDependent` produces the runtime-dependent variants and rejects an accidentally copied CoreCLR; the default remains SelfContained. `--package-apphosts` also creates SDK apphosts targeting `lib/` for final packaging.

The publisher produces raw SDK outputs; the CI desktop demo uses the release packaging code with `--demo-only` to assemble Editor and Bound archives. These are compile/deployment gates, not runtime acceptance: actual GUI/device/media runtime and minimum OS acceptance have separate checks; .app construction/signing remains outside this workflow. The report explicitly records those runtime gaps. Content export reads the selected DLLs to obtain Entry registrations; composition and release packaging do not compare contract identities.

BoundDeveloper enables debugging and launch arguments, but the runtime still checks that loaded content has the bound project ID. It is a build mode, not a new public release artifact. Android preview remains bound and non-debug; mobile debugging is not yet validated. Its script accepts `-Pak path/to/game.galpak`, or exports GameTestCase when omitted; the Android contract DLLs are used only as the exporter's Entry registration source.

The `Application portability` workflow watches presentation/host/backend/shared/Editor/CrossPlatform changes, `Templates/GameApp` shared app source and the build configuration. It publishes a self-contained Editor and bound GameTestCase demo archive on each Windows x64 and Ubuntu x64 runner, then separately publishes the Android ARM64 GameTestCase APK with Native AOT and basic VLC using the same helper and NDK version as Release. The desktop Player publish is an intermediate contract source and is not uploaded. Linux demo archives contain the private media closure. A Windows job also creates temporary `0.0.0-dev.1` NuGet packages and compiles/runs out-of-repository consumers, including the optional debugging package. All jobs are preview compile/deployment gates, not runtime acceptance; Android uses CI/debug signing and is not a store-ready artifact. Local Windows, Linux and device evidence is recorded in the cross-platform feature.

The formal Release workflow builds self-contained Editor archives and Native AOT GameTestCase demos with the basic VLC profile for Windows and Linux, plus a bound non-debug Native AOT Android ARM64 APK. `publish-aot-demo.py` prepares the demo content without modifying the authoring project; `cross-platform-release.py` checks the demo evidence and seals all five application assets before Push can publish. The desktop demos use Player mode. Android APKs use CI signing and are test builds.
