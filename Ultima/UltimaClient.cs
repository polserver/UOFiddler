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

namespace Ultima
{
    /// <summary>
    /// The parts of a client <see cref="UltimaClient.Reload"/> can re-read.
    /// </summary>
    public enum ClientData
    {
        Verdata,
        Art,
        TileData,
        Hues,
        AsciiFonts,
        UnicodeFonts,
        Animdata,
        Light,
        Skills,
        Sounds,
        Textures,
        Gumps,
        Animations,
        RadarColors,
        Maps,
        Multis,
        Speech,
        AnimationEdit
    }

    /// <summary>
    /// One client install: its file paths, options and everything read from it. Several can be
    /// open at once. The static SDK classes forward to <see cref="Default"/>.
    /// </summary>
    public sealed class UltimaClient : IDisposable
    {
        private static readonly Lock _defaultLock = new();
        private static UltimaClient _default;

        private readonly Lock _partsLock = new();
        private readonly List<IDisposable> _ownedParts = new();
        private bool _disposed;

        private VerdataPatches _verdata;

        private HueStore _hues;
        private RadarColorStore _radarColors;
        private ArtStore _art;
        private TileDataStore _tileData;

        public UltimaClient(ClientFiles files, ClientOptions options = null)
        {
            ArgumentNullException.ThrowIfNull(files);

            Files = files;
            Options = options ?? new ClientOptions();
        }

        /// <summary>
        /// The client the static SDK classes use. Created on first use from the registered client
        /// install (none off Windows), with relative paths, unless <see cref="SetDefault"/> ran first.
        /// </summary>
        public static UltimaClient Default
        {
            get
            {
                UltimaClient client = Volatile.Read(ref _default);
                if (client != null)
                {
                    return client;
                }

                lock (_defaultLock)
                {
                    _default ??= CreateDefault();
                    return _default;
                }
            }
        }

        /// <summary>
        /// Makes <paramref name="client"/> the one the static SDK classes use. The previous default
        /// is not disposed. Classes that already loaded keep their data until they are reloaded.
        /// </summary>
        public static void SetDefault(UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(client);

            lock (_defaultLock)
            {
                Volatile.Write(ref _default, client);
            }
        }

        private static UltimaClient CreateDefault()
        {
            ClientFiles files = new ClientFiles();
            files.LoadMulPath(DefaultInstallDirectory.Get());
            return new UltimaClient(files);
        }

        public ClientFiles Files { get; }

        public ClientOptions Options { get; }

        /// <summary>
        /// The verdata patches, read on first use.
        /// </summary>
        public VerdataPatches Verdata => GetOrCreate(ref _verdata, client => new VerdataPatches(client.Files));

        // Stores (Light, Textures, Skills, SkillGroups, Speech, Animdata, Sounds) begin
        private LightStore _light;

        public LightStore Light => GetOrCreate(ref _light, client => new LightStore(client));

        private TextureStore _textures;

        public TextureStore Textures => GetOrCreate(ref _textures, client => new TextureStore(client));

        private SkillStore _skills;

        public SkillStore Skills => GetOrCreate(ref _skills, client => new SkillStore(client));

        private SkillGroupStore _skillGroups;

        public SkillGroupStore SkillGroups => GetOrCreate(ref _skillGroups, client => new SkillGroupStore(client));

        private SpeechStore _speech;

        public SpeechStore Speech => GetOrCreate(ref _speech, client => new SpeechStore(client));

        private AnimdataStore _animdata;

        public AnimdataStore Animdata => GetOrCreate(ref _animdata, client => new AnimdataStore(client));

        private SoundStore _sounds;

        public SoundStore Sounds => GetOrCreate(ref _sounds, client => new SoundStore(client));
        // Stores end

        // Gump, font, multi and string stores begin
        private GumpStore _gumps;

        public GumpStore Gumps => GetOrCreate(ref _gumps, client => new GumpStore(client));

        private AsciiFontStore _asciiFonts;

        public AsciiFontStore AsciiFonts => GetOrCreate(ref _asciiFonts, client => new AsciiFontStore(client));

        private UnicodeFontStore _unicodeFonts;

        public UnicodeFontStore UnicodeFonts => GetOrCreate(ref _unicodeFonts, client => new UnicodeFontStore(client));

        private MultiMapStore _multiMaps;

        public MultiMapStore MultiMaps => GetOrCreate(ref _multiMaps, client => new MultiMapStore(client));

        private MultiStore _multis;

        public MultiStore Multis => GetOrCreate(ref _multis, client => new MultiStore(client));
        // Gump, font, multi and string stores end

        private MapStore _maps;

        /// <summary>
        /// The facets and the Use Map Diff setting. Facet files are opened on first read.
        /// </summary>
        public MapStore Maps => GetOrCreate(ref _maps, client => new MapStore(client));

        /// <summary>
        /// The hues, read on first use.
        /// </summary>
        public HueStore Hues => GetOrCreate(ref _hues, client => new HueStore(client));

        /// <summary>
        /// The radar colors, read on first use.
        /// </summary>
        public RadarColorStore RadarColors => GetOrCreate(ref _radarColors, client => new RadarColorStore(client));

        /// <summary>
        /// The art index, read on first use, with its read cache and unsaved edits.
        /// </summary>
        public ArtStore Art => GetOrCreate(ref _art, client => new ArtStore(client));

        /// <summary>
        /// The tile data, read on first use in the layout this client's <see cref="Art"/> selects.
        /// </summary>
        public TileDataStore TileData => GetOrCreate(ref _tileData, client => new TileDataStore(client));

        // Animation stores (BodyConverter, BodyTable, MobTypes, Animations, AnimationEdit) begin
        private BodyConverterStore _bodyConverter;

        /// <summary>
        /// The bodyconv.def tables, read on first use.
        /// </summary>
        public BodyConverterStore BodyConverter => GetOrCreate(ref _bodyConverter, client => new BodyConverterStore(client));

        private BodyTableStore _bodyTable;

        /// <summary>
        /// The body.def entries, read on first use.
        /// </summary>
        public BodyTableStore BodyTable => GetOrCreate(ref _bodyTable, client => new BodyTableStore(client));

        private MobTypeStore _mobTypes;

        /// <summary>
        /// The mobtypes.txt entries, read on first use.
        /// </summary>
        public MobTypeStore MobTypes => GetOrCreate(ref _mobTypes, client => new MobTypeStore(client));

        private AnimationStore _animations;

        /// <summary>
        /// The mobile animations, indexes read on first use, with their decode cache.
        /// </summary>
        public AnimationStore Animations => GetOrCreate(ref _animations, client => new AnimationStore(client));

        private AnimationEditStore _animationEdit;

        /// <summary>
        /// The editable anim files, indexes read on first use, with their unsaved edits.
        /// </summary>
        public AnimationEditStore AnimationEdit => GetOrCreate(ref _animationEdit, client => new AnimationEditStore(client));
        // Animation stores end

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
        /// Creates a part of this client on first use. A part that is <see cref="IDisposable"/> is
        /// disposed with the client.
        /// </summary>
        private T GetOrCreate<T>(ref T field, Func<UltimaClient, T> create) where T : class
        {
            T part = Volatile.Read(ref field);
            if (part != null)
            {
                return part;
            }

            lock (_partsLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);

                if (field == null)
                {
                    part = create(this);
                    if (part is IDisposable disposable)
                    {
                        _ownedParts.Add(disposable);
                    }

                    Volatile.Write(ref field, part);
                }

                return field;
            }
        }

        /// <summary>
        /// Releases the file handles held by the parts created so far.
        /// </summary>
        public void Dispose()
        {
            lock (_partsLock)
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
