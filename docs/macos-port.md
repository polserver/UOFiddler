# Native macOS port

## Status and scope

This is an experimental native Avalonia front end on the existing, portable Ultima SDK.
The target is functional parity with the Windows application, including its bundled plugins.
That target has **not** been reached. Do not advertise this branch as full macOS support or
submit a release claiming parity based on the initial image editor.

The Windows solution and plugin API remain unchanged. `UoFiddler.CrossPlatform.slnx` is a separate
solution that does not reference Windows Forms, GDI+, the Windows registry or `Ultima.Windows`.
No Wine or Windows VM is needed for the new application.

## Build and run

Install the [.NET 11 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/11.0) for your Mac's architecture.
Use the native `arm64` SDK on Apple Silicon.

```sh
dotnet build UoFiddler.CrossPlatform.slnx -c Release
dotnet test --project Ultima.Tests -c Release --no-build
dotnet test --project UoFiddler.CrossPlatform.Tests -c Release --no-build
dotnet run --project Ultima.Samples.Console -c Release --no-build -- --selftest
dotnet run --project UoFiddler.CrossPlatform -c Release -- "/path/to/client"
```

The optional argument is a local client data directory. Without it, use **Open client…** and
the native folder picker. Client files are not included. Filename lookup uses the SDK's existing
case-insensitive directory matching, including on case-sensitive volumes.

## Current editing workflow

Choose Items, Land, Gumps, Textures or Lights, filter the list by decimal/hex ID, and select an
entry. Preview zoom uses nearest-neighbor sampling. **Export PNG…** writes the unscaled image.
**Replace from image…** replaces an existing entry in memory from PNG or BMP. It does not add
entries, delete entries, provide undo or support bulk import yet.

Imports use the client's 16-bit ARGB1555 format: colors are quantized to 5 bits per channel and
alpha is thresholded at 128. Land must be 44×44; textures must be 64×64 or 128×128. Lights are
view/export only because their brightness-map encoding needs its own editor.

**Save changes to copy…** asks for a parent directory and creates a uniquely named child.
Only stores changed since the previous successful save are written; this is **not a complete
client installation backup**. Items and Land share the same art files. Art and gumps preserve
the source MUL/UOP container format. Texture output uses MUL. Source files are never written.
After saving, the session still points at the original client and retains its in-memory edits.
Keep each output folder when saving different stores in successive operations.

An unsuccessful save keeps the dirty state; any partially written folder has a `.partial`
suffix. Loading can be cancelled; a save must finish before closing. Switching clients or
closing with unsaved edits asks whether to discard them.

## Feature parity tracker

“Partial” means only the workflow described above is implemented. SDK support alone does not
count as a ported UI. Each pending screen needs parity checks against its Windows counterpart.

| Windows tab | macOS status | Remaining work |
| --- | --- | --- |
| Items | Partial | Thumbnail grid, add/remove, bulk operations, hues, animation, clipboard, context commands |
| Land Tiles | Partial | Thumbnail grid, add/remove, texture navigation, batch tools |
| Gumps | Partial | Thumbnail grid, hue tools, add/remove, bulk operations |
| Textures | Partial | Thumbnail grid, add/remove, bulk operations |
| Light | Partial | Brightness editing, import and save |
| Multis | Pending | Component viewer, import/export, editing, UOP sidecars |
| Animations | Pending | Playback, directions/actions, frame editing/import/export |
| Sounds | Pending | Native playback, waveform, import/export and save |
| Hues | Pending | Palette editor, import/export, previews |
| Fonts | Pending | ASCII/Unicode rendering and editing |
| Cliloc | Pending | Language selection, table editing, import/export |
| Map | Pending | Viewport, overlays, edits, copy/diff/save, progress/cancellation |
| Speech | Pending | Table editing, import/export |
| Skills | Pending | Table editing, import/export |
| AnimData | Pending | Frame sequence editor and save |
| MultiMap | Pending | RLE/facet rendering and export |
| Dress | Pending | Paperdoll, equipment and hue handling |
| TileData | Pending | Metadata editor, flags, batch tools, CSV |
| RadarColor | Pending | Color editor and save |
| Skill Groups | Pending | Group editor and save |
| Verdata | Pending | Patch inspection/editing |
| Tile Groups | Pending | Group configuration and UI |

Profiles, per-file path overrides, settings migration, keyboard shortcuts, docking, logging,
update checking, undo/redo, thumbnail caching and external tools also require explicit porting.

## Plugin compatibility

The existing `PluginBase` exposes Windows Forms `ToolStripDropDownButton` and `TabControl`.
Existing compiled plugin DLLs cannot be loaded into the native macOS UI as-is. Full support
requires a shared host-neutral contract and platform-specific UI adapters (or migrated UI).
Third-party plugins will need recompilation/migration; binary compatibility is not promised.

| Bundled plugin | macOS status | Required work |
| --- | --- | --- |
| Compare | Pending | Reuse comparison operations, port result UI |
| MapPreview | Pending | Port viewport, controls and rendering adapter |
| MassImport | Pending | Port selection, progress and import UI |
| MultiEditor | Pending | Port component editor and rendering |
| UopPacker | Pending | Reuse converter, port packing UI and sidecar handling |
| SendItem | Pending / platform integration decision | Windows client process/window interaction needs an explicit macOS client integration |
| ExamplePlugin | Pending | Demonstrate the agreed portable plugin contract |

Before changing the public plugin contract, agree the design with upstream maintainers. Preserve
the Windows API while introducing reusable domain operations and portable host services.

## Packaging and distribution

```sh
scripts/publish-macos.sh osx-arm64
scripts/publish-macos.sh osx-x64
open artifacts/macos/osx-arm64/UOFiddler.app
```

The script uses `DOTNET_ROOT/dotnet` if set, otherwise `dotnet` on `PATH`. It refuses to replace
an existing output bundle; move the old bundle aside before rebuilding. Bundles include the .NET
runtime and native libraries. They are ad-hoc signed for local development, not Developer ID
signed or notarized. Public distribution still needs the maintainer's Apple signing/notarization
process. Intel cross-publishing is not evidence that the app was tested on an Intel Mac.

`.github/workflows/macos.yml` builds the portable solution, runs the SDK and port tests plus
the Skia smoke test, and publishes bundles for both architectures. It does not launch the UI
or use proprietary client data.

## Acceptance before a parity PR

### Local evidence for this increment

On an Apple Silicon Mac with .NET SDK 11.0.101:

- The portable solution built with zero warnings/errors.
- All 531 existing SDK tests and 9 portable editing tests passed; the Skia console selftest passed.
- A classic MUL client yielded 13,017 items, 2,288 land tiles, 2,600 gumps, 1,870 textures and
  55 lights. All 19,830 images decoded; 50 sampled PNG exports decoded successfully.
- Forty sampled imports across Items, Land, Gumps and Textures survived save/reopen pixel
  comparisons. Digests of all nine input art/gump/texture/light/tiledata files remained unchanged.
- The native `.app` launched, opened the client through the macOS folder picker, and displayed
  item and land previews. Apple Silicon and Intel bundles were published and their ad-hoc
  signatures verified. The Intel bundle was not run on an Intel Mac.

Synthetic tests cover both MUL and UOP art, UOP gump edits and untouched entries, multiple save
outputs, transparent PNGs, invalid dimensions/IDs, cancellation, mixed-case filenames and save
failure recovery. This evidence does not validate unported tabs/plugins, all possible client
variants, or Windows UI regression behavior. The newly added GitHub workflow has not yet run.

### Remaining acceptance work

- All 22 tabs and 7 plugins have an agreed, tested native equivalent; platform-specific exclusions
  must be explicit rather than silent no-ops.
- Representative classic MUL and modern UOP clients load, edit, save and reopen without data loss.
- Original-file checks and untouched-entry comparisons pass; maps and multis retain sidecars.
- Windows builds/tests remain green, and native UI workflows pass on Apple Silicon and Intel.
- Native dialogs, keyboard navigation, accessibility, HiDPI, closing/cancellation, large datasets
  and repeated profile switches are exercised.
- Packaging, signing, notarization and minimum supported macOS versions are validated.

This branch is suitable for reviewing the first porting increment, not for asserting that the
full application or its plugins work flawlessly on macOS.
