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
using System.Threading.Tasks;
using UoFiddler.Forms;

namespace UoFiddler.Tests
{
    /// <summary>
    /// The About window only dresses its corpse in hues that run dark to light: unused and garbage entries are
    /// skipped.
    /// </summary>
    public class AboutHueTests
    {
        // A grey ramp: 32 steps from black towards white, brightness rising every step.
        private static ushort[] Ramp()
        {
            ushort[] colors = new ushort[32];
            for (int i = 0; i < colors.Length; i++)
            {
                int v = i;
                colors[i] = (ushort)((v << 10) | (v << 5) | v);
            }

            return colors;
        }

        [Test]
        public async Task A_gradient_is_usable()
        {
            await Assert.That(AboutBoxForm.IsUsableHue(Ramp())).IsTrue();
        }

        [Test]
        public async Task A_gradient_with_repeated_steps_is_usable()
        {
            ushort[] colors = Ramp();
            for (int i = 0; i < colors.Length; i += 2)
            {
                colors[i + 1] = colors[i];
            }

            await Assert.That(AboutBoxForm.IsUsableHue(colors)).IsTrue();
        }

        [Test]
        public async Task A_single_colour_is_not_usable()
        {
            ushort[] colors = new ushort[32];
            Array.Fill(colors, (ushort)0x1234);

            await Assert.That(AboutBoxForm.IsUsableHue(colors)).IsFalse();
            await Assert.That(AboutBoxForm.IsUsableHue(new ushort[32])).IsFalse();
        }

        [Test]
        public async Task Random_colours_are_not_usable()
        {
            ushort[] colors = Ramp();
            (colors[10], colors[20]) = (colors[20], colors[10]);

            await Assert.That(AboutBoxForm.IsUsableHue(colors)).IsFalse();
        }

        [Test]
        public async Task Too_few_colours_are_not_usable()
        {
            ushort[] colors = new ushort[32];
            for (int i = 0; i < colors.Length; i++)
            {
                int v = i / 5;
                colors[i] = (ushort)((v << 10) | (v << 5) | v);
            }

            await Assert.That(AboutBoxForm.IsUsableHue(colors)).IsFalse();
        }
    }
}
