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
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace UoFiddler.Controls.Classes
{
    /// <summary>
    /// Margins the canvas reduction of the animation editor's GIF imports cuts off each side.
    /// </summary>
    public readonly record struct CanvasMargins(int Top, int Bottom, int Left, int Right);

    /// <summary>
    /// The canvas reduction of the animation editor's GIF imports (all directions, CV5 and KR styles): finds the
    /// background margins shared by a group of frames of one GIF and crops the frames to them.
    /// </summary>
    /// <remarks>
    /// The scan reproduces the original per-pixel loop exactly, including its steps of 10 lines, its back-off
    /// one line at a time after overshooting into content, and a quirk of the restart: the line it restarts on is
    /// read from the frame that was active when content was found, in place of the group's first frame. Only the
    /// pixel source changed: one 32bpp ARGB snapshot per frame instead of GetPixel on the GIF.
    /// </remarks>
    public static class AnimationCanvasTrim
    {
        /// <summary>
        /// Crops frames [<paramref name="start"/>, <paramref name="end"/>) of <paramref name="frames"/>, which all
        /// hold the same multi-frame image, to the margins of the group. Each slot is replaced by a new 32bpp ARGB
        /// bitmap the caller owns; the image itself is not disposed. Frame 0's size bounds two of the margins, as
        /// it did originally, even when its slot was already cropped by an earlier group.
        /// </summary>
        public static void CropFrames(Bitmap[] frames, FrameDimension dimension, int start, int end, int[] background)
        {
            ArgumentNullException.ThrowIfNull(frames);

            if (start >= end)
            {
                return;
            }

            Bitmap image = frames[start];
            int[][] pixels = ReadFrames(image, dimension, start, end);
            CanvasMargins margins = Compute(pixels, start, end, image.Width, image.Height, frames[0].Width, frames[0].Height, background);

            for (int index = start; index < end; index++)
            {
                Rectangle rect = new Rectangle(margins.Left, margins.Top, frames[index].Width - margins.Left - margins.Right,
                    frames[index].Height - margins.Top - margins.Bottom);
                frames[index].SelectActiveFrame(dimension, index);
                frames[index] = frames[index].Clone(rect, PixelFormat.Format32bppArgb);
            }
        }

        /// <summary>
        /// Reads frames [<paramref name="start"/>, <paramref name="end"/>) of <paramref name="image"/> as 32bpp ARGB,
        /// one array of width * height pixels per frame, at its frame index; entries below <paramref name="start"/>
        /// stay null. Leaves the last frame read active.
        /// </summary>
        public static int[][] ReadFrames(Bitmap image, FrameDimension dimension, int start, int end)
        {
            ArgumentNullException.ThrowIfNull(image);

            int[][] frames = new int[end][];
            for (int index = start; index < end; index++)
            {
                image.SelectActiveFrame(dimension, index);
                frames[index] = ReadPixels(image);
            }

            return frames;
        }

        /// <summary>
        /// The active frame of <paramref name="image"/> as 32bpp ARGB, row by row.
        /// </summary>
        public static int[] ReadPixels(Bitmap image)
        {
            ArgumentNullException.ThrowIfNull(image);

            int width = image.Width;
            int height = image.Height;
            int[] pixels = new int[width * height];
            BitmapData bd = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < height; ++y)
                {
                    Marshal.Copy(bd.Scan0 + (y * bd.Stride), pixels, y * width, width);
                }
            }
            finally
            {
                image.UnlockBits(bd);
            }

            return pixels;
        }

        /// <summary>
        /// The margins of frames [<paramref name="start"/>, <paramref name="end"/>): a pixel is background when it
        /// is fully transparent or one of the <paramref name="background"/> ARGB colours.
        /// </summary>
        /// <param name="frames">Pixels of each frame at its frame index, <paramref name="width"/> * <paramref name="height"/> each.</param>
        /// <param name="start">First frame of the group.</param>
        /// <param name="end">End of the group, exclusive.</param>
        /// <param name="width">Width of the frames.</param>
        /// <param name="height">Height of the frames.</param>
        /// <param name="firstWidth">Width of the bitmap in slot 0, which bounds the 10-column steps of the left margin.</param>
        /// <param name="firstHeight">Height of the bitmap in slot 0, which bounds the 10-line steps of the top margin.</param>
        /// <param name="background">ARGB colours counted as background.</param>
        public static CanvasMargins Compute(IReadOnlyList<int[]> frames, int start, int end, int width, int height,
            int firstWidth, int firstHeight, int[] background)
        {
            ArgumentNullException.ThrowIfNull(frames);
            ArgumentNullException.ThrowIfNull(background);

            int top = 0;
            int bottom = 0;
            int left = 0;
            int right = 0;

            int regressT = -1;
            int regressB = -1;
            int regressL = -1;
            int regressR = -1;

            bool breakOk = false;

            // The frame GetPixel read from: a restart resets the frame index but not the active frame.
            int[] active = null;

            // Top
            for (int yf = 0; yf < height; yf++)
            {
                for (int frameIdx = start; frameIdx < end; frameIdx++)
                {
                    active = frames[frameIdx];
                    for (int xf = 0; xf < width; xf++)
                    {
                        bool clear = IsBackground(active[(yf * width) + xf], background);
                        if (!clear)
                        {
                            if (yf != 0)
                            {
                                regressT++;
                                yf--;
                                xf = -1;
                                frameIdx = start;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (clear && xf == width - 1 && frameIdx == end - 1 && regressT == -1 && yf < firstHeight - 9)
                        {
                            top += 10;
                        }

                        if (clear && xf == width - 1 && frameIdx == end - 1 && regressT == -1 && yf >= firstHeight - 9)
                        {
                            top++;
                        }

                        if (clear && xf == width - 1 && frameIdx == end - 1 && regressT != -1)
                        {
                            top -= regressT;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf < height - 9)
                {
                    yf += 9;
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Bottom
            for (int yf = height - 1; yf > 0; yf--)
            {
                for (int frameIdx = start; frameIdx < end; frameIdx++)
                {
                    active = frames[frameIdx];
                    for (int xf = 0; xf < width; xf++)
                    {
                        bool clear = IsBackground(active[(yf * width) + xf], background);
                        if (!clear)
                        {
                            if (yf != height - 1)
                            {
                                regressB++;
                                yf++;
                                xf = -1;
                                frameIdx = start;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (clear && xf == width - 1 && frameIdx == end - 1 && regressB == -1 && yf > 9)
                        {
                            bottom += 10;
                        }

                        if (clear && xf == width - 1 && frameIdx == end - 1 && regressB == -1 && yf <= 9)
                        {
                            bottom++;
                        }

                        if (clear && xf == width - 1 && frameIdx == end - 1 && regressB != -1)
                        {
                            bottom -= regressB;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (yf > 9)
                {
                    yf -= 9;
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Left
            for (int xf = 0; xf < width; xf++)
            {
                for (int frameIdx = start; frameIdx < end; frameIdx++)
                {
                    active = frames[frameIdx];
                    for (int yf = 0; yf < height; yf++)
                    {
                        bool clear = IsBackground(active[(yf * width) + xf], background);
                        if (!clear)
                        {
                            if (xf != 0)
                            {
                                regressL++;
                                xf--;
                                yf = -1;
                                frameIdx = start;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (clear && yf == height - 1 && frameIdx == end - 1 && regressL == -1 && xf < firstWidth - 9)
                        {
                            left += 10;
                        }

                        if (clear && yf == height - 1 && frameIdx == end - 1 && regressL == -1 && xf >= firstWidth - 9)
                        {
                            left++;
                        }

                        if (clear && yf == height - 1 && frameIdx == end - 1 && regressL != -1)
                        {
                            left -= regressL;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf < width - 9)
                {
                    xf += 9;
                }

                if (breakOk)
                {
                    breakOk = false;
                    break;
                }
            }

            // Right
            for (int xf = width - 1; xf > 0; xf--)
            {
                for (int frameIdx = start; frameIdx < end; frameIdx++)
                {
                    active = frames[frameIdx];
                    for (int yf = 0; yf < height; yf++)
                    {
                        bool clear = IsBackground(active[(yf * width) + xf], background);
                        if (!clear)
                        {
                            if (xf != width - 1)
                            {
                                regressR++;
                                xf++;
                                yf = -1;
                                frameIdx = start;
                            }
                            else
                            {
                                breakOk = true;
                                break;
                            }
                        }

                        if (clear && yf == height - 1 && frameIdx == end - 1 && regressR == -1 && xf > 9)
                        {
                            right += 10;
                        }

                        if (clear && yf == height - 1 && frameIdx == end - 1 && regressR == -1 && xf <= 9)
                        {
                            right++;
                        }

                        if (clear && yf == height - 1 && frameIdx == end - 1 && regressR != -1)
                        {
                            right -= regressR;
                            breakOk = true;
                            break;
                        }
                    }

                    if (breakOk)
                    {
                        break;
                    }
                }

                if (xf > 9)
                {
                    xf -= 9;
                }

                if (breakOk)
                {
                    break;
                }
            }

            return new CanvasMargins(top, bottom, left, right);
        }

        private static bool IsBackground(int argb, int[] background)
        {
            if ((uint)argb >> 24 == 0)
            {
                return true;
            }

            foreach (int color in background)
            {
                if (argb == color)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
