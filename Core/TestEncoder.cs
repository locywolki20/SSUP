using System;
using System.Collections.Generic;
using System.Linq;

namespace MaxiCodeDecoder.Core;

/// <summary>Minimal MaxiCode encoder + renderer used by the self-test (code sets A/B + SHIFT E only).</summary>
public static class TestEncoder
{
    private static int IndexIn(int set, char ch)
    {
        var t = MaxiTables.CodeSets[set];
        for (int i = 0; i < 64; i++) if (t[i] == ch) return i;
        return -1;
    }

    public static List<int> EncodeText(string s)
    {
        var o = new List<int>();
        int set = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            int a = IndexIn(0, ch), b = IndexIn(1, ch);
            if (set == 0 && a >= 0) o.Add(a);
            else if (set == 1 && b >= 0) o.Add(b);
            else if (a >= 0) { o.Add(63); set = 0; o.Add(a); }
            else if (b >= 0)
            {
                bool nextB = i + 1 < s.Length && IndexIn(0, s[i + 1]) < 0 && IndexIn(1, s[i + 1]) >= 0;
                if (nextB) { o.Add(63); set = 1; o.Add(b); }
                else { o.Add(59); o.Add(b); }
            }
            else
            {
                int e = IndexIn(4, ch);
                if (e < 0) throw new ArgumentException($"char U+{(int)ch:X4} not supported by test encoder");
                o.Add(62); o.Add(e);
            }
        }
        return o;
    }

    private static void SetBits(int[] dw, int[] bits, long value)
    {
        for (int i = 0; i < bits.Length; i++)
        {
            int bit = bits[i] - 1;
            if (((value >> (bits.Length - 1 - i)) & 1) != 0) dw[bit / 6] |= 1 << (5 - bit % 6);
        }
    }

    public static int[] EncodeScm(int mode, string postal, int country, int service, string secondary)
    {
        var prim = new int[10];
        if (mode == 2)
        {
            SetBits(prim, MaxiTables.PostCode2Bits, long.Parse(postal));
            SetBits(prim, MaxiTables.PostCode2LengthBits, postal.Length);
        }
        else
        {
            string p = postal.PadRight(6).Substring(0, 6);
            for (int i = 0; i < 6; i++) SetBits(prim, MaxiTables.PostCode3Bits[i], IndexIn(0, p[i]));
        }
        SetBits(prim, MaxiTables.CountryBits, country);
        SetBits(prim, MaxiTables.ServiceBits, service);
        SetBits(prim, MaxiTables.ModeBits, mode);
        var sec = EncodeText(secondary);
        return Assemble(prim, sec, 84);
    }

    public static int[] EncodeStandard(int mode, string text)
    {
        var all = new List<int> { mode };
        all.AddRange(EncodeText(text));
        int secData = mode == 5 ? 68 : 84;
        if (all.Count > 10 + secData) throw new ArgumentException("text too long");
        while (all.Count < 10 + secData) all.Add(33);
        return Assemble(all.Take(10).ToArray(), all.Skip(10).ToList(), secData);
    }

    private static int[] Assemble(int[] prim10, List<int> sec, int secData)
    {
        if (sec.Count > secData) throw new ArgumentException("message too long");
        sec = sec.ToList();
        while (sec.Count < secData) sec.Add(33);
        var cw = new int[144];
        var p = ReedSolomon64.Encode(prim10, 10);
        Array.Copy(p, cw, 20);
        int ecc = 124 - secData;
        for (int parity = 0; parity < 2; parity++)
        {
            var d = Enumerable.Range(0, secData / 2).Select(j => sec[2 * j + parity]).ToArray();
            var blk = ReedSolomon64.Encode(d, ecc / 2);
            for (int j = 0; j < blk.Length; j++) cw[20 + 2 * j + parity] = blk[j];
        }
        return cw;
    }

    /// <summary>Renders the symbol. H maps symbol units (relative to the bullseye centre) to image pixels.</summary>
    public static GrayImage Render(int[] codewords, int width, int height, double[,] H, double blur, double noise, int seed, double ink = 0)
    {
        var dark = SymbolDecoder.WriteModules(codewords);
        var Hi = Invert3(H);
        var pix = new double[width * height];
        const int ss = 3;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int cnt = 0;
                for (int sy = 0; sy < ss; sy++)
                    for (int sx = 0; sx < ss; sx++)
                    {
                        double px = x + (sx + 0.5) / ss, py = y + (sy + 0.5) / ss;
                        double w = Hi[2, 0] * px + Hi[2, 1] * py + Hi[2, 2];
                        double u = (Hi[0, 0] * px + Hi[0, 1] * py + Hi[0, 2]) / w;
                        double v = (Hi[1, 0] * px + Hi[1, 1] * py + Hi[1, 2]) / w;
                        if (IsDark(dark, u, v, ink)) cnt++;
                    }
                pix[y * width + x] = 245 - 225.0 * cnt / (ss * ss);
            }
        if (blur > 0) pix = GaussBlur(pix, width, height, blur);
        var rnd = new Random(seed);
        var outp = new byte[width * height];
        for (int i = 0; i < outp.Length; i++)
        {
            double n = noise > 0 ? noise * Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble()) : 0;
            outp[i] = (byte)Math.Clamp(Math.Round(pix[i] + n), 0, 255);
        }
        return new GrayImage(width, height, outp);
    }

    private static bool IsDark(bool[,] dark, double u, double v, double ink)
    {
        double r = Math.Sqrt(u * u + v * v);
        var e = MaxiTables.RingEdges;
        if (r <= 4.5 + ink + 0.3)
        {
            return (r >= e[0] - ink && r <= e[1] + ink) || (r >= e[2] - ink && r <= e[3] + ink) || (r >= e[4] - ink && r <= e[5] + ink);
        }
        int rowF = (int)Math.Floor(v / MaxiTables.RowStep) + MaxiTables.CenterRow;
        double best = double.MaxValue; int br = -1, bc = -1;
        for (int row = rowF - 1; row <= rowF + 2; row++)
        {
            int col = (int)Math.Round(u - 0.5 * (row & 1)) + MaxiTables.CenterCol;
            for (int c = col - 1; c <= col + 1; c++)
            {
                var (sx, sy) = MaxiTables.SymbolCoord(row, c);
                double d = (sx - u) * (sx - u) + (sy - v) * (sy - v);
                if (d < best) { best = d; br = row; bc = c; }
            }
        }
        if (br < 0 || br >= MaxiTables.Rows || bc < 0 || bc >= MaxiTables.Cols) return false;
        if (MaxiTables.BitNr[br, bc] == MaxiTables.Unused) return false;
        return dark[br, bc] && Math.Sqrt(best) < 0.55 + ink;
    }

    public static double[,] Transform(double cx, double cy, double X, double angleDeg, bool mirror, double persp1 = 0, double persp2 = 0, double shear = 0)
    {
        double a = angleDeg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a), f = mirror ? -1 : 1;
        // linear part: X * R(a) * [[1, shear],[0, f]]
        double l11 = X * c, l12 = X * (c * shear - s * f), l21 = X * s, l22 = X * (s * shear + c * f);
        return new double[,] { { l11 + cx * persp1, l12 + cx * persp2, cx }, { l21 + cy * persp1, l22 + cy * persp2, cy }, { persp1, persp2, 1 } };
    }

    private static double[,] Invert3(double[,] m)
    {
        double a = m[0, 0], b = m[0, 1], c = m[0, 2], d = m[1, 0], e = m[1, 1], f = m[1, 2], g = m[2, 0], h = m[2, 1], i = m[2, 2];
        double A = e * i - f * h, B = -(d * i - f * g), C = d * h - e * g;
        double det = a * A + b * B + c * C;
        return new double[,]
        {
            { A / det, -(b * i - c * h) / det, (b * f - c * e) / det },
            { B / det, (a * i - c * g) / det, -(a * f - c * d) / det },
            { C / det, -(a * h - b * g) / det, (a * e - b * d) / det },
        };
    }

    private static double[] GaussBlur(double[] src, int w, int h, double sigma)
    {
        int r = (int)Math.Ceiling(sigma * 2.5);
        var k = new double[2 * r + 1];
        double sum = 0;
        for (int i = -r; i <= r; i++) { k[i + r] = Math.Exp(-i * i / (2 * sigma * sigma)); sum += k[i + r]; }
        for (int i = 0; i < k.Length; i++) k[i] /= sum;
        var tmp = new double[src.Length];
        var dst = new double[src.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double acc = 0;
                for (int i = -r; i <= r; i++) acc += k[i + r] * src[y * w + Math.Clamp(x + i, 0, w - 1)];
                tmp[y * w + x] = acc;
            }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double acc = 0;
                for (int i = -r; i <= r; i++) acc += k[i + r] * tmp[Math.Clamp(y + i, 0, h - 1) * w + x];
                dst[y * w + x] = acc;
            }
        return dst;
    }
}
