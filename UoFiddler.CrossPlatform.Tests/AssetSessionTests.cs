using SkiaSharp;
using Ultima.Imaging;
using Ultima.Skia;
using Ultima.Tests.Fixtures;
using Ultima.Uop;
using UoFiddler.CrossPlatform.Assets;

namespace UoFiddler.CrossPlatform.Tests;

public sealed class AssetSessionTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EditedArtSavesInOriginalContainerAndLeavesSourceUntouched(bool uop)
    {
        using var directory = new SyntheticDirectory();
        byte[] first = ArtFixture.EncodeStatic(5, 4, ArtFixture.StaticPixels(1));
        byte[] second = ArtFixture.EncodeStatic(5, 4, ArtFixture.StaticPixels(2));
        string source;
        if (uop)
        {
            source = "artLegacyMUL.uop";
            using var mulSource = new SyntheticDirectory();
            WriteArt(mulSource, new Dictionary<int, byte[]> { [0x4007] = first, [0x4008] = second });
            new LegacyMulFileConverter(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)
                .ToUop(mulSource.FilePath("art.mul"), mulSource.FilePath("artidx.mul"),
                    directory.FilePath(source), FileType.ArtLegacyMul, 0);
        }
        else
        {
            source = "art.mul";
            WriteArt(directory, new Dictionary<int, byte[]> { [0x4007] = first, [0x4008] = second });
        }
        byte[] original = directory.Read(source);
        using var session = new AssetSession(directory.Path);
        ushort[] replacement = ArtFixture.StaticPixels(17);
        using var png = Png(UoImage.FromArgb1555(5, 4, replacement));
        session.Import(AssetKind.Items, 7, png);
        await Assert.That(png.CanRead).IsTrue();
        await Assert.That(session.HasChanges).IsTrue();
        string output = session.SaveCopy(directory.Output);
        await Assert.That(session.HasChanges).IsFalse();
        await Assert.That(directory.Read(source).SequenceEqual(original)).IsTrue();
        await Assert.That(Directory.Exists(output + ".partial")).IsFalse();
        await Assert.That(Directory.GetFiles(output).Any(path => path.EndsWith(uop ? ".uop" : ".mul", StringComparison.OrdinalIgnoreCase))).IsTrue();
        using var reopened = new AssetSession(output);
        await Assert.That(reopened.Read(AssetKind.Items, 7).Pixels16.SequenceEqual(replacement)).IsTrue();
        await Assert.That(reopened.Read(AssetKind.Items, 8).Pixels16.SequenceEqual(ArtFixture.StaticPixels(2))).IsTrue();
    }

    [Test]
    public async Task LandGumpAndTextureEditsSurviveOneSave()
    {
        using var directory = new SyntheticDirectory();
        WriteArt(directory, new Dictionary<int, byte[]> { [2] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)) });
        var (index, data) = GumpFixture.Build(16, (3, GumpFixture.Pixels6x3(1)));
        directory.Write("gumpidx.mul", index);
        directory.Write("gumpart.mul", data);
        MulFixture.Write(directory, "texidx.mul", "texmaps.mul", MulFixture.Sparse(16,
            (4, new MulEntry(TextureFixture.Payload(TextureFixture.Raw(64, 1))))));
        using var session = new AssetSession(directory.Path);
        ushort[] land = ArtFixture.LandPixels(ArtFixture.LandRaw(9));
        ushort[] gump = GumpFixture.Pixels6x3(9);
        ushort[] texture = TextureFixture.Decoded(TextureFixture.Raw(128, 9));
        using var landPng = Png(UoImage.FromArgb1555(44, 44, land));
        using var gumpPng = Png(UoImage.FromArgb1555(6, 3, gump));
        using var texturePng = Png(UoImage.FromArgb1555(128, 128, texture));
        session.Import(AssetKind.Land, 2, landPng);
        session.Import(AssetKind.Gumps, 3, gumpPng);
        session.Import(AssetKind.Textures, 4, texturePng);
        using var reopened = new AssetSession(session.SaveCopy(directory.Output));
        await Assert.That(reopened.Read(AssetKind.Land, 2).Pixels16.SequenceEqual(land)).IsTrue();
        await Assert.That(reopened.Read(AssetKind.Gumps, 3).Pixels16.SequenceEqual(gump)).IsTrue();
        await Assert.That(reopened.Read(AssetKind.Textures, 4).Pixels16.SequenceEqual(texture)).IsTrue();
    }

    [Test]
    public async Task WrongDimensionsDoNotMarkDirtyOrReplaceLand()
    {
        using var directory = new SyntheticDirectory();
        WriteArt(directory, new Dictionary<int, byte[]> { [2] = ArtFixture.EncodeLand(ArtFixture.LandRaw(1)) });
        using var session = new AssetSession(directory.Path);
        using var png = Png(UoImage.FromArgb1555(5, 4, ArtFixture.StaticPixels(3)));
        await Assert.That(() => session.Import(AssetKind.Land, 2, png)).Throws<ArgumentException>();
        await Assert.That(session.HasChanges).IsFalse();
        await Assert.That(session.Read(AssetKind.Land, 2).Pixels16.SequenceEqual(ArtFixture.LandPixels(ArtFixture.LandRaw(1)))).IsTrue();
    }

    [Test]
    public async Task FailedSaveKeepsEditsAndCanBeRetried()
    {
        using var directory = new SyntheticDirectory();
        WriteArt(directory, new Dictionary<int, byte[]> { [0x4007] = ArtFixture.EncodeStatic(5, 4, ArtFixture.StaticPixels(1)) });
        using var session = new AssetSession(directory.Path);
        using var png = Png(UoImage.FromArgb1555(5, 4, ArtFixture.StaticPixels(4)));
        session.Import(AssetKind.Items, 7, png);
        // A regular file cannot act as an output parent.
        await Assert.That(() => session.SaveCopy(directory.FilePath("art.mul"))).Throws<IOException>();
        await Assert.That(session.HasChanges).IsTrue();
        using var reopened = new AssetSession(session.SaveCopy(directory.Output));
        await Assert.That(reopened.Read(AssetKind.Items, 7).Pixels16.SequenceEqual(ArtFixture.StaticPixels(4))).IsTrue();
    }

    [Test]
    public async Task MixedCaseFilesAndTransparentPngWork()
    {
        using var directory = new SyntheticDirectory();
        WriteArt(directory, new Dictionary<int, byte[]> { [0x4007] = ArtFixture.EncodeStatic(5, 4, ArtFixture.StaticPixels(1)) });
        File.Move(directory.FilePath("art.mul"), directory.FilePath("ART-temp.mul"));
        File.Move(directory.FilePath("ART-temp.mul"), directory.FilePath("ART.MUL"));
        using var session = new AssetSession(directory.Path);
        var entries = session.List(AssetKind.Items);
        await Assert.That(entries.Select(entry => entry.Id).SequenceEqual(new[] { 7 })).IsTrue();
        using var output = new MemoryStream();
        session.Export(AssetKind.Items, 7, output);
        output.Position = 0;
        using SKBitmap decoded = SKBitmap.Decode(output);
        await Assert.That(decoded.Width).IsEqualTo(5);
        await Assert.That(decoded.GetPixel(0, 1).Alpha).IsEqualTo((byte)0);
        await Assert.That(decoded.ToUoImage(UoPixelFormat.Argb1555).Pixels16.SequenceEqual(ArtFixture.StaticPixels(1))).IsTrue();
    }

    [Test]
    public async Task CancelledScanAndInvalidIdsAreRejected()
    {
        using var directory = new SyntheticDirectory();
        WriteArt(directory, new Dictionary<int, byte[]> { [0x4007] = ArtFixture.EncodeStatic(5, 4, ArtFixture.StaticPixels(1)) });
        using var session = new AssetSession(directory.Path);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.That(() => session.List(AssetKind.Items, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(() => session.Read(AssetKind.Land, 0x4000)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => session.Read(AssetKind.Items, -1)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task GumpUopSavePreservesUntouchedEntriesAndPreviousOutputs()
    {
        using var directory = new SyntheticDirectory();
        using var mulSource = new SyntheticDirectory();
        var (index, data) = GumpFixture.Build(16, (3, GumpFixture.Pixels6x3(1)), (4, GumpFixture.Pixels6x3(2)));
        mulSource.Write("gumpidx.mul", index);
        mulSource.Write("gumpart.mul", data);
        new LegacyMulFileConverter(Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance)
            .ToUop(mulSource.FilePath("gumpart.mul"), mulSource.FilePath("gumpidx.mul"),
                directory.FilePath("gumpartLegacyMUL.uop"), FileType.GumpartLegacyMul, 0);
        using var session = new AssetSession(directory.Path);
        using var firstPng = Png(UoImage.FromArgb1555(6, 3, GumpFixture.Pixels6x3(3)));
        session.Import(AssetKind.Gumps, 3, firstPng);
        string firstOutput = session.SaveCopy(directory.Output);
        using var secondPng = Png(UoImage.FromArgb1555(6, 3, GumpFixture.Pixels6x3(4)));
        session.Import(AssetKind.Gumps, 3, secondPng);
        string secondOutput = session.SaveCopy(directory.Output);
        await Assert.That(firstOutput == secondOutput).IsFalse();
        using var firstSaved = new AssetSession(firstOutput);
        using var secondSaved = new AssetSession(secondOutput);
        await Assert.That(firstSaved.Read(AssetKind.Gumps, 3).Pixels16.SequenceEqual(GumpFixture.Pixels6x3(3))).IsTrue();
        await Assert.That(secondSaved.Read(AssetKind.Gumps, 3).Pixels16.SequenceEqual(GumpFixture.Pixels6x3(4))).IsTrue();
        await Assert.That(secondSaved.Read(AssetKind.Gumps, 4).Pixels16.SequenceEqual(GumpFixture.Pixels6x3(2))).IsTrue();
    }

    [Test]
    public async Task EmptyFolderIsRejected()
    {
        using var directory = new SyntheticDirectory();
        await Assert.That(() => new AssetSession(directory.Path)).Throws<InvalidDataException>();
    }

    private static void WriteArt(SyntheticDirectory directory, Dictionary<int, byte[]> entries)
    {
        var (index, data) = ArtFixture.Build(ArtFixture.ClassicSlots, entries);
        directory.Write("artidx.mul", index);
        directory.Write("art.mul", data);
    }

    private static MemoryStream Png(UoImage image)
    {
        using SKBitmap bitmap = image.ToSKBitmap();
        var stream = new MemoryStream();
        if (!bitmap.Encode(stream, SKEncodedImageFormat.Png, 100)) throw new IOException("Fixture PNG encoding failed.");
        stream.Position = 0;
        return stream;
    }
}
