using SkiaSharp;
using Ultima;
using Ultima.Imaging;
using Ultima.Skia;
using Ultima.TileData;
using Ultima.Uop;

namespace UoFiddler.CrossPlatform.Assets;

/// <summary>
/// A single client's image editing session. The caller serializes access to the SDK stores.
/// Edits stay in memory; saving always creates a new output directory.
/// </summary>
public sealed class AssetSession : IDisposable
{
    private readonly UltimaClient _client;
    private readonly HashSet<AssetKind> _changed = [];

    public AssetSession(string directory)
    {
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"Client folder does not exist: {directory}");
        }

        RootDirectory = Path.GetFullPath(directory);
        ClientFiles files = ClientFiles.FromDirectory(RootDirectory);
        if (!new[] { "art.mul", "artlegacymul.uop", "gumpart.mul", "gumpartlegacymul.uop", "texmaps.mul", "light.mul" }
                .Any(name => files.GetFilePath(name) != null))
        {
            throw new InvalidDataException("This folder contains no supported art, gump, texture or light files.");
        }

        _client = new UltimaClient(files, new ClientOptions { CacheCapacityArt = 512, CacheCapacityGumps = 128 });
    }

    public string RootDirectory { get; }
    public bool HasChanges => _changed.Count != 0;

    public IReadOnlyList<AssetEntry> List(AssetKind kind, CancellationToken cancellationToken = default)
    {
        int count = kind switch
        {
            AssetKind.Items => _client.Art.GetMaxItemId() + 1,
            AssetKind.Land => 0x4000,
            AssetKind.Gumps => _client.Gumps.GetCount(),
            AssetKind.Textures => Math.Min(0x4000, _client.Textures.GetIdxLength()),
            AssetKind.Lights => _client.Light.GetCount(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        ItemData[]? items = kind == AssetKind.Items ? _client.TileData.ItemTable : null;
        LandData[]? land = kind == AssetKind.Land ? _client.TileData.LandTable : null;
        var entries = new List<AssetEntry>();
        for (int id = 0; id < count; ++id)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool exists = kind switch
            {
                AssetKind.Items => _client.Art.IsValidStatic(id),
                AssetKind.Land => _client.Art.IsValidLand(id),
                AssetKind.Gumps => _client.Gumps.IsValidIndex(id),
                AssetKind.Textures => _client.Textures.TestTexture(id),
                AssetKind.Lights => _client.Light.TestLight(id),
                _ => false
            };
            if (exists)
            {
                string? name = items != null && id < items.Length ? items[id].Name
                    : land != null && id < land.Length ? land[id].Name : null;
                entries.Add(new AssetEntry(id, string.IsNullOrWhiteSpace(name) ? kind.ToString() : name));
            }
        }

        return entries;
    }

    public UoImage? Read(AssetKind kind, int id)
    {
        ValidateId(kind, id);
        return kind switch
        {
            AssetKind.Items => _client.Art.GetStatic(id),
            AssetKind.Land => _client.Art.GetLand(id),
            AssetKind.Gumps => _client.Gumps.GetGump(id),
            AssetKind.Textures => _client.Textures.GetTexture(id),
            AssetKind.Lights => _client.Light.GetLight(id),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }

    public void Import(AssetKind kind, int id, Stream input)
    {
        ValidateId(kind, id);
        using var managedInput = new SKManagedStream(input, disposeManagedStream: false);
        using SKBitmap bitmap = SKBitmap.Decode(managedInput) ?? throw new InvalidDataException("The image could not be decoded.");
        UoImage image = bitmap.ToUoImage(UoPixelFormat.Argb1555);
        switch (kind)
        {
            case AssetKind.Items: _client.Art.ReplaceStatic(id, image); break;
            case AssetKind.Land: _client.Art.ReplaceLand(id, image); break;
            case AssetKind.Gumps: _client.Gumps.ReplaceGump(id, image); break;
            case AssetKind.Textures: _client.Textures.Replace(id, image); break;
            // Light encoding is a brightness map, not a lossless 1555 round trip.
            case AssetKind.Lights: throw new NotSupportedException("Light import is not yet available in the macOS port.");
            default: throw new ArgumentOutOfRangeException(nameof(kind));
        }

        _changed.Add(kind);
    }

    public void Export(AssetKind kind, int id, Stream output)
    {
        UoImage image = Read(kind, id) ?? throw new InvalidDataException("This entry has no image.");
        using SKBitmap bitmap = image.ToSKBitmap();
        if (bitmap == null || !bitmap.Encode(output, SKEncodedImageFormat.Png, 100))
        {
            throw new IOException("PNG encoding failed.");
        }
    }

    /// <summary>
    /// Writes all changed stores into a uniquely named child of the selected parent. Original files
    /// and earlier exports are never overwritten, including when the parent is a symlink.
    /// Failed output is retained with a .partial suffix; edits remain dirty so the user can retry.
    /// </summary>
    public string SaveCopy(string parentDirectory)
    {
        if (!HasChanges)
        {
            throw new InvalidOperationException("There are no changes to save.");
        }

        string output = Path.Combine(Path.GetFullPath(parentDirectory), $"UOFiddler-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        string staging = output + ".partial";
        Directory.CreateDirectory(staging);
        if (_changed.Contains(AssetKind.Items) || _changed.Contains(AssetKind.Land))
        {
            SavePackable(FileType.ArtLegacyMul, staging, path => _client.Art.Save(path));
        }
        if (_changed.Contains(AssetKind.Gumps))
        {
            SavePackable(FileType.GumpartLegacyMul, staging, path => _client.Gumps.Save(path));
        }
        if (_changed.Contains(AssetKind.Textures))
        {
            _client.Textures.Save(staging);
        }

        Directory.Move(staging, output);
        _changed.Clear();
        return output;
    }

    private void SavePackable(FileType type, string directory, Action<string> save)
    {
        ContainerFormat format = ClientFileSaver.ClientUsesUop(_client, type) ? ContainerFormat.Uop : ContainerFormat.Mul;
        ClientFileSaver.Save(_client, type, directory, format, save);
    }

    private void ValidateId(AssetKind kind, int id)
    {
        int maximum = kind switch
        {
            AssetKind.Items => _client.Art.GetMaxItemId(),
            AssetKind.Land => 0x3FFF,
            AssetKind.Gumps => _client.Gumps.GetCount() - 1,
            AssetKind.Textures => Math.Min(0x4000, _client.Textures.GetIdxLength()) - 1,
            AssetKind.Lights => _client.Light.GetCount() - 1,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        if (id < 0 || id > maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(id), $"ID must be between 0 and 0x{maximum:X}.");
        }
    }

    public void Dispose() => _client.Dispose();
}
