using System;
using System.IO;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using Path = System.IO.Path;

namespace ShinobiArts
{
    /// <summary>
    /// "Trace an image" (shared by the emblem carving window, the Kage hat paint window and the clay
    /// mask paint window): a picture from this PC (PNG, JPG, BMP, WEBP or SVG) averaged into one colour per grid
    /// cell and drawn over the grid. Client only; the picture is never sent to the server.
    /// Fitted to a chosen area (<see cref="SetFitArea"/>; the mask window uses the mask's own cells, not the
    /// whole texture canvas), with Shrink/Enlarge (10%..400% of the fit) and one-cell moves on top.
    /// </summary>
    public class TraceImage
    {
        public static readonly double[] Opacity = { 0.5, 0.75, 0.25 };
        public static string Folder => Path.Combine(GamePaths.DataPath, "ShinobiArts", "EmblemImages");
        /// <summary>What was last typed in a trace path box (remembered between windows this session).</summary>
        public static string LastPath;

        public const long MaxFileBytes = 32L * 1024 * 1024;
        public const long MaxPixels = 16_000_000;
        public const int SvgSize = 480;

        readonly ICoreClientAPI capi;
        readonly int w, h;
        readonly string fillWord;
        readonly BackgroundJob<Picture> loading;
        int[] pixels; int pw, ph;

        /// <summary>A picture file that was read, or what went wrong.</summary>
        sealed class Picture
        {
            public int[] Pixels;
            public int Width, Height;
            public string Name, Problem;
        }

        public int Step;
        public bool Shown = true;
        /// <summary>false = whole image fitted inside the grid, true = image fills the grid (cropped).</summary>
        public bool Fill;
        /// <summary>One averaged ARGB colour per grid cell (alpha = how much of the cell the picture covers), or null.</summary>
        public int[] Cells { get; private set; }
        public string Name { get; private set; }
        public bool Loaded => Cells != null;
        public double CurrentOpacity => Opacity[Step];

        /// <param name="fillWord">Status text for fill mode, e.g. "filling the die".</param>
        public TraceImage(ICoreClientAPI capi, int w, int h, string fillWord)
        {
            this.capi = capi;
            this.w = w;
            this.h = h;
            this.fillWord = fillWord;
            fitW = w; fitH = h;
            loading = new BackgroundJob<Picture>(capi, "shinobiarts-traceimage");
        }

        // The area the picture is fitted to (in cells; default the whole grid), and the user's size/position
        // on top of that fit. Size is a percentage of the fitted size; offset is in cells.
        int fitX, fitY, fitW, fitH;
        public const int MinSize = 10, MaxSize = 400, SizeStep = 10;
        public int SizePercent { get; private set; } = 100;
        public int OffsetX { get; private set; }
        public int OffsetY { get; private set; }

        public void NextFade() { Step = (Step + 1) % Opacity.Length; Shown = true; }
        public void ToggleShown() => Shown = !Shown;
        /// <summary>Switches whole image / fill, and starts the size and position over from that fit.</summary>
        public void ToggleFit() { Fill = !Fill; SizePercent = 100; OffsetX = OffsetY = 0; Sample(); }
        public void Remove() { loading.Cancel(); Cells = null; pixels = null; Name = null; }

        /// <summary>
        /// Fits the picture to this rectangle of cells instead of the whole grid (e.g. only the visible front of a
        /// mask). Cells outside it can still show the picture when it is enlarged or moved.
        /// </summary>
        public void SetFitArea(int x, int y, int width, int height)
        {
            if (width <= 0 || height <= 0) { x = 0; y = 0; width = w; height = h; }
            if (x == fitX && y == fitY && width == fitW && height == fitH) return;
            fitX = x; fitY = y; fitW = width; fitH = height;
            Sample();
        }

        public void Enlarge() { SizePercent = Math.Min(MaxSize, SizePercent + SizeStep); Sample(); }
        public void Shrink() { SizePercent = Math.Max(MinSize, SizePercent - SizeStep); Sample(); }
        /// <summary>Moves the picture by whole cells (positive = right / down), at most one grid size away.</summary>
        public void Move(int dx, int dy)
        {
            OffsetX = Math.Clamp(OffsetX + dx, -w, w);
            OffsetY = Math.Clamp(OffsetY + dy, -h, h);
            Sample();
        }
        /// <summary>Back to the plain fit (size 100%, centred).</summary>
        public void ResetView() { SizePercent = 100; OffsetX = OffsetY = 0; Sample(); }

        public string Status()
        {
            if (Cells == null) return "No image loaded. Images go in the Folder, or paste a full path.";
            string place = OffsetX == 0 && OffsetY == 0 ? "centred"
                : $"moved {Dir(OffsetX, "right", "left")}{(OffsetX != 0 && OffsetY != 0 ? ", " : "")}{Dir(OffsetY, "down", "up")}";
            return $"{Name}: {(Shown ? (int)(CurrentOpacity * 100) + "% visible" : "hidden")}, {(Fill ? fillWord : "whole image")}, size {SizePercent}%, {place}.";
        }

        static string Dir(int v, string pos, string neg) => v == 0 ? "" : $"{Math.Abs(v)} {(v > 0 ? pos : neg)}";

        /// <summary>
        /// Adds the size/position buttons (Shrink, Enlarge, Left, Up, Down, Right, Reset) in one row at (x, y),
        /// each calling <paramref name="changed"/> after changing <paramref name="trace"/>. The row is 28 high.
        /// </summary>
        public static GuiComposer AddViewButtons(GuiComposer c, double x, double y, Func<TraceImage> trace, Action changed)
        {
            bool Do(Action<TraceImage> a) { var t = trace(); if (t.Loaded) a(t); changed(); return true; }
            return c
                .AddSmallButton("Shrink", () => Do(t => t.Shrink()), ElementBounds.Fixed(x, y, 70, 28))
                .AddSmallButton("Enlarge", () => Do(t => t.Enlarge()), ElementBounds.Fixed(x + 74, y, 70, 28))
                .AddSmallButton("Left", () => Do(t => t.Move(-1, 0)), ElementBounds.Fixed(x + 156, y, 52, 28))
                .AddSmallButton("Up", () => Do(t => t.Move(0, -1)), ElementBounds.Fixed(x + 212, y, 52, 28))
                .AddSmallButton("Down", () => Do(t => t.Move(0, 1)), ElementBounds.Fixed(x + 268, y, 52, 28))
                .AddSmallButton("Right", () => Do(t => t.Move(1, 0)), ElementBounds.Fixed(x + 324, y, 52, 28))
                .AddSmallButton("Reset", () => Do(t => t.ResetView()), ElementBounds.Fixed(x + 388, y, 62, 28));
        }

        static string Resolve(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string t = text.Trim().Trim('"', '\'');
            if (t.StartsWith("~")) t = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), t.TrimStart('~', '/', '\\'));
            if (File.Exists(t)) return t;
            string inFolder = Path.Combine(Folder, t);
            if (File.Exists(inFolder)) return inFolder;
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".svg" })
                if (File.Exists(inFolder + ext)) return inFolder + ext;
            return null;
        }

        static bool LooksLikeSvg(byte[] b)
        {
            int n = Math.Min(b.Length, 512);
            return System.Text.Encoding.UTF8.GetString(b, 0, n).Contains("<svg");
        }

        /// <summary>
        /// Loads the picture named by <see cref="LastPath"/> on a background thread, since a large one takes a while to
        /// read. Nothing is reported to a window that was closed meanwhile.
        /// </summary>
        /// <param name="say">Shows a line of text: that it is loading, or what went wrong.</param>
        /// <param name="loaded">Called when the picture is there.</param>
        public void Load(GuiDialog window, Action<string> say, Action loaded)
        {
            string wanted = LastPath;
            say("Loading the image...");
            loading.Start(_ => Read(wanted), picture =>
            {
                if (!window.IsOpened()) return;
                if (picture.Problem != null)
                {
                    say(picture.Problem);
                    return;
                }
                pixels = picture.Pixels; pw = picture.Width; ph = picture.Height;
                Name = picture.Name;
                Shown = true;
                SizePercent = 100; OffsetX = OffsetY = 0;
                Sample();
                loaded();
            });
        }

        Picture Read(string wanted)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string path = Resolve(wanted);
                if (path == null) return Failed("No such file. Paste a full path, or put the image in the Folder and type its name.");
                if (new FileInfo(path).Length > MaxFileBytes) return Failed("That image is too large (over 32 MB).");
                var bytes = File.ReadAllBytes(path);
                string name = Path.GetFileName(path);
                if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || LooksLikeSvg(bytes))
                {
                    // The game can't read SVG, so it is drawn here.
                    var px = SvgRaster.Render(System.Text.Encoding.UTF8.GetString(bytes), SvgSize, out int sw, out int sh);
                    return px == null ? Failed("Could not read that SVG file.") : new Picture { Pixels = px, Width = sw, Height = sh, Name = name };
                }
                using var bmp = capi.Render.BitmapCreateFromPng(bytes);
                // On a file it can't read, the game hands back a 1 x 1 orange stand-in.
                if (bmp == null || bmp.Width <= 1 || bmp.Height <= 1) return Failed("Could not read that image. Use PNG, JPG, BMP, WEBP or SVG.");
                if ((long)bmp.Width * bmp.Height > MaxPixels) return Failed("That image is too large (over 16 megapixels).");
                return new Picture { Pixels = bmp.Pixels, Width = bmp.Width, Height = bmp.Height, Name = name };
            }
            catch (Exception e)
            {
                return Failed("Could not read that image: " + e.Message);
            }
        }

        static Picture Failed(string problem) => new Picture { Problem = problem };

        /// <summary>Opens the image folder in the file browser; returns a status line naming it.</summary>
        public static string OpenFolder()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Folder) { UseShellExecute = true });
            }
            catch { }
            return "Put images in: " + Folder;
        }

        /// <summary>
        /// Averages the image into one colour per grid cell: whole image fitted inside the fit area, or filling it
        /// (cropped), then scaled by <see cref="SizePercent"/> about the area's centre and moved by the offset.
        /// </summary>
        public void Sample()
        {
            if (pixels == null) { Cells = null; return; }
            double sx = (double)pw / fitW, sy = (double)ph / fitH;
            double scale = (Fill ? Math.Min(sx, sy) : Math.Max(sx, sy)) * 100.0 / SizePercent;  // image pixels per cell
            // grid position of the picture's top-left corner, in image pixels: the picture's centre sits on the fit
            // area's centre plus the offset
            double cxCell = fitX + fitW / 2.0 + OffsetX, cyCell = fitY + fitH / 2.0 + OffsetY;
            double offX = pw / 2.0 - cxCell * scale, offY = ph / 2.0 - cyCell * scale;
            var cells = new int[w * h];
            for (int cy = 0; cy < h; cy++)
                for (int cx = 0; cx < w; cx++)
                {
                    double x0 = offX + cx * scale, y0 = offY + cy * scale;
                    int n = Math.Clamp((int)Math.Ceiling(scale), 1, 12);
                    double r = 0, g = 0, b = 0, a = 0; int count = 0;
                    for (int j = 0; j < n; j++)
                        for (int i = 0; i < n; i++)
                        {
                            int px = (int)(x0 + (i + 0.5) * scale / n), py = (int)(y0 + (j + 0.5) * scale / n);
                            count++;
                            if (px < 0 || py < 0 || px >= pw || py >= ph) continue;
                            int c = pixels[py * pw + px];
                            double ca = ((c >> 24) & 255) / 255.0;
                            r += ((c >> 16) & 255) * ca; g += ((c >> 8) & 255) * ca; b += (c & 255) * ca; a += ca;
                        }
                    if (a <= 0) continue;
                    int ri = (int)(r / a), gi = (int)(g / a), bi = (int)(b / a), ai = (int)(a / count * 255);
                    cells[cy * w + cx] = (ai << 24) | (ri << 16) | (gi << 8) | bi;
                }
            Cells = cells;
        }

        /// <summary>How light a cell looks (0 dark .. 1 light); transparent parts count as a light background.</summary>
        public static double Seen(int c)
        {
            double a = ((c >> 24) & 255) / 255.0;
            double lum = (0.299 * ((c >> 16) & 255) + 0.587 * ((c >> 8) & 255) + 0.114 * (c & 255)) / 255.0;
            return a * lum + (1 - a);
        }

        /// <summary>The cell's colour as seen over <paramref name="background"/> (RGB, opaque).</summary>
        public static int Over(int c, int background)
        {
            double a = ((c >> 24) & 255) / 255.0;
            int Mix(int shift) => (int)Math.Round(((c >> shift) & 255) * a + ((background >> shift) & 255) * (1 - a));
            return (255 << 24) | (Mix(16) << 16) | (Mix(8) << 8) | Mix(0);
        }

        /// <summary>Colour distance ("redmean" weighted RGB, close to how different two colours look).</summary>
        public static double Distance(int c1, int c2)
        {
            int r1 = (c1 >> 16) & 255, g1 = (c1 >> 8) & 255, b1 = c1 & 255;
            int r2 = (c2 >> 16) & 255, g2 = (c2 >> 8) & 255, b2 = c2 & 255;
            double rm = (r1 + r2) / 2.0;
            double dr = r1 - r2, dg = g1 - g2, db = b1 - b2;
            return (2 + rm / 256) * dr * dr + 4 * dg * dg + (2 + (255 - rm) / 256) * db * db;
        }

        /// <summary>Draws the picture over a grid of <paramref name="cs"/>-sized cells (skip: cells to leave alone).</summary>
        public void Draw(Context ctx, double cs, double gap, Func<int, int, bool> skip = null)
        {
            if (Cells == null || !Shown) return;
            double op = CurrentOpacity;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (skip != null && skip(x, y)) continue;
                    int c = Cells[y * w + x];
                    double a = ((c >> 24) & 255) / 255.0 * op;
                    if (a <= 0.01) continue;
                    ctx.SetSourceRGBA(((c >> 16) & 255) / 255.0, ((c >> 8) & 255) / 255.0, (c & 255) / 255.0, a);
                    ctx.Rectangle(x * cs, y * cs, cs - gap, cs - gap);
                    ctx.Fill();
                }
        }
    }
}
