using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Cairo;

namespace ShinobiArts
{
    /// <summary>
    /// A small SVG renderer for the emblem trace image (the game's image reader can't open SVG files).
    /// Draws path, rect, circle, ellipse, line, polyline and polygon shapes with fill, stroke and transforms,
    /// using Cairo, into an ARGB pixel array. Gradients, text, images and filters are not drawn
    /// (gradient fills are drawn solid dark so the shape still shows).
    /// </summary>
    public static class SvgRaster
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        class Style
        {
            public string Fill = "#000000";
            public string Stroke = "none";
            public double StrokeWidth = 1;
            public double Opacity = 1, FillOpacity = 1, StrokeOpacity = 1;
            public bool EvenOdd;
            public LineCap Cap = LineCap.Butt;
            public LineJoin Join = LineJoin.Miter;
            public bool Hidden;
            public Style Clone() => (Style)MemberwiseClone();
        }

        /// <summary>Renders the SVG text, its longest side scaled to maxSize pixels. Returns ARGB pixels, or null.</summary>
        public static int[] Render(string svgText, int maxSize, out int width, out int height)
        {
            width = height = 0;
            XDocument doc;
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            using (var sr = new System.IO.StringReader(svgText))
            using (var xr = XmlReader.Create(sr, settings))
                doc = XDocument.Load(xr);
            var root = doc.Root;
            if (root == null || root.Name.LocalName != "svg") return null;

            double vx = 0, vy = 0, vw = 0, vh = 0;
            var vb = Numbers((string)root.Attribute("viewBox"));
            if (vb.Count == 4 && vb[2] > 0 && vb[3] > 0) { vx = vb[0]; vy = vb[1]; vw = vb[2]; vh = vb[3]; }
            else
            {
                vw = Length((string)root.Attribute("width"), 100);
                vh = Length((string)root.Attribute("height"), 100);
            }
            if (vw <= 0 || vh <= 0) return null;

            double scale = maxSize / Math.Max(vw, vh);
            width = Math.Max(1, (int)Math.Round(vw * scale));
            height = Math.Max(1, (int)Math.Round(vh * scale));

            using var surface = new ImageSurface(Format.Argb32, width, height);
            using (var ctx = new Context(surface))
            {
                ctx.Antialias = Antialias.Default;
                ctx.Scale(scale, scale);
                ctx.Translate(-vx, -vy);
                DrawChildren(ctx, root, new Style());
            }
            surface.Flush();

            var data = surface.Data;
            int stride = surface.Stride;
            var px = new int[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * stride + x * 4;
                    int b = data[i], g = data[i + 1], r = data[i + 2], a = data[i + 3];
                    if (a > 0 && a < 255) { r = Math.Min(255, r * 255 / a); g = Math.Min(255, g * 255 / a); b = Math.Min(255, b * 255 / a); }
                    px[y * width + x] = (a << 24) | (r << 16) | (g << 8) | b;
                }
            return px;
        }

        static void DrawChildren(Context ctx, XElement parent, Style inherited)
        {
            foreach (var el in parent.Elements())
            {
                string n = el.Name.LocalName;
                if (n is "defs" or "metadata" or "namedview" or "title" or "desc" or "style" or "clipPath" or "mask" or "symbol"
                    or "linearGradient" or "radialGradient" or "pattern" or "filter" or "text" or "image" or "use") continue;

                var st = ReadStyle(el, inherited);
                if (st.Hidden) continue;

                ctx.Save();
                ApplyTransform(ctx, (string)el.Attribute("transform"));
                try
                {
                    if (n is "g" or "svg" or "a" or "switch") DrawChildren(ctx, el, st);
                    else if (BuildShape(ctx, el, n)) Paint(ctx, st);
                }
                catch { /* skip a shape we can't read */ }
                ctx.Restore();
            }
        }

        static bool BuildShape(Context ctx, XElement el, string n)
        {
            ctx.NewPath();
            double A(string k, double d = 0) => Length((string)el.Attribute(k), d);
            switch (n)
            {
                case "path":
                    return PathData(ctx, (string)el.Attribute("d"));
                case "rect":
                    {
                        double w = A("width"), h = A("height");
                        if (w <= 0 || h <= 0) return false;
                        ctx.Rectangle(A("x"), A("y"), w, h);
                        return true;
                    }
                case "circle":
                    {
                        double r = A("r");
                        if (r <= 0) return false;
                        ctx.Arc(A("cx"), A("cy"), r, 0, 2 * Math.PI);
                        ctx.ClosePath();
                        return true;
                    }
                case "ellipse":
                    {
                        double rx = A("rx"), ry = A("ry");
                        if (rx <= 0 || ry <= 0) return false;
                        ctx.Save();
                        ctx.Translate(A("cx"), A("cy"));
                        ctx.Scale(rx, ry);
                        ctx.Arc(0, 0, 1, 0, 2 * Math.PI);
                        ctx.ClosePath();
                        ctx.Restore();
                        return true;
                    }
                case "line":
                    ctx.MoveTo(A("x1"), A("y1"));
                    ctx.LineTo(A("x2"), A("y2"));
                    return true;
                case "polyline":
                case "polygon":
                    {
                        var p = Numbers((string)el.Attribute("points"));
                        if (p.Count < 4) return false;
                        ctx.MoveTo(p[0], p[1]);
                        for (int i = 2; i + 1 < p.Count; i += 2) ctx.LineTo(p[i], p[i + 1]);
                        if (n == "polygon") ctx.ClosePath();
                        return true;
                    }
            }
            return false;
        }

        static void Paint(Context ctx, Style st)
        {
            ctx.FillRule = st.EvenOdd ? FillRule.EvenOdd : FillRule.Winding;
            bool fill = TryColor(st.Fill, out double fr, out double fg, out double fb);
            bool stroke = TryColor(st.Stroke, out double sr, out double sg, out double sb) && st.StrokeWidth > 0;
            if (fill)
            {
                ctx.SetSourceRGBA(fr, fg, fb, st.Opacity * st.FillOpacity);
                if (stroke) ctx.FillPreserve(); else ctx.Fill();
            }
            if (stroke)
            {
                ctx.SetSourceRGBA(sr, sg, sb, st.Opacity * st.StrokeOpacity);
                ctx.LineWidth = st.StrokeWidth;
                ctx.LineCap = st.Cap;
                ctx.LineJoin = st.Join;
                ctx.Stroke();
            }
            ctx.NewPath();
        }

        // ---------- style ----------

        static Style ReadStyle(XElement el, Style inherited)
        {
            var st = inherited.Clone();
            st.Opacity = 1; // opacity is not inherited as such; it multiplies, handled below
            var props = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in el.Attributes()) props[a.Name.LocalName] = a.Value;
            var style = (string)el.Attribute("style");
            if (style != null)
                foreach (var part in style.Split(';'))
                {
                    int c = part.IndexOf(':');
                    if (c > 0) props[part.Substring(0, c).Trim()] = part.Substring(c + 1).Trim();
                }

            if (props.TryGetValue("fill", out var v)) st.Fill = v;
            if (props.TryGetValue("stroke", out v)) st.Stroke = v;
            if (props.TryGetValue("stroke-width", out v)) st.StrokeWidth = Length(v, st.StrokeWidth);
            if (props.TryGetValue("fill-rule", out v)) st.EvenOdd = v.Trim() == "evenodd";
            if (props.TryGetValue("fill-opacity", out v)) st.FillOpacity = Num(v, 1);
            if (props.TryGetValue("stroke-opacity", out v)) st.StrokeOpacity = Num(v, 1);
            if (props.TryGetValue("stroke-linecap", out v)) st.Cap = v.Trim() switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Butt };
            if (props.TryGetValue("stroke-linejoin", out v)) st.Join = v.Trim() switch { "round" => LineJoin.Round, "bevel" => LineJoin.Bevel, _ => LineJoin.Miter };
            double op = props.TryGetValue("opacity", out v) ? Num(v, 1) : 1;
            st.Opacity = inherited.Opacity * op;
            if (props.TryGetValue("display", out v) && v.Trim() == "none") st.Hidden = true;
            if (props.TryGetValue("visibility", out v) && v.Trim() is "hidden" or "collapse") st.Hidden = true;
            return st;
        }

        static readonly Dictionary<string, (int, int, int)> Named = new(StringComparer.OrdinalIgnoreCase)
        {
            ["black"] = (0, 0, 0),
            ["white"] = (255, 255, 255),
            ["red"] = (255, 0, 0),
            ["green"] = (0, 128, 0),
            ["blue"] = (0, 0, 255),
            ["yellow"] = (255, 255, 0),
            ["gray"] = (128, 128, 128),
            ["grey"] = (128, 128, 128),
            ["silver"] = (192, 192, 192),
            ["maroon"] = (128, 0, 0),
            ["navy"] = (0, 0, 128),
            ["purple"] = (128, 0, 128),
            ["orange"] = (255, 165, 0),
            ["brown"] = (165, 42, 42),
            ["lime"] = (0, 255, 0),
            ["teal"] = (0, 128, 128),
            ["olive"] = (128, 128, 0),
            ["aqua"] = (0, 255, 255),
            ["cyan"] = (0, 255, 255),
            ["fuchsia"] = (255, 0, 255),
            ["magenta"] = (255, 0, 255),
            ["darkgray"] = (169, 169, 169),
            ["darkgrey"] = (169, 169, 169),
            ["lightgray"] = (211, 211, 211)
        };

        static bool TryColor(string s, out double r, out double g, out double b)
        {
            r = g = b = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();
            if (s == "none" || s == "transparent") return false;
            if (s.StartsWith("url(")) return true; // gradient or pattern: draw solid dark
            if (s.StartsWith("#"))
            {
                string h = s.Substring(1);
                if (h.Length == 3) h = string.Concat(h.Select(ch => new string(ch, 2)));
                if (h.Length >= 6 && int.TryParse(h.Substring(0, 6), NumberStyles.HexNumber, Inv, out int rgb))
                {
                    r = ((rgb >> 16) & 255) / 255.0; g = ((rgb >> 8) & 255) / 255.0; b = (rgb & 255) / 255.0;
                }
                return true;
            }
            if (s.StartsWith("rgb"))
            {
                var nums = Regex.Matches(s, @"[-+]?\d*\.?\d+%?").Select(m => m.Value).ToList();
                double C(int i) => i < nums.Count ? (nums[i].EndsWith("%") ? Num(nums[i].TrimEnd('%'), 0) / 100.0 : Num(nums[i], 0) / 255.0) : 0;
                r = C(0); g = C(1); b = C(2);
                return true;
            }
            if (Named.TryGetValue(s, out var c)) { r = c.Item1 / 255.0; g = c.Item2 / 255.0; b = c.Item3 / 255.0; }
            return true; // unknown colour names draw black
        }

        // ---------- transforms ----------

        static void ApplyTransform(Context ctx, string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return;
            foreach (Match m in Regex.Matches(t, @"(\w+)\s*\(([^)]*)\)"))
            {
                var a = Numbers(m.Groups[2].Value);
                switch (m.Groups[1].Value)
                {
                    case "matrix" when a.Count == 6: ctx.Transform(new Matrix(a[0], a[1], a[2], a[3], a[4], a[5])); break;
                    case "translate" when a.Count >= 1: ctx.Translate(a[0], a.Count > 1 ? a[1] : 0); break;
                    case "scale" when a.Count >= 1: ctx.Scale(a[0], a.Count > 1 ? a[1] : a[0]); break;
                    case "rotate" when a.Count >= 1:
                        if (a.Count >= 3) { ctx.Translate(a[1], a[2]); ctx.Rotate(a[0] * Math.PI / 180); ctx.Translate(-a[1], -a[2]); }
                        else ctx.Rotate(a[0] * Math.PI / 180);
                        break;
                    case "skewX" when a.Count >= 1: ctx.Transform(new Matrix(1, 0, Math.Tan(a[0] * Math.PI / 180), 1, 0, 0)); break;
                    case "skewY" when a.Count >= 1: ctx.Transform(new Matrix(1, Math.Tan(a[0] * Math.PI / 180), 0, 1, 0, 0)); break;
                }
            }
        }

        // ---------- path data ----------

        static readonly Regex PathToken = new(@"[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.Compiled);

        static bool PathData(Context ctx, string d)
        {
            if (string.IsNullOrWhiteSpace(d)) return false;
            var tokens = PathToken.Matches(d).Select(m => m.Value).ToList();
            int i = 0;
            char cmd = ' ';
            double cx = 0, cy = 0, sx = 0, sy = 0;   // current point, subpath start
            double lcx = 0, lcy = 0; char lastCmd = ' '; // last control point for S/T
            bool any = false;

            bool IsNum(int k) => k < tokens.Count && !char.IsLetter(tokens[k][0]);
            double N() => double.Parse(tokens[i++], Inv);

            // Arc flags may be written run together ("011"); split them if needed.
            double Flag()
            {
                string t = tokens[i];
                if (t.Length > 1 && (t[0] == '0' || t[0] == '1') && !t.Contains('.'))
                {
                    tokens[i] = t.Substring(1);
                    return t[0] - '0';
                }
                i++;
                return double.Parse(t, Inv) != 0 ? 1 : 0;
            }

            while (i < tokens.Count)
            {
                if (char.IsLetter(tokens[i][0])) cmd = tokens[i++][0];
                else if (cmd == ' ') return any;
                bool rel = char.IsLower(cmd);
                char C = char.ToUpperInvariant(cmd);
                switch (C)
                {
                    case 'M':
                        {
                            double x = N(), y = N();
                            if (rel) { x += cx; y += cy; }
                            ctx.MoveTo(x, y); cx = sx = x; cy = sy = y; any = true;
                            cmd = rel ? 'l' : 'L'; // following pairs are line-tos
                            lastCmd = 'M';
                            continue;
                        }
                    case 'L':
                        {
                            double x = N(), y = N();
                            if (rel) { x += cx; y += cy; }
                            ctx.LineTo(x, y); cx = x; cy = y;
                            break;
                        }
                    case 'H':
                        {
                            double x = N(); if (rel) x += cx;
                            ctx.LineTo(x, cy); cx = x;
                            break;
                        }
                    case 'V':
                        {
                            double y = N(); if (rel) y += cy;
                            ctx.LineTo(cx, y); cy = y;
                            break;
                        }
                    case 'C':
                        {
                            double x1 = N(), y1 = N(), x2 = N(), y2 = N(), x = N(), y = N();
                            if (rel) { x1 += cx; y1 += cy; x2 += cx; y2 += cy; x += cx; y += cy; }
                            ctx.CurveTo(x1, y1, x2, y2, x, y);
                            lcx = x2; lcy = y2; cx = x; cy = y;
                            lastCmd = 'C';
                            continue;
                        }
                    case 'S':
                        {
                            double x2 = N(), y2 = N(), x = N(), y = N();
                            if (rel) { x2 += cx; y2 += cy; x += cx; y += cy; }
                            double x1 = lastCmd == 'C' ? 2 * cx - lcx : cx, y1 = lastCmd == 'C' ? 2 * cy - lcy : cy;
                            ctx.CurveTo(x1, y1, x2, y2, x, y);
                            lcx = x2; lcy = y2; cx = x; cy = y;
                            lastCmd = 'C';
                            continue;
                        }
                    case 'Q':
                        {
                            double qx = N(), qy = N(), x = N(), y = N();
                            if (rel) { qx += cx; qy += cy; x += cx; y += cy; }
                            Quad(ctx, cx, cy, qx, qy, x, y);
                            lcx = qx; lcy = qy; cx = x; cy = y;
                            lastCmd = 'Q';
                            continue;
                        }
                    case 'T':
                        {
                            double x = N(), y = N();
                            if (rel) { x += cx; y += cy; }
                            double qx = lastCmd == 'Q' ? 2 * cx - lcx : cx, qy = lastCmd == 'Q' ? 2 * cy - lcy : cy;
                            Quad(ctx, cx, cy, qx, qy, x, y);
                            lcx = qx; lcy = qy; cx = x; cy = y;
                            lastCmd = 'Q';
                            continue;
                        }
                    case 'A':
                        {
                            double rx = N(), ry = N(), rot = N();
                            double large = Flag(), sweep = Flag();
                            double x = N(), y = N();
                            if (rel) { x += cx; y += cy; }
                            Arc(ctx, cx, cy, rx, ry, rot, large != 0, sweep != 0, x, y);
                            cx = x; cy = y;
                            break;
                        }
                    case 'Z':
                        ctx.ClosePath(); cx = sx; cy = sy;
                        lastCmd = 'Z';
                        if (IsNum(i)) cmd = rel ? 'l' : 'L';
                        continue;
                    default:
                        return any;
                }
                lastCmd = C;
            }
            return any;
        }

        static void Quad(Context ctx, double x0, double y0, double qx, double qy, double x, double y)
        {
            ctx.CurveTo(x0 + 2.0 / 3 * (qx - x0), y0 + 2.0 / 3 * (qy - y0), x + 2.0 / 3 * (qx - x), y + 2.0 / 3 * (qy - y), x, y);
        }

        /// <summary>SVG endpoint arc to Cairo (centre parameterisation, F.6.5 of the SVG spec).</summary>
        static void Arc(Context ctx, double x1, double y1, double rx, double ry, double rotDeg, bool large, bool sweep, double x2, double y2)
        {
            if (rx == 0 || ry == 0 || (x1 == x2 && y1 == y2)) { ctx.LineTo(x2, y2); return; }
            rx = Math.Abs(rx); ry = Math.Abs(ry);
            double phi = rotDeg * Math.PI / 180, cos = Math.Cos(phi), sin = Math.Sin(phi);
            double dx = (x1 - x2) / 2, dy = (y1 - y2) / 2;
            double x1p = cos * dx + sin * dy, y1p = -sin * dx + cos * dy;
            double lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
            if (lambda > 1) { double s = Math.Sqrt(lambda); rx *= s; ry *= s; }
            double numerator = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
            double den = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
            double coef = den == 0 ? 0 : Math.Sqrt(Math.Max(0, numerator / den)) * (large == sweep ? -1 : 1);
            double cxp = coef * rx * y1p / ry, cyp = -coef * ry * x1p / rx;
            double ccx = cos * cxp - sin * cyp + (x1 + x2) / 2, ccy = sin * cxp + cos * cyp + (y1 + y2) / 2;
            double a1 = Math.Atan2((y1p - cyp) / ry, (x1p - cxp) / rx);
            double a2 = Math.Atan2((-y1p - cyp) / ry, (-x1p - cxp) / rx);
            ctx.Save();
            ctx.Translate(ccx, ccy);
            ctx.Rotate(phi);
            ctx.Scale(rx, ry);
            if (sweep) ctx.Arc(0, 0, 1, a1, a2); else ctx.ArcNegative(0, 0, 1, a1, a2);
            ctx.Restore();
        }

        // ---------- numbers ----------

        static readonly Regex NumRx = new(@"[-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?", RegexOptions.Compiled);

        static List<double> Numbers(string s)
            => string.IsNullOrEmpty(s) ? new List<double>() : NumRx.Matches(s).Select(m => double.Parse(m.Value, Inv)).ToList();

        static double Num(string s, double fallback)
            => s != null && double.TryParse(s.Trim(), NumberStyles.Float, Inv, out double v) ? v : fallback;

        /// <summary>A length such as "12", "12px" or "3.5mm" in user units (percentages fall back).</summary>
        static double Length(string s, double fallback)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Contains('%')) return fallback;
            var m = NumRx.Match(s);
            if (!m.Success) return fallback;
            double v = double.Parse(m.Value, Inv);
            string unit = s.Substring(m.Index + m.Length).Trim().ToLowerInvariant();
            return unit switch { "mm" => v * 3.7795, "cm" => v * 37.795, "in" => v * 96, "pt" => v * 4.0 / 3, "pc" => v * 16, _ => v };
        }
    }
}
