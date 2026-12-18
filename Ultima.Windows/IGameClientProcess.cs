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

namespace Ultima.Windows
{
    /// <summary>
    /// The running Ultima Online game client: its window, the player's location read from its memory,
    /// and text sent to it.
    /// </summary>
    public interface IGameClientProcess
    {
        /// <summary>
        /// A stream over the client's process memory; null when the client is not running.
        /// </summary>
        ProcessStream ProcessStream { get; }

        /// <summary>
        /// The memory location <see cref="FindLocation"/> reads, set by <see cref="Calibrate()"/>.
        /// </summary>
        LocationPointer LocationPointer { get; set; }

        /// <summary>
        /// The client's window; <c>ClientWindowHandle.Invalid</c> when it is not running.
        /// </summary>
        ClientWindowHandle Handle { get; set; }

        /// <summary>
        /// Whether a client window is open.
        /// </summary>
        bool Running { get; }

        /// <summary>
        /// Whether the client found is Iris2.
        /// </summary>
        bool IsIris2 { get; set; }

        /// <summary>
        /// Whether the client found is ClassicUO or OrionUO (an SDL_app window).
        /// </summary>
        bool IsAlternativeClient { get; set; }

        /// <summary>
        /// Reads the player's location from the calibrated memory location.
        /// </summary>
        /// <returns>True if the location was read, false if not</returns>
        bool FindLocation(ref int x, ref int y, ref int z, ref int facet);

        /// <summary>
        /// Finds the memory location of the player's known position.
        /// </summary>
        void Calibrate(int x, int y, int z);

        /// <summary>
        /// Finds the player's location in memory with the built-in calibration patterns.
        /// </summary>
        void Calibrate();

        /// <summary>
        /// Finds the player's location in memory with <paramref name="info"/>.
        /// </summary>
        void Calibrate(CalibrationInfo[] info);

        /// <summary>
        /// Brings the client window to the foreground.
        /// </summary>
        /// <returns>True if the client is running, false if not.</returns>
        bool BringToTop();

        /// <summary>
        /// Sends <paramref name="text"/> to the client, followed by Enter.
        /// </summary>
        /// <returns>True if the client is running, false if not.</returns>
        bool SendText(string text);

        /// <summary>
        /// Sends a formatted text to the client, followed by Enter.
        /// </summary>
        /// <returns>True if the client is running, false if not.</returns>
        bool SendText(string format, params object[] args);
    }
}
