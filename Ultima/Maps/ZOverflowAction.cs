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


namespace Ultima.Maps
{
    /// <summary>
    /// What to do with a tile an adjustment would push outside the z the files can hold.
    /// </summary>
    public enum ZOverflowAction
    {
        /// <summary>Refuse the run, before anything is written.</summary>
        Refuse,

        /// <summary>Hold the tile at the limit it ran past.</summary>
        Clamp
    }
}