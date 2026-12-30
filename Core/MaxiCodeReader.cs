using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MaxiCodeDecoder.Ups;

namespace MaxiCodeDecoder.Core;

public sealed class ModuleReading
{
    public int Row { get; set; }
    public int Col { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public int Value { get; set; }
    public bool Dark { get; set; }
    public int Bit { get; set; }
    public int Codeword { get; set; }
    public int BitInCodeword { get; set; }
    public string Kind { get; set; } = "data";
    public bool Flipped { get; set; }
}

public sealed class DetectionInfo
{
    public double CenterX { get; set; }
    public double CenterY { get; set; }
    public double ModulePx { get; set; }
    public double RotationDeg { get; set; }
    public bool Mirrored { get; set; }
    public int Threshold { get; set; }
    public int DarkLevel { get; set; }
    public int LightLevel { get; set; }
    public int RaysValid { get; set; }
    public int RaysTotal { get; set; }
    public int FixedMatch { get; set; }
    public int FixedTotal { get; set; } = 20;
    public string Strategy { get; set; } = "";
    public bool Perspective { get; set; }
    public double[][] Corners { get; set; } = Array.Empty<double[]>();
    public double[][][] Rings { get; set; } = Array.Empty<double[][]>();
    public double[][] EdgePoints { get; set; } = Array.Empty<double[]>();
    public double[] Bounds { get; set; } = Array.Empty<double>();
}

public sealed class SymbolResult
{
    public int Index { get; set; }
    public bool Success { get; set; }
    public string Status { get; set; } = "";
    public DetectionInfo Detection { get; set; } = new();
    public List<ModuleReading> Modules { get; set; } = new();
    public SymbolDecodeResult? Decode { get; set; }
    public UpsInfo? Ups { get; set; }
}

public sealed class ReadResult
{
    public int ImageWidth { get; set; }
    public int ImageHeight { get; set; }
    public double ElapsedMs { get; set; }
    public List<SymbolResult> Symbols { get; set; } = new();
    public List<string> Log { get; set; } = new();
    public string? Error { get; set; }
}

public static class MaxiCodeReader
{
    private static readonly (int Row, int Col)[] Mods = MaxiTables.Modules;
    private static readonly double[] SX, SY;
    private static readonly int[][] Neighbours;      // radius 3.6 X – local threshold / local fit window
    private static readonly int[][] NearNeighbours;  // radius 2.1 X – displacement field smoothing
    private static readonly int[] FixedIdx;

    static MaxiCodeReader()
    {
        int n = Mods.Length;
        SX = new double[n]; SY = new double[n];
        for (int i = 0; i < n; i++) (SX[i], SY[i]) = MaxiTables.SymbolCoord(Mods[i].Row, Mods[i].Col);
        Neighbours = new int[n][];
        NearNeighbours = new int[n][];
        for (int i = 0; i < n; i++)
        {
            var l = new List<int>();
            var s = new List<int>();
            for (int j = 0; j < n; j++)
            {
                double dx = SX[i] - SX[j], dy = SY[i] - SY[j], d2 = dx * dx + dy * dy;
                if (d2 <= 3.6 * 3.6) l.Add(j);
                if (d2 <= 2.1 * 2.1) s.Add(j);
            }
            Neighbours[i] = l.ToArray();
            NearNeighbours[i] = s.ToArray();
        }
        FixedIdx = Enumerable.Range(0, n).Where(i => MaxiTables.BitNr[Mods[i].Row, Mods[i].Col] < 0).ToArray();
    }

    private sealed class Attempt
    {
        public int K;
        public bool F;
        public int[] Values = Array.Empty<int>();
        public bool[] Dark = Array.Empty<bool>();
        public int Threshold;
        public int FixedMatch;
        public string Strategy = "";
        public SymbolDecodeResult? Result;
        public double[] P = Array.Empty<double>();
        public double[]? DX, DY;
    }

    public static ReadResult Read(GrayImage img, int maxSymbols = 4)
    {
        var sw = Stopwatch.StartNew();
        var rr = new ReadResult { ImageWidth = img.Width, ImageHeight = img.Height };
        void Log(string stage, string msg) => rr.Log.Add($"{sw.Elapsed.TotalMilliseconds,7:0.0} ms  {stage,-8} {msg}");

        Log("IMAGE", $"{img.Width} × {img.Height} px, 8-bit grayscale");
        var cands = BullseyeFinder.Find(img);
        Log("FINDER", cands.Count == 0
            ? "no bullseye pattern (alternating 11-run D/L ring pattern) found"
            : $"{cands.Count} bullseye candidate(s) from horizontal + vertical run-length scan");

        var failures = new List<SymbolResult>();
        int ci = 0, rejected = 0;
        foreach (var cand in cands)
        {
            ci++;
            if (rr.Symbols.Count >= maxSymbols) break;
            if (rr.Symbols.Any(s => Dist(s.Detection.CenterX, s.Detection.CenterY, cand.X, cand.Y) < 14 * s.Detection.ModulePx)) continue;

            var fit = BullseyeFinder.Refine(img, cand);
            if (fit == null) { rejected++; continue; }
            if (failures.Any(s => Dist(s.Detection.CenterX, s.Detection.CenterY, fit.Cx, fit.Cy) < 2 * s.Detection.ModulePx)) continue;
            Log("FINDER", $"candidate #{ci}: run-length hits {cand.HHits} rows + {cand.VHits} columns at ≈ ({cand.X:0.0}, {cand.Y:0.0})");
            Log("BULLSEYE", $"centre ({fit.Cx:0.00}, {fit.Cy:0.00}) px · {fit.RaysOk}/{fit.RaysTotal} rays agree · module X ≈ {fit.ModulePx:0.000} px · ink {fit.Dark:0} / paper {fit.Light:0}");

            var best = ReadAt(img, fit, (s, m) => Log(s, m));
            var sr = BuildSymbol(fit, best);
            sr.Index = rr.Symbols.Count + 1;
            if (sr.Success)
            {
                rr.Symbols.Add(sr);
                Log("DECODE", $"symbol #{sr.Index}: {sr.Decode!.ModeName}; {sr.Decode.TotalCorrected} codeword error(s) corrected");
            }
            else
            {
                failures.Add(sr);
                Log("DECODE", $"candidate #{ci}: {sr.Status}");
                if (failures.Count >= 4) break;
            }
        }
        if (rejected > 0) Log("FINDER", $"{rejected} candidate(s) rejected – no consistent concentric ring geometry");

        if (rr.Symbols.Count == 0)
        {
            if (failures.Count > 0)
            {
                var f = failures.OrderByDescending(x => x.Decode?.PrimaryOk == true).ThenByDescending(x => x.Detection.FixedMatch).First();
                f.Index = 1;
                rr.Symbols.Add(f);
                rr.Error = f.Status;
            }
            else rr.Error = cands.Count == 0 ? "No MaxiCode bullseye found in the image." : "Bullseye-like patterns found, but none had a consistent MaxiCode ring geometry.";
        }
        rr.ElapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1);
        Log("DONE", rr.Symbols.Count(s => s.Success) + " symbol(s) decoded");
        return rr;
    }

    private static double Dist(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));

    // ---- grid model: x = (a11 sx + a12 sy)/w + tx ; w = 1 + p1 sx + p2 sy ----
    private static (double X, double Y) Map(double[] P, double sx, double sy)
    {
        double w = 1 + P[6] * sx + P[7] * sy;
        return ((P[0] * sx + P[1] * sy) / w + P[4], (P[2] * sx + P[3] * sy) / w + P[5]);
    }

    private static (double, double) Orient(int k, bool f, double sx, double sy)
    {
        if (f) sy = -sy;
        double a = k * Math.PI / 3, c = Math.Cos(a), s = Math.Sin(a);
        return (sx * c - sy * s, sx * s + sy * c);
    }

    // midpoints between a module centre and its 6 neighbours = hexagon borders
    private static readonly (double, double)[] EdgeProbe =
        { (0.5, 0), (-0.5, 0), (0.25, 0.4330), (-0.25, 0.4330), (0.25, -0.4330), (-0.25, -0.4330) };

    [ThreadStatic] private static float[]? _grad;
    [ThreadStatic] private static int _gw, _gh;

    /// <summary>Sobel gradient magnitude of the image, used for the lattice alignment score.</summary>
    private static void SetGradient(GrayImage img)
    {
        int w = img.Width, h = img.Height;
        var g = new float[w * h];
        var p = img.Pix;
        for (int y = 1; y < h - 1; y++)
            for (int x = 1; x < w - 1; x++)
            {
                int i = y * w + x;
                int gx = p[i - w + 1] + 2 * p[i + 1] + p[i + w + 1] - p[i - w - 1] - 2 * p[i - 1] - p[i + w - 1];
                int gy = p[i + w - 1] + 2 * p[i + w] + p[i + w + 1] - p[i - w - 1] - 2 * p[i - w] - p[i - w + 1];
                g[i] = MathF.Sqrt(gx * gx + gy * gy);
            }
        _grad = g; _gw = w; _gh = h;
    }

    private static double Grad(double x, double y)
    {
        double fx = x - 0.5, fy = y - 0.5;
        int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
        if (x0 < 0 || y0 < 0 || x0 + 1 >= _gw || y0 + 1 >= _gh) return 0;
        double ax = fx - x0, ay = fy - y0;
        int i = y0 * _gw + x0;
        var g = _grad!;
        return (g[i] * (1 - ax) + g[i + 1] * ax) * (1 - ay) + (g[i + _gw] * (1 - ax) + g[i + _gw + 1] * ax) * ay;
    }

    /// <summary>Lattice alignment score: gradient on hexagon borders minus gradient at module centres.</summary>
    private static double Score(GrayImage img, double[] P, int stride = 1) => ScoreAt(img, P, SX, SY, null, null, stride);
    [ThreadStatic] private static double _bx, _by, _i11, _i12, _i21, _i22, _br2;
    [ThreadStatic] private static bool _bOn;

    /// <summary>Masks the measured finder (bullseye) so lattice hypotheses are not rewarded for landing on its rings.</summary>
    private static void SetFinderMask(BullseyeFit? f)
    {
        _bOn = f != null;
        if (f == null) return;
        double det = f.M11 * f.M22 - f.M12 * f.M21;
        _i11 = f.M22 / det; _i12 = -f.M12 / det; _i21 = -f.M21 / det; _i22 = f.M11 / det;
        _bx = f.Cx; _by = f.Cy;
        _br2 = (4.5 * 1.12) * (4.5 * 1.12);
    }

    private static bool InFinder(double x, double y)
    {
        if (!_bOn) return false;
        double dx = x - _bx, dy = y - _by;
        double u = _i11 * dx + _i12 * dy, v = _i21 * dx + _i22 * dy;
        return u * u + v * v < _br2;
    }

    private static double ScoreAt(GrayImage img, double[] P, double[] gx, double[] gy, double[]? dx, double[]? dy, int stride = 1)
    {
        double sum = 0;
        int n = gx.Length, cnt = 0;
        for (int i = 0; i < n; i += stride)
        {
            double bx = gx[i] + (dx?[i] ?? 0), by = gy[i] + (dy?[i] ?? 0);
            sum += ModuleEdgeScore(P, bx, by, out bool skip);
            if (!skip) cnt++;
        }
        return cnt < 50 ? double.NegativeInfinity : sum / cnt;
    }

    private static double ModuleEdgeScore(double[] P, double bx, double by, out bool skip)
    {
        var (cx0, cy0) = Map(P, bx, by);
        skip = InFinder(cx0, cy0);
        if (skip) return 0;
        double e = 0;
        foreach (var (ox, oy) in EdgeProbe)
        {
            var (x, y) = Map(P, bx + ox, by + oy);
            e += Grad(x, y);
        }
        return e / EdgeProbe.Length - Grad(cx0, cy0);
    }
    /// <summary>Brute-force lattice search: rotation (mod 60°) × scale × row/column aspect → distinct best seeds.</summary>
    private static List<double[]> CoarseSeeds(GrayImage img, BullseyeFit f, int count)
    {
        var all = new List<(double Score, double S, double Th, double Asp, double[] P)>();
        foreach (double asp in new[] { 0.92, 0.96, 1.0, 1.04, 1.08 })
            for (int si = 0; si <= 24; si++)
            {
                double s = 0.70 + 0.03 * si;
                for (int ti = 0; ti < 60; ti++)
                {
                    double th = ti * Math.PI / 180, c = Math.Cos(th), sn = Math.Sin(th);
                    var P = new[]
                    {
                        s * (f.M11 * c + f.M12 * sn), s * asp * (-f.M11 * sn + f.M12 * c),
                        s * (f.M21 * c + f.M22 * sn), s * asp * (-f.M21 * sn + f.M22 * c),
                        f.Cx, f.Cy, 0, 0,
                    };
                    all.Add((Score(img, P, 2), s, ti, asp, P));
                }
            }
        if (BullseyeFinder.Trace != null)
        {
            foreach (var c in all.OrderByDescending(x => x.Score).Take(8))
                BullseyeFinder.Trace($"seed s={c.S:0.00} th={c.Th} asp={c.Asp:0.00} score={c.Score:0}");
            for (double s0 = 0.70; s0 < 1.43; s0 += 0.06)
            {
                var b = all.Where(x => Math.Abs(x.S - s0) < 0.031).OrderByDescending(x => x.Score).First();
                BullseyeFinder.Trace($"  best@s={b.S:0.00}: th={b.Th} asp={b.Asp:0.00} score={b.Score:0}");
            }
        }
        var picked = new List<(double Score, double S, double Th, double Asp, double[] P)>();
        foreach (var c in all.OrderByDescending(x => x.Score))
        {
            bool near = picked.Any(p =>
            {
                double dt = Math.Abs(p.Th - c.Th) % 60;
                dt = Math.Min(dt, 60 - dt);
                return Math.Abs(p.S - c.S) < 0.07 && dt < 5 && Math.Abs(p.Asp - c.Asp) < 0.05;
            });
            if (near) continue;
            picked.Add(c);
            if (picked.Count >= count) break;
        }
        return picked.Select(p => p.P).ToList();
    }

    /// <summary>Best number of matching fixed orientation modules over all 12 orientations.</summary>
    private static int BestFixedMatch(GrayImage img, double[] P)
    {
        var all = ReadValues(img, P, 0, false, null, null);
        int t = OtsuValues(all);
        int best = 0;
        for (int k = 0; k < 6; k++)
            foreach (bool f in new[] { false, true })
            {
                int m = 0;
                foreach (int i in FixedIdx)
                {
                    var (gx, gy) = Orient(k, f, SX[i], SY[i]);
                    var (x, y) = Map(P, gx, gy);
                    bool dark = img.Sample(x, y) <= t;
                    if ((MaxiTables.BitNr[Mods[i].Row, Mods[i].Col] == MaxiTables.FixedDark) == dark) m++;
                }
                best = Math.Max(best, m);
            }
        return best;
    }

    private static double[] RefineFit(GrayImage img, double[] start, double modulePx, bool perspective, bool fast = false)
    {
        var P = (double[])start.Clone();
        int np = perspective ? 8 : 6;
        int stride = fast ? 3 : 1;
        double sA = 0.01 * modulePx;
        var steps = new[] { sA, sA, sA, sA, 0.12 * modulePx, 0.12 * modulePx, 1.5e-3, 1.5e-3 };
        double best = Score(img, P, stride);
        int halvings = 0, maxHalvings = fast ? 5 : 7;
        for (int iter = 0; iter < 400 && halvings < maxHalvings; iter++)
        {
            bool improved = false;
            for (int k = 0; k < np; k++)
            {
                foreach (int sign in new[] { 1, -1 })
                {
                    double old = P[k];
                    P[k] = old + sign * steps[k];
                    double sc = Score(img, P, stride);
                    if (sc > best) { best = sc; improved = true; break; }
                    P[k] = old;
                }
            }
            if (!improved)
            {
                for (int k = 0; k < 8; k++) steps[k] /= 2;
                halvings++;
            }
        }
        return P;
    }

    /// <summary>Smooth cubic warp (anchored at the bullseye) for curved labels / lens distortion.</summary>
    private static (double[] DX, double[] DY) WarpRefine(GrayImage img, double[] P, int k, bool f)
    {
        int n = SX.Length;
        var gx = new double[n];
        var gy = new double[n];
        for (int i = 0; i < n; i++) (gx[i], gy[i]) = Orient(k, f, SX[i], SY[i]);
        var basis = new double[n][];
        for (int i = 0; i < n; i++)
        {
            double u = gx[i] / 15, v = gy[i] / 14;
            basis[i] = new[] { u * u, u * v, v * v, u * u * u, u * u * v, u * v * v, v * v * v };
        }
        int nb = 7;
        var c = new double[2 * nb];
        var DX = new double[n];
        var DY = new double[n];

        void Apply()
        {
            for (int i = 0; i < n; i++)
            {
                double ax = 0, ay = 0;
                for (int q = 0; q < nb; q++) { ax += c[q] * basis[i][q]; ay += c[nb + q] * basis[i][q]; }
                DX[i] = ax; DY[i] = ay;
            }
        }

        double Sc()
        {
            Apply();
            return ScoreAt(img, P, gx, gy, DX, DY);
        }

        double best = Sc(), step = 0.4;
        for (int round = 0; round < 7; round++, step /= 2)
        {
            bool improved = true;
            for (int guard = 0; improved && guard < 20; guard++)
            {
                improved = false;
                for (int q = 0; q < 2 * nb; q++)
                    foreach (int sign in new[] { 1, -1 })
                    {
                        double old = c[q];
                        c[q] = old + sign * step;
                        double sc = Sc();
                        if (sc > best) { best = sc; improved = true; break; }
                        c[q] = old;
                    }
            }
        }
        Apply();
        return (DX, DY);
    }

    /// <summary>Elastic grid: per-module displacement field following paper curvature / lens distortion.</summary>
    private static (double[] DX, double[] DY) ElasticRefine(GrayImage img, double[] P, int k, bool f, double[] initX, double[] initY)
    {
        int n = SX.Length;
        var gx = new double[n];
        var gy = new double[n];
        for (int i = 0; i < n; i++) (gx[i], gy[i]) = Orient(k, f, SX[i], SY[i]);
        var DX = (double[])initX.Clone();
        var DY = (double[])initY.Clone();
        var bx = new double[n];
        var by = new double[n];
        var gain = new double[n];

        double LocalVar(int i, double ox, double oy)
        {
            double sum = 0;
            int cnt = 0;
            foreach (int j in Neighbours[i])
            {
                sum += ModuleEdgeScore(P, gx[j] + DX[j] + ox, gy[j] + DY[j] + oy, out bool skip);
                if (!skip) cnt++;
            }
            return cnt == 0 ? 0 : sum / cnt;
        }
        foreach (double range in new[] { 0.3, 0.16, 0.08 })
        {
            for (int i = 0; i < n; i++)
            {
                double v0 = LocalVar(i, 0, 0), best = v0, ox = 0, oy = 0;
                for (int a = -2; a <= 2; a++)
                    for (int b = -2; b <= 2; b++)
                    {
                        if (a == 0 && b == 0) continue;
                        double tx = a * range / 2, ty = b * range / 2;
                        double v = LocalVar(i, tx, ty);
                        if (v > best) { best = v; ox = tx; oy = ty; }
                    }
                bx[i] = ox; by[i] = oy; gain[i] = best - v0;
            }
            var nx = new double[n];
            var ny = new double[n];
            for (int i = 0; i < n; i++)
            {
                double sw = 0, sxv = 0, syv = 0;
                foreach (int j in NearNeighbours[i])
                {
                    double w = gain[j] + 1.0;
                    sw += w; sxv += w * bx[j]; syv += w * by[j];
                }
                nx[i] = DX[i] + sxv / sw;
                ny[i] = DY[i] + syv / sw;
                double ddx = nx[i] - initX[i], ddy = ny[i] - initY[i], dl = Math.Sqrt(ddx * ddx + ddy * ddy);
                if (dl > 0.45) { nx[i] = initX[i] + ddx * 0.45 / dl; ny[i] = initY[i] + ddy * 0.45 / dl; }
            }
            DX = nx; DY = ny;
        }
        return (DX, DY);
    }

    private static readonly (double, double)[] SampleOffsets =
        { (0, 0), (0.2, 0), (-0.2, 0), (0.1, 0.1732), (-0.1, 0.1732), (0.1, -0.1732), (-0.1, -0.1732) };

    private static int[] ReadValues(GrayImage img, double[] P, int k, bool f, double[]? dx, double[]? dy)
    {
        int n = SX.Length;
        var vals = new int[n];
        for (int i = 0; i < n; i++)
        {
            var (gx, gy) = Orient(k, f, SX[i], SY[i]);
            if (dx != null) { gx += dx[i]; gy += dy![i]; }
            double acc = 0;
            foreach (var (ox, oy) in SampleOffsets)
            {
                var (x, y) = Map(P, gx + ox, gy + oy);
                acc += img.Sample(x, y);
            }
            vals[i] = (int)Math.Round(acc / SampleOffsets.Length);
        }
        return vals;
    }

    private static int OtsuValues(int[] vals)
    {
        var hist = new int[256];
        foreach (int v in vals) hist[Math.Clamp(v, 0, 255)]++;
        return BullseyeFinder.Otsu(hist, vals.Length);
    }

    private static bool[] LocalThreshold(int[] vals, int global)
    {
        int n = vals.Length;
        var lo = vals.Where(v => v <= global).DefaultIfEmpty(0).Average();
        var hi = vals.Where(v => v > global).DefaultIfEmpty(255).Average();
        double contrast = hi - lo;
        var dark = new bool[n];
        var buf = new List<int>(64);
        for (int i = 0; i < n; i++)
        {
            buf.Clear();
            foreach (int j in Neighbours[i]) buf.Add(vals[j]);
            buf.Sort();
            int third = Math.Max(1, buf.Count / 3);
            double l = 0, h = 0;
            for (int q = 0; q < third; q++) { l += buf[q]; h += buf[buf.Count - 1 - q]; }
            l /= third; h /= third;
            double t = h - l > 0.4 * contrast ? (l + h) / 2 : global + 0.5;
            dark[i] = vals[i] < t;
        }
        return dark;
    }

    private static int FixedMatch(bool[] dark)
    {
        int m = 0;
        foreach (int i in FixedIdx)
        {
            int b = MaxiTables.BitNr[Mods[i].Row, Mods[i].Col];
            if ((b == MaxiTables.FixedDark) == dark[i]) m++;
        }
        return m;
    }

    private static SymbolDecodeResult DecodeDark(bool[] dark)
    {
        var grid = new bool[MaxiTables.Rows, MaxiTables.Cols];
        for (int i = 0; i < Mods.Length; i++) grid[Mods[i].Row, Mods[i].Col] = dark[i];
        return SymbolDecoder.Decode(grid);
    }

    private static double Rank(Attempt a) => (a.Result?.Ok == true ? 100000 : 0) + (a.Result?.PrimaryOk == true ? 1000 : 0) + a.FixedMatch;

    /// <summary>Reads one orientation with global and local thresholds; returns the better attempt.</summary>
    private static Attempt ReadOrientation(GrayImage img, double[] P, int k, bool f, double[]? dx, double[]? dy, string label)
    {
        var vals = ReadValues(img, P, k, f, dx, dy);
        int t = OtsuValues(vals);
        var dark = vals.Select(v => v <= t).ToArray();
        var a = new Attempt { K = k, F = f, Values = vals, Threshold = t, Dark = dark, FixedMatch = FixedMatch(dark), Strategy = label + " · global threshold", P = P, DX = dx, DY = dy };
        a.Result = DecodeDark(dark);
        if (a.Result.Ok) return a;
        var dark2 = LocalThreshold(vals, t);
        var b = new Attempt { K = k, F = f, Values = vals, Threshold = t, Dark = dark2, FixedMatch = FixedMatch(dark2), Strategy = label + " · local adaptive threshold", P = P, DX = dx, DY = dy };
        b.Result = DecodeDark(dark2);
        return Rank(b) > Rank(a) ? b : a;
    }

    private static List<Attempt> AllOrientations(GrayImage img, double[] P, string label, Action<string, string> log)
    {
        var list = new List<Attempt>();
        for (int k = 0; k < 6; k++)
            foreach (bool f in new[] { false, true })
            {
                var vals = ReadValues(img, P, k, f, null, null);
                int t = OtsuValues(vals);
                var dark = vals.Select(v => v <= t).ToArray();
                list.Add(new Attempt { K = k, F = f, Values = vals, Threshold = t, Dark = dark, FixedMatch = FixedMatch(dark), P = P });
            }
        list = list.OrderByDescending(a => a.FixedMatch).ToList();
        var top = list[0];
        log("ORIENT", $"{label}: 12 orientations tested – best {top.K * 60}°{(top.F ? " mirrored" : "")} with {top.FixedMatch}/20 orientation modules matching");
        var result = new List<Attempt>();
        foreach (var a in list)
        {
            var r = ReadOrientation(img, P, a.K, a.F, null, null, label);
            result.Add(r);
            if (r.Result!.Ok) break;
        }
        return result.OrderByDescending(Rank).ToList();
    }

    private static Attempt ReadAt(GrayImage img, BullseyeFit fit, Action<string, string> log)
    {
        SetFinderMask(fit);
        SetGradient(img);
        var seeds = CoarseSeeds(img, fit, 8);
        var ranked = seeds
            .Select(s => RefineFit(img, s, fit.ModulePx, false, fast: true))
            .Select(P => (P, Fixed: BestFixedMatch(img, P), Score: Score(img, P)))
            .OrderByDescending(x => x.Fixed).ThenByDescending(x => x.Score)
            .ToList();
        log("GRID", $"hex-lattice search (rotation 0–60° × scale 0.70–1.42 × aspect ±8%): {ranked.Count} distinct lattice hypotheses; "
            + "orientation modules matched: " + string.Join(", ", ranked.Select(r => $"{r.Fixed}/20")));

        Attempt? best = null;
        int hyp = 0;
        foreach (var r in ranked.Take(3))
        {
            hyp++;
            double px = Math.Sqrt(Math.Abs(r.P[0] * r.P[3] - r.P[1] * r.P[2]));
            log("GRID", $"hypothesis {hyp}: module pitch {px:0.00} px, {r.Fixed}/20 orientation modules");
            var a = ReadFrom(img, fit, r.P, log);
            if (a.Result!.Ok) return a;
            if (best == null || Rank(a) > Rank(best)) best = a;
        }
        return best!;
    }

    private static Attempt ReadFrom(GrayImage img, BullseyeFit fit, double[] P0, Action<string, string> log)
    {
        var P1 = RefineFit(img, P0, fit.ModulePx, false);
        log("GRID", $"affine refinement: alignment score {Score(img, P1):0}");
        var A = AllOrientations(img, P1, "affine grid", log);
        if (A[0].Result!.Ok) return A[0];
        log("RS", $"affine grid: {A[0].Result!.Error}");

        var P2 = RefineFit(img, P1, fit.ModulePx, true);
        log("GRID", $"perspective refinement: alignment score {Score(img, P2):0}");
        var B = AllOrientations(img, P2, "perspective grid", log);
        if (B[0].Result!.Ok) return B[0];
        log("RS", $"perspective grid: {B[0].Result!.Error}");

        var best = Rank(B[0]) >= Rank(A[0]) ? B[0] : A[0];
        var tried = new HashSet<(int, bool)>();
        foreach (var cand in B.Concat(A).OrderByDescending(Rank))
        {
            if (!tried.Add((cand.K, cand.F)) || tried.Count > 2) continue;
            string o = $"{cand.K * 60}°{(cand.F ? " mirrored" : "")}";
            var (wx, wy) = WarpRefine(img, cand.P, cand.K, cand.F);
            double maxW = wx.Zip(wy, (a, b) => Math.Sqrt(a * a + b * b)).Max();
            log("GRID", $"curved-surface warp ({o}): smooth cubic correction up to {maxW:0.00} X at the symbol edge");
            var w = ReadOrientation(img, cand.P, cand.K, cand.F, wx, wy, "warped grid");
            if (w.Result!.Ok) return w;
            log("RS", $"warped grid: {w.Result.Error}");
            if (Rank(w) > Rank(best)) best = w;

            var (dx, dy) = ElasticRefine(img, cand.P, cand.K, cand.F, wx, wy);
            double maxD = dx.Zip(dy, (a, b) => Math.Sqrt(a * a + b * b)).Max();
            log("GRID", $"elastic grid ({o}): local displacement up to {maxD:0.00} X");
            var e = ReadOrientation(img, cand.P, cand.K, cand.F, dx, dy, "elastic grid");
            if (e.Result!.Ok) return e;
            log("RS", $"elastic grid: {e.Result.Error}");
            if (Rank(e) > Rank(best)) best = e;
        }
        return best;
    }

    private static SymbolResult BuildSymbol(BullseyeFit fit, Attempt a)
    {
        var res = a.Result!;
        var sr = new SymbolResult { Success = res.Ok, Decode = res };
        sr.Status = res.Ok
            ? (res.TotalCorrected == 0 ? "Decoded – no errors" : $"Decoded – {res.TotalCorrected} codeword error(s) corrected by Reed-Solomon")
            : (res.Error ?? "Decode failed");

        var corrected = res.PrimaryOk ? SymbolDecoder.WriteModules(res.Codewords) : null;
        for (int i = 0; i < Mods.Length; i++)
        {
            var (r, c) = Mods[i];
            var (gx, gy) = Orient(a.K, a.F, SX[i], SY[i]);
            if (a.DX != null) { gx += a.DX[i]; gy += a.DY![i]; }
            var (x, y) = Map(a.P, gx, gy);
            int bit = MaxiTables.BitNr[r, c];
            var m = new ModuleReading
            {
                Row = r, Col = c, X = Math.Round(x, 2), Y = Math.Round(y, 2), Value = a.Values[i], Dark = a.Dark[i], Bit = bit,
                Codeword = bit >= 0 ? bit / 6 : -1, BitInCodeword = bit >= 0 ? 5 - bit % 6 : -1,
                Kind = bit >= 0 ? "data" : bit == MaxiTables.FixedDark ? "fixed-dark" : "fixed-light",
            };
            if (bit >= 0 && corrected != null) m.Flipped = corrected[r, c] != a.Dark[i];
            else if (bit < 0) m.Flipped = (bit == MaxiTables.FixedDark) != a.Dark[i];
            sr.Modules.Add(m);
        }

        var d = sr.Detection;
        d.CenterX = Math.Round(fit.Cx, 2); d.CenterY = Math.Round(fit.Cy, 2);
        var (ux, uy) = Orient(a.K, a.F, 1, 0);
        var (vx, vy) = Orient(a.K, a.F, 0, 1);
        var o = Map(a.P, 0, 0);
        var pu = Map(a.P, ux, uy);
        var pv = Map(a.P, vx, vy);
        double ex = pu.X - o.X, ey = pu.Y - o.Y, fx = pv.X - o.X, fy = pv.Y - o.Y;
        d.ModulePx = Math.Round(Math.Sqrt(Math.Abs(ex * fy - ey * fx)), 3);
        d.RotationDeg = Math.Round(((Math.Atan2(ey, ex) * 180 / Math.PI) + 360) % 360, 1);
        d.Mirrored = ex * fy - ey * fx < 0;
        d.Threshold = a.Threshold;
        d.DarkLevel = (int)fit.Dark; d.LightLevel = (int)fit.Light;
        d.RaysValid = fit.RaysOk; d.RaysTotal = fit.RaysTotal;
        d.FixedMatch = a.FixedMatch;
        d.Strategy = a.Strategy;
        d.Perspective = Math.Abs(a.P[6]) + Math.Abs(a.P[7]) > 1e-9 || a.DX != null;

        double hy = 16 * MaxiTables.RowStep + 0.6;
        var corners = new[] { (-14.6, -hy), (15.6, -hy), (15.6, hy), (-14.6, hy) };
        d.Corners = corners.Select(p =>
        {
            var (gx, gy) = Orient(a.K, a.F, p.Item1, p.Item2);
            var (x, y) = Map(a.P, gx, gy);
            return new[] { Math.Round(x, 2), Math.Round(y, 2) };
        }).ToArray();
        var allX = sr.Modules.Select(m => m.X).Concat(d.Corners.Select(c => c[0])).ToList();
        var allY = sr.Modules.Select(m => m.Y).Concat(d.Corners.Select(c => c[1])).ToList();
        d.Bounds = new[] { allX.Min(), allY.Min(), allX.Max(), allY.Max() };

        var radii = fit.RingRadii.Length == 4 ? fit.RingRadii : new[] { MaxiTables.RingMids[0], MaxiTables.RingMids[1], MaxiTables.RingMids[2], 4.5 };
        d.Rings = radii.Select(R => Enumerable.Range(0, 72).Select(t =>
        {
            double ang = t * Math.PI / 36, sx = R * Math.Cos(ang), sy = R * Math.Sin(ang);
            return new[] { Math.Round(fit.Cx + fit.M11 * sx + fit.M12 * sy, 2), Math.Round(fit.Cy + fit.M21 * sx + fit.M22 * sy, 2) };
        }).ToArray()).ToArray();
        d.EdgePoints = fit.EdgePoints.ToArray();

        if (res.Message != null) sr.Ups = UpsParser.Parse(res.Message);
        return sr;
    }
}
