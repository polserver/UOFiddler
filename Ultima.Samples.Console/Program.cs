/***************************************************************************
 *
 * $Author: Turley
 *
 * "THE BEER-WARE LICENSE"
 * As long as you retain this notice you can do whatever you want with
 * this stuff. If we meet some day, and you think this stuff is worth it,
 * you can buy me a beer in return.
 *
 ***************************************************************************/

using System;
using System.Globalization;
using System.IO;
using SkiaSharp;
using Ultima.Imaging;
using Ultima.Skia;
using Ultima.TileData;

namespace Ultima.Samples
{
    /// <summary>
    /// Headless sample of the Ultima SDK with the Skia adapter:
    /// <c>&lt;clientDir&gt; art &lt;id&gt; &lt;out.png&gt;</c> exports a static (item) art image,
    /// <c>&lt;clientDir&gt; tiledata &lt;id&gt;</c> prints an item's tile data,
    /// <c>--selftest</c> exports art from a synthetic client and checks the PNG.
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            try
            {
                return Run(args);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("Error: " + ex.Message);
                return 1;
            }
#pragma warning disable CA1031 // Last resort: a sample reports any failure as one line, not a stack trace.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Console.Error.WriteLine($"Unexpected error ({ex.GetType().Name}): {ex.Message}");
                return 1;
            }
        }

        private static int Run(string[] args)
        {
            if (args.Length == 1 && args[0] == "--selftest")
            {
                return SelfTest.Run();
            }

            bool isArt = args.Length == 4 && args[1] == "art";
            bool isTileData = args.Length == 3 && args[1] == "tiledata";
            if ((isArt || isTileData) && !Directory.Exists(args[0]))
            {
                Console.Error.WriteLine($"Client folder '{args[0]}' does not exist.");
                return 1;
            }

            if (isArt && TryParseId(args[2], out int artId))
            {
                return ExportArt(args[0], artId, args[3]);
            }

            if (isTileData && TryParseId(args[2], out int itemId))
            {
                return PrintTileData(args[0], itemId);
            }

            Console.Error.WriteLine("Usage:");
            Console.Error.WriteLine("  Ultima.Samples.Console <clientDir> art <id> <out.png>");
            Console.Error.WriteLine("  Ultima.Samples.Console <clientDir> tiledata <id>");
            Console.Error.WriteLine("  Ultima.Samples.Console --selftest");
            Console.Error.WriteLine("Ids are decimal or 0x hex.");
            return 2;
        }

        /// <summary>Writes static art <paramref name="id"/> of the client in <paramref name="clientDir"/> as a PNG.</summary>
        public static int ExportArt(string clientDir, int id, string outPath)
        {
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(clientDir));
            UoImage image = client.Art.GetStatic(id);
            if (image == null)
            {
                Console.Error.WriteLine($"Art 0x{id:X4} does not exist.");
                return 1;
            }

            using SKBitmap bitmap = image.ToSKBitmap();
            if (bitmap == null)
            {
                Console.Error.WriteLine($"Art 0x{id:X4} is empty.");
                return 1;
            }

            using (FileStream stream = File.Create(outPath))
            {
                if (!bitmap.Encode(stream, SKEncodedImageFormat.Png, 100))
                {
                    Console.Error.WriteLine("PNG encoding failed.");
                    return 1;
                }
            }

            Console.WriteLine($"Art 0x{id:X4}: {image.Width}x{image.Height} -> {outPath}");
            return 0;
        }

        private static int PrintTileData(string clientDir, int id)
        {
            using UltimaClient client = new UltimaClient(ClientFiles.FromDirectory(clientDir));
            ItemData[] items = client.TileData.ItemTable;
            if (items == null || id < 0 || id >= items.Length)
            {
                Console.Error.WriteLine($"Item 0x{id:X4} is outside the tile data ({items?.Length ?? 0} items).");
                return 1;
            }

            ItemData item = items[id];
            Console.WriteLine($"Item 0x{id:X4}");
            Console.WriteLine($"  Name:   {item.Name}");
            Console.WriteLine($"  Flags:  {item.Flags}");
            Console.WriteLine($"  Height: {item.Height}");
            return 0;
        }

        private static bool TryParseId(string text, out int id)
        {
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return int.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
            }

            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
        }
    }
}
