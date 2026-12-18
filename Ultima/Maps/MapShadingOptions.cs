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

using System.Threading;

namespace Ultima.Maps
{
    /// <summary>
    /// The altitude-shading settings of one client's facets (<see cref="MapStore.Shading"/>). Every
    /// facet of the client reads them when it shades a block; a change drops the shaded blocks of all
    /// of them, including <see cref="MapStore.Custom"/> and maps made with <see cref="MapStore.CreateMap(int, int, int, int)"/>.
    /// The settings outlive <see cref="MapStore.Reload"/>.
    /// </summary>
    public sealed class MapShadingOptions
    {
        // Bumped by every change; a facet whose lit cache was built under an older value drops it.
        // Set on the UI thread and read by whichever thread renders, so both go through the lock.
        private readonly Lock _generationLock = new();
        private int _generation;

        private int _altitudeIntensity = 15;
        private AltitudeShadingPreset _shadingPreset = AltitudeShadingPreset.Normal;
        private AltitudeShadingSettings _customShadingSettings = AltitudeShadingSettings.GetPreset(AltitudeShadingPreset.Soft);

        /// <summary>
        /// Controls the intensity of altitude-based shading (1-20, lower = more contrast)
        /// Default is 15 for subtle effect
        /// </summary>
        public int AltitudeIntensity
        {
            get => _altitudeIntensity;
            set
            {
                if (_altitudeIntensity == value)
                {
                    return;
                }
                _altitudeIntensity = value;
                InvalidateAltitudeShadingCache();
            }
        }

        /// <summary>
        /// Current altitude shading preset
        /// </summary>
        public AltitudeShadingPreset ShadingPreset
        {
            get => _shadingPreset;
            set
            {
                if (_shadingPreset == value)
                {
                    return;
                }
                _shadingPreset = value;
                InvalidateAltitudeShadingCache();
            }
        }

        /// <summary>
        /// Custom altitude shading settings (used when ShadingPreset is Custom)
        /// </summary>
        public AltitudeShadingSettings CustomShadingSettings
        {
            get => _customShadingSettings;
            set
            {
                _customShadingSettings = value;
                InvalidateAltitudeShadingCache();
            }
        }

        /// <summary>
        /// Clears the cached altitude-shaded color blocks of every facet of this client. Call after
        /// changing a shading parameter in place (a <see cref="CustomShadingSettings"/> field) so the
        /// next paint re-shades.
        /// </summary>
        public void InvalidateAltitudeShadingCache()
        {
            lock (_generationLock)
            {
                ++_generation;
            }
        }

        /// <summary>
        /// The settings to shade with now: the preset's, or <see cref="CustomShadingSettings"/>.
        /// </summary>
        internal AltitudeShadingSettings Current => ShadingPreset == AltitudeShadingPreset.Custom
            ? CustomShadingSettings
            : AltitudeShadingSettings.GetPreset(ShadingPreset);

        internal int Generation
        {
            get
            {
                lock (_generationLock)
                {
                    return _generation;
                }
            }
        }
    }
}
