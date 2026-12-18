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
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Ultima;
using Ultima.Animations;
using Ultima.Gdi;
using Ultima.Hues;
using Ultima.Imaging;
using Ultima.TileData;
using UoFiddler.Classes;
using UoFiddler.Controls.Classes;
using UoFiddler.Controls.Classes.Settings;

namespace UoFiddler.Forms
{
    public partial class AboutBoxForm : Form
    {
        private static readonly Color _trimGold = Color.FromArgb(0xB0, 0x8D, 0x4C);
        private static readonly Color _textGold = Color.FromArgb(0xE9, 0xC7, 0x7B);
        private static readonly Color _lightModeGold = Color.FromArgb(0x8A, 0x64, 0x20);
        private static readonly Color _bandTop = Color.FromArgb(0x3A, 0x2F, 0x1E);
        private static readonly Color _bandBottom = Color.FromArgb(0x2A, 0x22, 0x16);

        // The header shows a human lying dead in a red GM robe: the last frame of Die_Hard_Back_01 (action 22),
        // facing the viewer (anim direction 0), with skin hue 0x3EA and robe hue 0x25 (1-based hue values).
        private const int _corpseBody = 0x190;
        private const int _corpseAction = 22;
        private const int _corpseDirection = 0;
        private const int _corpseSkinHue = 0x03EA;
        private const int _corpseRobeItem = 0x204F;
        private const int _corpseRobeHue = 0x0025;
        private const int _minHueIntervalMs = 30;
        private const int _maxHueIntervalMs = 50;

        private readonly ProfileSettings _settings;
        private readonly UpdateRunner _updateRunner;
        private readonly UltimaClient _client;

        private Bitmap _corpseBitmap;
        private Bitmap _missingBitmap;
        private AnimationFrame _corpseBodyFrame;
        private AnimationFrame _corpseRobeFrame;
        private int _robeHue = _corpseRobeHue;
        private int[] _usableRobeHues;
        private readonly System.Windows.Forms.Timer _hueTimer = new System.Windows.Forms.Timer();

        public AboutBoxForm(ProfileSettings settings, UpdateRunner updateRunner, UltimaClient client)
        {
            ArgumentNullException.ThrowIfNull(settings);
            ArgumentNullException.ThrowIfNull(updateRunner);
            ArgumentNullException.ThrowIfNull(client);

            _settings = settings;
            _updateRunner = updateRunner;
            _client = client;
            _hueTimer.Tick += OnTickHue;
            InitializeComponent();
            Icon = AppIcon.Get();
            ResizeRedraw = true;

            labelVersion.Text = "Version " + AppInfo.Version.ToString(3);
            FillCredits();

            checkBoxCheckOnStart.Checked = _settings.UpdateCheckOnStart;
            checkBoxFormState.Checked = _settings.StoreFormState;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ShowCorpse();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            Rectangle outer = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            Rectangle inner = Rectangle.Inflate(outer, -3, -3);
            using (Pen pen = new Pen(_trimGold))
            {
                e.Graphics.DrawRectangle(pen, outer);
                e.Graphics.DrawRectangle(pen, inner);
            }
        }

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _hueTimer.Dispose();
                components?.Dispose();
                pictureBoxCorpse.Image = null;
                _corpseBitmap?.Dispose();
                _corpseBitmap = null;
                _missingBitmap?.Dispose();
                _missingBitmap = null;
            }

            base.Dispose(disposing);
        }

        private void FillCredits()
        {
            Color headingColor = Application.IsDarkModeEnabled ? _textGold : _lightModeGold;
            using Font headingFont = new Font("Georgia", 10F, FontStyle.Bold);

            (string Heading, string Names)[] sections =
            {
                ("Project author", "Turley"),
                ("Current maintainer", "AsYlum-"),
                ("Contributors", "MuadDib, Soulblighter, Nibbio, Andreew, Ares"),
                ("Special thanks", "the POL community (polserver.com) for their feedback and use; the UltimaSDK developers for the backbone we modified; the ClassicUO developers")
            };

            richTextBoxCredits.Clear();
            for (int i = 0; i < sections.Length; i++)
            {
                if (i > 0)
                {
                    AppendCredits("\n", richTextBoxCredits.Font, richTextBoxCredits.ForeColor);
                }

                AppendCredits(sections[i].Heading + "\n", headingFont, headingColor);
                AppendCredits(sections[i].Names + "\n", richTextBoxCredits.Font, richTextBoxCredits.ForeColor);
            }

            richTextBoxCredits.Select(0, 0);
        }

        private void AppendCredits(string text, Font font, Color color)
        {
            richTextBoxCredits.SelectionStart = richTextBoxCredits.TextLength;
            richTextBoxCredits.SelectionLength = 0;
            richTextBoxCredits.SelectionFont = font;
            richTextBoxCredits.SelectionColor = color;
            richTextBoxCredits.AppendText(text);
        }

        /// <summary>
        /// Shows the corpse centred in the left slot of the header, scaled down only if it does not fit; the slot
        /// stays empty when the client lacks the body or the robe animation.
        /// </summary>
        private void ShowCorpse()
        {
            if (LoadCorpseFrames() && UpdateCorpseBitmap())
            {
                pictureBoxCorpse.Cursor = Cursors.Hand;
                return;
            }

            ShowMissingCorpse();
        }

        /// <summary>
        /// A gold question mark in the slot, for a client that lacks the body or the robe animation.
        /// </summary>
        private void ShowMissingCorpse()
        {
            Size slot = pictureBoxCorpse.ClientSize;
            if (slot.Width <= 0 || slot.Height <= 0)
            {
                return;
            }

            Bitmap bitmap = new Bitmap(slot.Width, slot.Height);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Font font = new Font("Georgia", 32F, FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush brush = new SolidBrush(_textGold))
            using (StringFormat format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString("?", font, brush, new RectangleF(0, 0, slot.Width, slot.Height), format);
            }

            pictureBoxCorpse.SizeMode = PictureBoxSizeMode.CenterImage;
            pictureBoxCorpse.Image = bitmap;
            _missingBitmap?.Dispose();
            _missingBitmap = bitmap;
        }

        /// <summary>
        /// Draws the corpse with the current robe hue and puts it in the slot, disposing the previous picture.
        /// False when it could not be drawn.
        /// </summary>
        private bool UpdateCorpseBitmap()
        {
            Bitmap bitmap;
            try
            {
                bitmap = ComposeCorpse(_corpseBodyFrame, GetHue(_corpseSkinHue), _corpseRobeFrame, GetHue(_robeHue));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return false;
            }

            if (bitmap == null)
            {
                return false;
            }

            Size slot = pictureBoxCorpse.ClientSize;
            bool fits = bitmap.Width <= slot.Width && bitmap.Height <= slot.Height;
            pictureBoxCorpse.SizeMode = fits ? PictureBoxSizeMode.CenterImage : PictureBoxSizeMode.Zoom;
            pictureBoxCorpse.Image = bitmap;
            _corpseBitmap?.Dispose();
            _corpseBitmap = bitmap;
            return true;
        }

        /// <summary>
        /// A click starts cycling the robe through random usable hues from the client's hue list; the next click
        /// stops it on the hue it shows.
        /// </summary>
        private void OnClickCorpse(object sender, EventArgs e)
        {
            if (_hueTimer.Enabled)
            {
                _hueTimer.Stop();
                return;
            }

            if (_corpseBitmap == null || !EnsureUsableHues())
            {
                return;
            }

            ChangeRobeHue();
            _hueTimer.Start();
        }

        /// <summary>
        /// Shows the next random hue and picks the next wait between 30 and 50 ms.
        /// </summary>
        private void OnTickHue(object sender, EventArgs e)
        {
            if (!ChangeRobeHue())
            {
                _hueTimer.Stop();
            }
        }

        private bool ChangeRobeHue()
        {
            _robeHue = _usableRobeHues[Random.Shared.Next(_usableRobeHues.Length)];
            _hueTimer.Interval = Random.Shared.Next(_minHueIntervalMs, _maxHueIntervalMs + 1);
            return UpdateCorpseBitmap();
        }

        /// <summary>
        /// Finds the usable hues once; false when the client has none.
        /// </summary>
        private bool EnsureUsableHues()
        {
            if (_usableRobeHues == null)
            {
                try
                {
                    _usableRobeHues = FindUsableHues(_client.Hues.List);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    _usableRobeHues = Array.Empty<int>();
                }
            }

            return _usableRobeHues.Length > 0;
        }

        /// <summary>
        /// The hue numbers (1-based, as the Hues tab shows them) whose colours make a real gradient.
        /// </summary>
        private static int[] FindUsableHues(Hue[] hues)
        {
            if (hues == null)
            {
                return Array.Empty<int>();
            }

            List<int> usable = new List<int>();
            for (int i = 0; i < hues.Length; i++)
            {
                if (hues[i] != null && IsUsableHue(hues[i].Colors))
                {
                    usable.Add(i + 1);
                }
            }

            return usable.ToArray();
        }

        /// <summary>
        /// True for a hue whose colours run dark to light: at least 8 distinct colours and a brightness that never
        /// drops. Unused entries (one colour) and garbage entries (random colours) fail.
        /// </summary>
        internal static bool IsUsableHue(ReadOnlySpan<ushort> colors)
        {
            const int minDistinct = 8;

            HashSet<int> distinct = new HashSet<int>();
            int previousBrightness = -1;
            foreach (ushort color in colors)
            {
                int rgb = color & 0x7FFF;
                int brightness = ((rgb >> 10) & 0x1F) + ((rgb >> 5) & 0x1F) + (rgb & 0x1F);
                if (brightness < previousBrightness)
                {
                    return false;
                }

                previousBrightness = brightness;
                distinct.Add(rgb);
            }

            return distinct.Count >= minDistinct;
        }

        /// <summary>
        /// Reads the last frame of the human's death, lying flat, and of the GM robe over it. False when the
        /// client lacks the body or the robe animation.
        /// </summary>
        private bool LoadCorpseFrames()
        {
            try
            {
                AnimationStore animations = _client.Animations;
                ItemData[] itemTable = _client.TileData.ItemTable;
                if (itemTable == null || _corpseRobeItem >= itemTable.Length)
                {
                    return false;
                }

                int robeBody = itemTable[_corpseRobeItem].Animation;
                const int action = _corpseAction;
                if (robeBody <= 0
                    || !animations.IsActionDefined(_corpseBody, action, _corpseDirection)
                    || !animations.IsActionDefined(robeBody, action, _corpseDirection))
                {
                    return false;
                }

                int hue = 0;
                AnimationFrame[] body = animations.GetAnimation(_corpseBody, action, _corpseDirection, ref hue, true, false);
                hue = 0;
                AnimationFrame[] robe = animations.GetAnimation(robeBody, action, _corpseDirection, ref hue, true, false);
                if (body == null || body.Length == 0 || robe == null || robe.Length == 0)
                {
                    return false;
                }

                _corpseBodyFrame = body[^1];
                _corpseRobeFrame = robe[^1];
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return false;
            }
        }

        private Hue GetHue(int hue)
        {
            Hue[] hues = _client.Hues.List;
            int index = (hue & 0x3FFF) - 1;
            return hues != null && index >= 0 && index < hues.Length ? hues[index] : null;
        }

        /// <summary>
        /// One frame of the body with the robe on top, both aligned by their centres, cropped to their union.
        /// </summary>
        private static Bitmap ComposeCorpse(AnimationFrame body, Hue skinHue, AnimationFrame robe, Hue robeHue)
        {
            if (body == null || !body.HasImage)
            {
                return null;
            }

            Rectangle bodyRect = GetFrameRect(body);
            Rectangle bounds = bodyRect;
            bool hasRobe = robe != null && robe.HasImage;
            Rectangle robeRect = hasRobe ? GetFrameRect(robe) : Rectangle.Empty;
            if (hasRobe)
            {
                bounds = Rectangle.Union(bounds, robeRect);
            }

            Bitmap composite = new Bitmap(bounds.Width, bounds.Height);
            try
            {
                using (Graphics graphics = Graphics.FromImage(composite))
                {
                    DrawHuedFrame(graphics, body, skinHue, bodyRect.X - bounds.X, bodyRect.Y - bounds.Y);
                    if (hasRobe)
                    {
                        DrawHuedFrame(graphics, robe, robeHue, robeRect.X - bounds.X, robeRect.Y - bounds.Y);
                    }
                }
            }
            catch
            {
                composite.Dispose();
                throw;
            }

            return composite;
        }

        /// <summary>
        /// Where a frame is drawn relative to the feet, as the client places it.
        /// </summary>
        private static Rectangle GetFrameRect(AnimationFrame frame)
        {
            return new Rectangle(-frame.Center.X, -frame.Center.Y - frame.Height, frame.Width, frame.Height);
        }

        private static void DrawHuedFrame(Graphics graphics, AnimationFrame frame, Hue hue, int x, int y)
        {
            UoImage image = frame.CreateImage();
            hue?.ApplyTo(image, onlyHueGrayPixels: true);
            using (Bitmap bitmap = image.ToBitmap())
            {
                if (bitmap != null)
                {
                    graphics.DrawImageUnscaled(bitmap, x, y);
                }
            }
        }

        private void OnPaintHeader(object sender, PaintEventArgs e)
        {
            Rectangle band = panelHeader.ClientRectangle;
            if (band.Width <= 0 || band.Height <= 0)
            {
                return;
            }

            using (LinearGradientBrush brush = new LinearGradientBrush(band, _bandTop, _bandBottom, LinearGradientMode.Vertical))
            {
                e.Graphics.FillRectangle(brush, band);
            }

            using (Pen pen = new Pen(_trimGold))
            {
                e.Graphics.DrawLine(pen, band.Left, band.Bottom - 1, band.Right, band.Bottom - 1);
            }
        }

        private void OnChangeCheck(object sender, EventArgs e)
        {
            _settings.UpdateCheckOnStart = checkBoxCheckOnStart.Checked;
        }

        private async void OnClickUpdate(object sender, EventArgs e)
        {
            await _updateRunner.RunAsync(AppInfo.RepositoryOwner, AppInfo.RepositoryName, AppInfo.Version).ConfigureAwait(false);
        }

        private void OnClickClose(object sender, EventArgs e)
        {
            Close();
        }

        private void OnClickLink(object sender, LinkLabelLinkClickedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://uofiddler.polserver.com/",
                UseShellExecute = true
            });
        }

        private void OnChangeFormState(object sender, EventArgs e)
        {
            _settings.StoreFormState = checkBoxFormState.Checked;
        }

        /// <summary>
        /// The header band, double-buffered and repainted on resize so its gradient does not flicker.
        /// </summary>
        private sealed class HeaderPanel : Panel
        {
            public HeaderPanel()
            {
                DoubleBuffered = true;
                ResizeRedraw = true;
            }
        }
    }
}
