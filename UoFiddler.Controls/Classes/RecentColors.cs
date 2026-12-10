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
using System.Drawing;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// The last colours picked, newest first, shown by every hue colour picker that is given this list. The Hues tab
    /// owns one for the hue editors it opens.
    /// </summary>
    public sealed class RecentColors
    {
        private const int _capacity = 12;

        private readonly List<Color> _colors = new List<Color>();

        /// <summary>Raised after <see cref="Add"/> changed the list.</summary>
        public event EventHandler Changed;

        public IReadOnlyList<Color> Colors => _colors;

        /// <summary>
        /// Puts <paramref name="color"/>, snapped to what a hue stores, at the front of the list.
        /// </summary>
        public void Add(Color color)
        {
            color = HueRamp.Snap(color);
            _colors.Remove(color);
            _colors.Insert(0, color);
            if (_colors.Count > _capacity)
            {
                _colors.RemoveAt(_colors.Count - 1);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
