# UOFiddler

## About

UOFiddler based on Ultima SDK it's a tool to view and alter almost every UO 2D client file. Source code is released under the Beerware license.

We have dedicated channel on POL Discord: https://discord.gg/4JbC8hA

## Windows requirements

Starting from version 4.30.0:

- Requires .NET Desktop Runtime 11.0.x (or SDK) installed to run the application.
- You can download .NET 11.0 at: <https://dotnet.microsoft.com/en-us/download/dotnet/11.0>
- Minimum supported Windows version is Windows 10.

Versions between 4.20.0 and 4.29.0:

- Requires .NET Desktop Runtime 10.0.x (or SDK) installed to run the application.
- You can download .NET 10.0 at: <https://dotnet.microsoft.com/en-us/download/dotnet/10.0>
- Minimum supported Windows version is Windows 10.

Versions between 4.11.0 and 4.19.4:

- Requires .NET Desktop Runtime 8.0.x (or SDK) installed to run the application.
- You can download .NET 8.0 at: <https://dotnet.microsoft.com/en-us/download/dotnet/8.0>
- Minimum supported Windows version is Windows 10.

Versions between 4.10.0 and 4.10.9

- Requires .NET Desktop Runtime 7.0.x (or SDK) installed to run the application.
- You can download .NET 7.0 at: <https://dotnet.microsoft.com/en-us/download/dotnet/7.0>
- Minimum supported Windows version is Windows 10.

Older versions, 4.9.28 and lower use .Net Framework 4.8

## Building

For the Windows application, you'll need Visual Studio 2026 v18.11 or newer, .NET 11.0 SDK and .NET desktop development workload.

## Experimental macOS support

The `UoFiddler.CrossPlatform` Avalonia application runs natively on macOS using the shared Ultima SDK.
This is an initial, experimental port: **it does not yet provide all Windows features or plugin
compatibility**. The Windows application remains available through the existing solution.

### Current scope

| Feature | macOS support |
| --- | --- |
| Items, Land, Gumps, Textures | Browse, filter by ID/name where available, zoom, export PNG, replace an existing entry from PNG/BMP, and save edited files to a new folder |
| Lights | Browse, preview and export PNG; editing is not implemented |
| Client file formats | MUL and UOP art/gumps, MUL textures/lights; art and gump saves preserve the source container format |
| Remaining screens | Not ported yet, including maps, animations, multis, sounds, hues, fonts and metadata editors |
| Plugins | The seven bundled plugins and existing Windows Forms plugin DLLs are not supported by the macOS application yet |

Imports use the client's 16-bit color format. Land images must be 44×44 pixels; textures must be
64×64 or 128×128. Adding/removing entries, bulk import and undo/redo are not implemented yet.
Saving creates a new output folder containing only the changed stores, not a complete client backup;
the original client files are not overwritten. Ultima Online client data is not included.

### Run from source

Install the .NET 11 SDK for your Mac's architecture. The macOS application does not require the
Windows Desktop Runtime, Visual Studio, Wine or a Windows VM.

```sh
dotnet build UoFiddler.CrossPlatform.slnx -c Release
dotnet run --project UoFiddler.CrossPlatform -c Release -- "/path/to/Ultima Online"
```

You can omit the client directory argument and choose a folder with **Open client…**.

### Build a macOS application bundle

```sh
scripts/publish-macos.sh osx-arm64  # Apple Silicon
scripts/publish-macos.sh osx-x64    # Intel
```

The self-contained bundle, including the .NET runtime, is written to
`artifacts/macos/<runtime>/UOFiddler.app`. It is ad-hoc signed for local development, not Developer ID
signed or notarized for public distribution. Move an existing output bundle aside before rebuilding.

Apple Silicon has been tested locally. Intel bundles have been cross-published but have not been
validated on an Intel Mac. Local validation includes 531 SDK tests, 9 port tests and sampled
save/reopen checks against a classic MUL client; this does not establish full client or feature parity.
See the [macOS port guide](docs/macos-port.md) for test commands, validation details and the complete
22-tab / 7-plugin compatibility tracker.

## Reporting bugs and issues

Please report any bugs or issues here: [issues](https://github.com/polserver/UOFiddler/issues).
