# UOFiddler

## About

UOFiddler based on Ultima SDK it's a tool to view and alter almost every UO 2D client file. Source code is released under the Beerware license.

We have dedicated channel on POL Discord: https://discord.gg/4JbC8hA

## Requirements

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

You'll need Visual Studio 2026 v18.11 or newer, .NET 11.0 SDK and .NET desktop development workload.

### Experimental macOS port

The `UoFiddler.CrossPlatform` Avalonia application runs natively on macOS using the shared Ultima SDK.
It currently supports image browsing and an initial editing workflow; it is **not yet a replacement
for the Windows application**. The remaining screens and plugins are tracked in [the macOS port guide](docs/macos-port.md).

With the .NET 11 SDK installed:

```sh
dotnet run --project UoFiddler.CrossPlatform -- "/path/to/Ultima Online"
```

Run `scripts/publish-macos.sh` to create a self-contained `.app` for the current Mac, or pass
`osx-arm64` / `osx-x64` explicitly. The bundle is written to `artifacts/macos/<runtime>/UOFiddler.app`.

## Reporting bugs and issues

Please report any bugs or issues here: [issues](https://github.com/polserver/UOFiddler/issues).
