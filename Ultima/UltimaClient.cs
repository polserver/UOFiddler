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
using System.Collections.Generic;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Ultima.Animations;
using Ultima.Art;
using Ultima.Fonts;
using Ultima.Gumps;
using Ultima.Hues;
using Ultima.IO;
using Ultima.Maps;
using Ultima.Multis;
using Ultima.Skills;
using Ultima.Sounds;
using Ultima.Text;
using Ultima.Textures;
using Ultima.TileData;

namespace Ultima
{
    /// <summary>
    /// One client install: its file paths, options and everything read from it. Several can be
    /// open at once.
    /// </summary>
    public sealed class UltimaClient : IDisposable
    {
        // Guards part creation and Dispose; reentrant, since a part's constructor may read a sibling.
        private readonly Lock _lock = new();
        // The disposable parts in creation order, disposed in reverse.
        private readonly List<IDisposable> _ownedParts = new();
        private bool _disposed;

        // Each part gets exactly what it reads. A sibling a part reads while it is created is passed as
        // the instance; one it reads only later is passed as a delegate, so it is still created on first use.
        private readonly LazyPart<VerdataPatches> _verdata = new(c => new VerdataPatches(c.Files));
        private readonly LazyPart<LightStore> _light = new(c => new LightStore(c.Files, () => c.Verdata, c.Options));
        private readonly LazyPart<TextureStore> _textures = new(c => new TextureStore(c.Files, () => c.Verdata, c.Options));
        private readonly LazyPart<SkillStore> _skills = new(c => new SkillStore(c.Files, () => c.Verdata));
        private readonly LazyPart<SkillGroupStore> _skillGroups = new(c => new SkillGroupStore(c.Files));
        private readonly LazyPart<SpeechStore> _speech = new(c => new SpeechStore(c.Files));
        private readonly LazyPart<AnimdataStore> _animdata = new(c => new AnimdataStore(c.Files));
        private readonly LazyPart<SoundStore> _sounds = new(c => new SoundStore(c.Files, () => c.Verdata, c.Options));
        private readonly LazyPart<GumpStore> _gumps = new(c => new GumpStore(c.Files, () => c.Verdata, c.Options));
        private readonly LazyPart<AsciiFontStore> _asciiFonts = new(c => new AsciiFontStore(c.Files));
        private readonly LazyPart<UnicodeFontStore> _unicodeFonts = new(c => new UnicodeFontStore(c.Files));
        private readonly LazyPart<MultiMapStore> _multiMaps = new(c => new MultiMapStore(c.Files));
        private readonly LazyPart<MultiStore> _multis = new(c =>
            new MultiStore(c.Files, () => c.Verdata, c.Options, () => c.Art, () => c.TileData));
        private readonly LazyPart<MapStore> _maps = new(c =>
            new MapStore(c.Files, () => c.Art, () => c.TileData, () => c.Hues, () => c.RadarColors, c.Options));
        private readonly LazyPart<HueStore> _hues = new(c => new HueStore(c.Files));
        private readonly LazyPart<RadarColorStore> _radarColors = new(c => new RadarColorStore(c.Files));
        private readonly LazyPart<ArtStore> _art = new(c => new ArtStore(c.Files, () => c.Verdata, c.Options));
        // Tile data reads the art index while it loads, so art is created first.
        private readonly LazyPart<TileDataStore> _tileData = new(c => new TileDataStore(c.Files, c.Art));
        private readonly LazyPart<BodyConverterStore> _bodyConverter = new(c => new BodyConverterStore(c.Files));
        private readonly LazyPart<BodyTableStore> _bodyTable = new(c => new BodyTableStore(c.Files));
        private readonly LazyPart<MobTypeStore> _mobTypes = new(c => new MobTypeStore(c.Files));
        // The animation store reads mobtypes.txt while it loads, so the mob types are created first.
        private readonly LazyPart<AnimationStore> _animations = new(c => new AnimationStore(c.Files, () => c.Verdata,
            c.Options, c.MobTypes, () => c.Hues, () => c.BodyConverter, () => c.BodyTable));
        private readonly LazyPart<AnimationEditStore> _animationEdit = new(c =>
            new AnimationEditStore(c.Files, () => c.Verdata, () => c.Animations));

        /// <summary>
        /// A client of <paramref name="files"/>. Without <paramref name="loggerFactory"/> nothing is logged.
        /// </summary>
        public UltimaClient(ClientFiles files, ClientOptions options = null, ILoggerFactory loggerFactory = null)
        {
            ArgumentNullException.ThrowIfNull(files);

            Files = files;
            Options = options ?? new ClientOptions();
            LoggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        }

        public ClientFiles Files { get; }

        public ClientOptions Options { get; }

        /// <summary>
        /// Creates the loggers of the SDK code that works on this client.
        /// </summary>
        public ILoggerFactory LoggerFactory { get; }

        /// <summary>
        /// The verdata patches, read on first use.
        /// </summary>
        public VerdataPatches Verdata => _verdata.Get(this);

        public LightStore Light => _light.Get(this);

        public TextureStore Textures => _textures.Get(this);

        public SkillStore Skills => _skills.Get(this);

        public SkillGroupStore SkillGroups => _skillGroups.Get(this);

        public SpeechStore Speech => _speech.Get(this);

        public AnimdataStore Animdata => _animdata.Get(this);

        public SoundStore Sounds => _sounds.Get(this);

        public GumpStore Gumps => _gumps.Get(this);

        public AsciiFontStore AsciiFonts => _asciiFonts.Get(this);

        public UnicodeFontStore UnicodeFonts => _unicodeFonts.Get(this);

        public MultiMapStore MultiMaps => _multiMaps.Get(this);

        public MultiStore Multis => _multis.Get(this);

        /// <summary>
        /// The facets and the Use Map Diff setting. Facet files are opened on first read.
        /// </summary>
        public MapStore Maps => _maps.Get(this);

        /// <summary>
        /// The hues, read on first use.
        /// </summary>
        public HueStore Hues => _hues.Get(this);

        /// <summary>
        /// The radar colors, read on first use.
        /// </summary>
        public RadarColorStore RadarColors => _radarColors.Get(this);

        /// <summary>
        /// The art index, read on first use, with its read cache and unsaved edits.
        /// </summary>
        public ArtStore Art => _art.Get(this);

        /// <summary>
        /// The tile data, read on first use in the layout this client's <see cref="Art"/> selects.
        /// </summary>
        public TileDataStore TileData => _tileData.Get(this);

        /// <summary>
        /// The bodyconv.def tables, read on first use.
        /// </summary>
        public BodyConverterStore BodyConverter => _bodyConverter.Get(this);

        /// <summary>
        /// The body.def entries, read on first use.
        /// </summary>
        public BodyTableStore BodyTable => _bodyTable.Get(this);

        /// <summary>
        /// The mobtypes.txt entries, read on first use.
        /// </summary>
        public MobTypeStore MobTypes => _mobTypes.Get(this);

        /// <summary>
        /// The mobile animations, indexes read on first use, with their decode cache.
        /// </summary>
        public AnimationStore Animations => _animations.Get(this);

        /// <summary>
        /// The editable anim files, indexes read on first use, with their unsaved edits.
        /// </summary>
        public AnimationEditStore AnimationEdit => _animationEdit.Get(this);

        /// <summary>
        /// Reloads the requested parts from disk, each once, in the one order that works (art before
        /// tile data, since the art index selects the tile data layout) whatever the order of
        /// <paramref name="parts"/>. A part that was not created yet is created and loaded.
        /// <see cref="ClientData.Art"/> and <see cref="ClientData.TileData"/> are one step: asking for
        /// either reloads both. <paramref name="onStep"/> runs before each step; the combined art step
        /// reports <see cref="ClientData.Art"/>.
        /// </summary>
        public void Reload(IEnumerable<ClientData> parts, Action<ClientData> onStep = null)
        {
            ArgumentNullException.ThrowIfNull(parts);

            HashSet<ClientData> wanted = new HashSet<ClientData>(parts);
            if (wanted.Contains(ClientData.TileData))
            {
                wanted.Add(ClientData.Art);
            }

            foreach (ClientData part in ReloadOrder)
            {
                if (!wanted.Contains(part))
                {
                    continue;
                }

                onStep?.Invoke(part);

                switch (part)
                {
                    case ClientData.Verdata:
                        Verdata.Reload();
                        break;
                    case ClientData.Art:
                        Art.Reload();
                        TileData.Initialize();
                        break;
                    case ClientData.Hues:
                        Hues.Initialize();
                        break;
                    case ClientData.AsciiFonts:
                        AsciiFonts.Initialize();
                        break;
                    case ClientData.UnicodeFonts:
                        UnicodeFonts.Initialize();
                        break;
                    case ClientData.Animdata:
                        Animdata.Initialize();
                        break;
                    case ClientData.Light:
                        Light.Reload();
                        break;
                    case ClientData.Skills:
                        Skills.Reload();
                        break;
                    case ClientData.Sounds:
                        Sounds.Initialize();
                        break;
                    case ClientData.Textures:
                        Textures.Reload();
                        break;
                    case ClientData.Gumps:
                        Gumps.Reload();
                        break;
                    case ClientData.Animations:
                        Animations.Reload();
                        break;
                    case ClientData.RadarColors:
                        RadarColors.Initialize();
                        break;
                    case ClientData.Maps:
                        Maps.CheckForNewMapSize();
                        Maps.Reload();
                        break;
                    case ClientData.Multis:
                        Multis.Reload();
                        break;
                    case ClientData.Speech:
                        Speech.Initialize();
                        break;
                    case ClientData.AnimationEdit:
                        AnimationEdit.Reload();
                        break;
                }
            }
        }

        private static readonly ClientData[] ReloadOrder =
        {
            ClientData.Verdata,
            ClientData.Art,
            ClientData.Hues,
            ClientData.AsciiFonts,
            ClientData.UnicodeFonts,
            ClientData.Animdata,
            ClientData.Light,
            ClientData.Skills,
            ClientData.Sounds,
            ClientData.Textures,
            ClientData.Gumps,
            ClientData.Animations,
            ClientData.RadarColors,
            ClientData.Maps,
            ClientData.Multis,
            ClientData.Speech,
            ClientData.AnimationEdit
        };

        /// <summary>
        /// A part of a client, created on first use under the client's lock, so two threads always get
        /// the same instance. A creation that throws leaves nothing behind and is tried again on the
        /// next use (a file may appear after <see cref="ClientFiles.Repoint"/>). A part that is
        /// <see cref="IDisposable"/> is disposed with the client. After the client is disposed, a part
        /// created before is still returned; one not created yet throws
        /// <see cref="ObjectDisposedException"/>.
        /// </summary>
        private sealed class LazyPart<T> where T : class
        {
            private readonly Func<UltimaClient, T> _create;
            private T _value;

            public LazyPart(Func<UltimaClient, T> create)
            {
                _create = create;
            }

            public T Get(UltimaClient owner)
            {
                // Only ever written under the lock with a fully built part; a reference store is a
                // release in the .NET memory model, so an unlocked read sees null or the whole part.
                T value = _value;
                if (value != null)
                {
                    return value;
                }

                lock (owner._lock)
                {
                    if (_value != null)
                    {
                        return _value;
                    }

                    ObjectDisposedException.ThrowIf(owner._disposed, owner);

                    T created = _create(owner);
                    if (created is IDisposable disposable)
                    {
                        owner._ownedParts.Add(disposable);
                    }

                    _value = created;
                    return created;
                }
            }
        }

        /// <summary>
        /// Releases the file handles held by the parts created so far.
        /// </summary>
        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;

                for (int i = _ownedParts.Count - 1; i >= 0; --i)
                {
                    _ownedParts[i].Dispose();
                }

                _ownedParts.Clear();
            }
        }
    }
}
