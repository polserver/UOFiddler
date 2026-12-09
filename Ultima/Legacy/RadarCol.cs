using System;

namespace Ultima
{
    /// <summary>
    /// The radar colors of <see cref="UltimaClient.Default"/>. See <see cref="RadarColorStore"/>.
    /// </summary>
    [Obsolete("Use UltimaClient.RadarColors (IRadarColorStore) of the client you work with.")]
    public sealed class RadarCol
    {
        public static ushort[] Colors => UltimaClient.Default.RadarColors.Colors;

        public static ushort GetItemColor(int index)
        {
            return UltimaClient.Default.RadarColors.GetItemColor(index);
        }

        public static ushort GetLandColor(int index)
        {
            return UltimaClient.Default.RadarColors.GetLandColor(index);
        }

        public static void SetItemColor(int index, ushort value)
        {
            UltimaClient.Default.RadarColors.SetItemColor(index, value);
        }

        public static void SetLandColor(int index, ushort value)
        {
            UltimaClient.Default.RadarColors.SetLandColor(index, value);
        }

        public static void Initialize()
        {
            UltimaClient.Default.RadarColors.Initialize();
        }

        public static void Save(string fileName)
        {
            UltimaClient.Default.RadarColors.Save(fileName);
        }

        public static void ExportToCSV(string fileName)
        {
            UltimaClient.Default.RadarColors.ExportToCSV(fileName);
        }

        public static void ImportFromCSV(string fileName)
        {
            UltimaClient.Default.RadarColors.ImportFromCSV(fileName);
        }
    }
}
