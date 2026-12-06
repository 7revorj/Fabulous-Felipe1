using System.Collections.Generic;
using UnityEngine;

namespace Ghastly
{
    /// <summary>
    /// A tiny 5x7 bitmap font (capitals, digits, punctuation and the Portuguese accents the ending needs), rendered
    /// into point-filtered textures with a dark outline and drop shadow, so dialogue and credits read as pixel art.
    /// Lower case is drawn as upper case. Unknown characters draw as a space.
    /// </summary>
    public static class PixelFont
    {
        public const int GlyphW = 5, GlyphH = 7;
        // Accented capitals sit 2 rows taller (the accent above); the texture leaves room for them.
        public const int AccentRows = 2;

        static readonly Dictionary<char, string[]> G = new()
        {
            ['A'] = new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['B'] = new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." },
            ['C'] = new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." },
            ['D'] = new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." },
            ['E'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" },
            ['F'] = new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." },
            ['G'] = new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" },
            ['H'] = new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" },
            ['I'] = new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['J'] = new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." },
            ['K'] = new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" },
            ['L'] = new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" },
            ['M'] = new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" },
            ['N'] = new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" },
            ['O'] = new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['P'] = new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." },
            ['Q'] = new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" },
            ['R'] = new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" },
            ['S'] = new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." },
            ['T'] = new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." },
            ['U'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." },
            ['V'] = new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." },
            ['W'] = new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#" },
            ['X'] = new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" },
            ['Y'] = new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." },
            ['Z'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" },
            ['0'] = new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." },
            ['1'] = new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." },
            ['2'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" },
            ['3'] = new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." },
            ['4'] = new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." },
            ['5'] = new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." },
            ['6'] = new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." },
            ['7'] = new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." },
            ['8'] = new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." },
            ['9'] = new[] { ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###." },
            [' '] = new[] { "...", "...", "...", "...", "...", "...", "..." },
            ['!'] = new[] { "#", "#", "#", "#", "#", ".", "#" },
            ['?'] = new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".....", "..#.." },
            ['.'] = new[] { ".", ".", ".", ".", ".", ".", "#" },
            [','] = new[] { "..", "..", "..", "..", "..", ".#", "#." },
            ['\''] = new[] { "#", "#", ".", ".", ".", ".", "." },
            ['-'] = new[] { "....", "....", "....", "####", "....", "....", "...." },
            [':'] = new[] { ".", ".", "#", ".", ".", "#", "." },
            ['&'] = new[] { ".##..", "#..#.", "#.#..", ".#...", "#.#.#", "#..#.", ".##.#" },
            ['/'] = new[] { "....#", "...#.", "...#.", "..#..", ".#...", ".#...", "#...." },
            ['('] = new[] { ".#", "#.", "#.", "#.", "#.", "#.", ".#" },
            [')'] = new[] { "#.", ".#", ".#", ".#", ".#", ".#", "#." },
            ['♥'] = new[] { ".....", ".#.#.", "#####", "#####", ".###.", "..#..", "....." },
            ['*'] = new[] { ".....", "..#..", "#.#.#", ".###.", "#.#.#", "..#..", "....." },
        };

        // Accented letters: base glyph plus marks in the two rows above it.
        static readonly Dictionary<char, (char letter, string[] mark)> Accents = new()
        {
            ['Á'] = ('A', new[] { "...#.", "..#.." }), ['É'] = ('E', new[] { "...#.", "..#.." }),
            ['Í'] = ('I', new[] { "...#.", "..#.." }), ['Ó'] = ('O', new[] { "...#.", "..#.." }),
            ['Ú'] = ('U', new[] { "...#.", "..#.." }), ['Ã'] = ('A', new[] { ".#.#.", "#.#.." }),
            ['Õ'] = ('O', new[] { ".#.#.", "#.#.." }), ['Â'] = ('A', new[] { "..#..", ".#.#." }),
            ['Ê'] = ('E', new[] { "..#..", ".#.#." }), ['Ô'] = ('O', new[] { "..#..", ".#.#." }),
            ['À'] = ('A', new[] { ".#...", "..#.." }),
        };

        // Ç: a C with a cedilla hanging below the baseline (drawn in the descender row).
        static bool Cedilla(char c) => c == 'Ç';

        static char Norm(char c)
        {
            c = char.ToUpperInvariant(c);
            return c switch { 'ç' => 'Ç', _ => c };
        }

        static string[] Rows(char c)
        {
            c = Norm(c);
            if (Cedilla(c)) return G['C'];
            if (Accents.TryGetValue(c, out var a)) return G[a.letter];
            return G.TryGetValue(c, out var r) ? r : G[' '];
        }

        public static int Advance(char c) => Rows(c)[0].Length + 1;

        public static int Width(string s)
        {
            int w = 0;
            foreach (char c in s) w += Advance(c);
            return Mathf.Max(0, w - 1);
        }

        // Rows of the whole line, top to bottom: 2 accent rows, 7 glyph rows, 1 descender row.
        public const int LineRows = AccentRows + GlyphH + 1;

        /// <summary>Is pixel (x, row-from-top) of the line set? Rows 0..1 are accents, 9 the descender.</summary>
        public static bool[,] Mask(string s, out int w)
        {
            w = Mathf.Max(1, Width(s));
            var m = new bool[w, LineRows];
            int cx = 0;
            foreach (char raw in s)
            {
                char c = Norm(raw);
                var rows = Rows(c);
                int gw = rows[0].Length;
                for (int y = 0; y < GlyphH; y++)
                for (int x = 0; x < gw; x++)
                    if (rows[y][x] == '#') m[cx + x, AccentRows + y] = true;
                if (Accents.TryGetValue(c, out var a))
                    for (int y = 0; y < AccentRows; y++)
                    for (int x = 0; x < gw; x++)
                        if (a.mark[y][x] == '#') m[cx + x, y] = true;
                if (Cedilla(c)) { m[cx + 2, AccentRows + GlyphH] = true; m[cx + 1, AccentRows + GlyphH] = true; }
                cx += gw + 1;
            }
            return m;
        }

        /// <summary>
        /// Renders lines of text (centred, or left-aligned) into a texture, `scale` texels per font pixel, with a
        /// one-pixel dark outline and a drop shadow. `fill(rowFromTop01)` colours the glyphs (a vertical ramp).
        /// </summary>
        public static Texture2D Render(string[] lines, int scale, System.Func<float, Color> fill, Color outline, bool centre = true, int lineGap = 2)
        {
            var masks = new List<(bool[,] m, int w)>();
            int maxW = 1;
            foreach (var l in lines) { var m = Mask(l, out int w); masks.Add((m, w)); maxW = Mathf.Max(maxW, w); }
            int lineH = LineRows + lineGap;
            int fw = maxW + 3, fh = lines.Length * lineH - lineGap + 3;   // +outline +shadow
            int tw = fw * scale, th = fh * scale;
            var px = new Color32[tw * th];
            Color shadow = new(0f, 0f, 0f, 0.6f);

            // Font-pixel canvas (y from the top), then blown up by `scale`.
            var canvas = new Color[fw, fh];
            var on = new bool[fw, fh];
            for (int li = 0; li < masks.Count; li++)
            {
                var (m, w) = masks[li];
                int ox = 1 + (centre ? (maxW - w) / 2 : 0), oy = 1 + li * lineH;
                for (int y = 0; y < LineRows; y++)
                for (int x = 0; x < w; x++)
                    if (m[x, y]) on[ox + x, oy + y] = true;
            }
            for (int y = 0; y < fh; y++)
            for (int x = 0; x < fw; x++)
            {
                if (on[x, y])
                {
                    int ly = (y - 1) % lineH;
                    canvas[x, y] = fill(Mathf.Clamp01((ly - AccentRows) / (float)(GlyphH - 1)));
                    continue;
                }
                bool near = false;
                for (int dy = -1; dy <= 1 && !near; dy++)
                for (int dx = -1; dx <= 1 && !near; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < fw && ny < fh && on[nx, ny]) near = true;
                }
                if (near) canvas[x, y] = outline;
                else if (x > 0 && y > 0 && (on[x - 1, y - 1] || (x > 1 && y > 1 && on[x - 2, y - 2]))) canvas[x, y] = shadow;
                else canvas[x, y] = Color.clear;
            }
            for (int y = 0; y < th; y++)
            for (int x = 0; x < tw; x++)
                px[y * tw + x] = canvas[x / scale, fh - 1 - y / scale];
            var t = new Texture2D(tw, th, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(false);
            return t;
        }

        /// <summary>Word-wraps text to lines of at most `maxPixels` font pixels.</summary>
        public static List<string> Wrap(string text, int maxPixels)
        {
            var lines = new List<string>();
            string cur = "";
            foreach (var word in text.Split(' '))
            {
                string next = cur.Length == 0 ? word : cur + " " + word;
                if (Width(next) > maxPixels && cur.Length > 0) { lines.Add(cur); cur = word; }
                else cur = next;
            }
            if (cur.Length > 0) lines.Add(cur);
            return lines;
        }
    }
}
