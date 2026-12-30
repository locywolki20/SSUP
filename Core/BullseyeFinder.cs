using System;
using System.Collections.Generic;
using System.Linq;

namespace MaxiCodeDecoder.Core;

public sealed class BullseyeCandidate
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Module { get; set; }
    public int HHits { get; set; }
    public int VHits { get; set; }
    public int Hits => HHits + VHits;
    public int Directions { get; set; }
}

public sealed class BullseyeFit
{
    public double Cx, Cy;
    public double M11, M12, M21, M22;   // maps finder units (X) to pixels, up to rotation
    public double ModulePx;
    public double Threshold, Dark, Light;
    public int RaysOk, RaysTotal;
    public List<double[]> EdgePoints = new();
    public double[] RingRadii = Array.Empty<double>();
}

/// <summary>Locates the MaxiCode finder (bullseye) – three concentric dark rings.</summary>
public static class BullseyeFinder
{
    public static Action<string>? Trace;

    private readonly record struct Hit(double X, double Y, double Module, bool Horizontal);

    public static List<BullseyeCandidate> Find(GrayImage img)
    {
        var hits = new List<Hit>();
        int minDim = Math.Min(img.Width, img.Height);
        int win = Math.Clamp(minDim / 8, 21, 301) | 1;
        foreach (var bin in new[] { AdaptiveBinarize(img, win), OtsuBinarize(img), AdaptiveBinarize(img, Math.Max(15, win / 3) | 1) })
        {
            Scan(bin, img.Width, img.Height, true, hits);
            Scan(bin, img.Width, img.Height, false, hits);
        }
        var cands = Cluster(hits);
        foreach (var c in cands) c.Directions = VerifyDirections(img, c);
        // tiny / noisy symbols: the run-length centre can be off by a ring – search locally for the true centre
        foreach (var c in cands.Where(c => c.Directions < 6).OrderByDescending(c => c.Hits).Take(8))
        {
            double step = Math.Max(0.5, c.Module / 4), x0 = c.X, y0 = c.Y;
            int best = c.Directions;
            for (double dy = -1.6 * c.Module; dy <= 1.6 * c.Module; dy += step)
                for (double dx = -1.6 * c.Module; dx <= 1.6 * c.Module; dx += step)
                {
                    var t = new BullseyeCandidate { X = x0 + dx, Y = y0 + dy, Module = c.Module };
                    int d = VerifyDirections(img, t);
                    if (d > best) { best = d; c.X = t.X; c.Y = t.Y; }
                }
            c.Directions = best;
        }
        if (Trace != null)
            foreach (var c in cands.OrderByDescending(c => c.Hits).Take(8))
                Trace($"cand ({c.X:0.0},{c.Y:0.0}) m={c.Module:0.00} hits {c.HHits}/{c.VHits} dirs {c.Directions}");
        return cands
            .OrderByDescending(c => c.Directions)
            .ThenByDescending(c => 3 * Math.Min(c.HHits, c.VHits) + c.Hits)
            .Where(c => c.Directions >= 3)
            .Take(20)
            .ToList();
    }

    /// <summary>Counts in how many of 8 directions the 11-run ring pattern is seen through the candidate centre.</summary>
    private static int VerifyDirections(GrayImage img, BullseyeCandidate c)
    {
        double X = c.Module;
        var vals = new List<double>();
        double st = Math.Max(1.0, X / 2);
        for (double dy = -5 * X; dy <= 5 * X; dy += st)
            for (double dx = -5 * X; dx <= 5 * X; dx += st)
                if (dx * dx + dy * dy <= 25 * X * X) vals.Add(img.Sample(c.X + dx, c.Y + dy));
        if (vals.Count < 10) return 0;
        vals.Sort();
        double lo = vals[(int)(vals.Count * 0.05)], hi = vals[(int)(vals.Count * 0.95)];
        if (hi - lo < 20) return 0;
        double T = (lo + hi) / 2, h = 0.1 * (hi - lo);
        const double step = 0.5;
        int half = (int)Math.Ceiling(7.5 * X / step);
        var dark = new bool[2 * half + 1];
        var runs = new List<(int Start, int Len, bool Dark)>();
        int pass = 0;
        for (int d = 0; d < 8; d++)
        {
            double a = d * Math.PI / 8, ux = Math.Cos(a), uy = Math.Sin(a);
            bool state = false;
            for (int i = -half; i <= half; i++)
            {
                double v = Smooth(img, c.X + i * step * ux, c.Y + i * step * uy, -uy, ux);
                if (i == -half) state = v < T;
                else if (state && v > T + h) state = false;
                else if (!state && v < T - h) state = true;
                dark[i + half] = state;
            }
            runs.Clear();
            int s = 0;
            for (int i = 1; i <= dark.Length; i++)
                if (i == dark.Length || dark[i] != dark[s]) { runs.Add((s, i - s, dark[s])); s = i; }
            int ci = runs.FindIndex(r => r.Start <= half && half < r.Start + r.Len);
            if (ci < 5 || ci + 5 >= runs.Count || runs[ci].Dark) continue;
            var lens = new double[11];
            for (int k = 0; k < 11; k++) lens[k] = runs[ci - 5 + k].Len * step;
            if (CheckPattern(lens, out _)) pass++;
        }
        return pass;
    }

    /// <summary>3-tap average across the scan direction (noise suppression).</summary>
    private static double Smooth(GrayImage img, double x, double y, double nx, double ny)
        => (img.Sample(x, y) * 2 + img.Sample(x + 0.6 * nx, y + 0.6 * ny) + img.Sample(x - 0.6 * nx, y - 0.6 * ny)) / 4;

    private static bool[] AdaptiveBinarize(GrayImage img, int win)
    {
        int W = img.Width, H = img.Height, W1 = W + 1;
        var ii = new long[(W + 1) * (H + 1)];
        for (int y = 0; y < H; y++)
        {
            long row = 0;
            for (int x = 0; x < W; x++)
            {
                row += img.Pix[y * W + x];
                ii[(y + 1) * W1 + x + 1] = ii[y * W1 + x + 1] + row;
            }
        }
        int half = win / 2;
        var bin = new bool[W * H];
        for (int y = 0; y < H; y++)
        {
            int y0 = Math.Max(0, y - half), y1 = Math.Min(H, y + half + 1);
            for (int x = 0; x < W; x++)
            {
                int x0 = Math.Max(0, x - half), x1 = Math.Min(W, x + half + 1);
                long sum = ii[y1 * W1 + x1] - ii[y0 * W1 + x1] - ii[y1 * W1 + x0] + ii[y0 * W1 + x0];
                long cnt = (long)(x1 - x0) * (y1 - y0);
                bin[y * W + x] = img.Pix[y * W + x] * cnt * 100 < sum * 92;
            }
        }
        return bin;
    }

    private static bool[] OtsuBinarize(GrayImage img)
    {
        var hist = new int[256];
        foreach (byte b in img.Pix) hist[b]++;
        int t = Otsu(hist, img.Pix.Length);
        var bin = new bool[img.Pix.Length];
        for (int i = 0; i < bin.Length; i++) bin[i] = img.Pix[i] <= t;
        return bin;
    }

    public static int Otsu(int[] hist, int total)
    {
        double sum = 0;
        for (int i = 0; i < 256; i++) sum += i * (double)hist[i];
        double sumB = 0, wB = 0, best = -1;
        int t = 127;
        for (int i = 0; i < 256; i++)
        {
            wB += hist[i];
            if (wB == 0) continue;
            double wF = total - wB;
            if (wF == 0) break;
            sumB += i * (double)hist[i];
            double mB = sumB / wB, mF = (sum - sumB) / wF;
            double between = wB * wF * (mB - mF) * (mB - mF);
            if (between > best) { best = between; t = i; }
        }
        return t;
    }

    private static void Scan(bool[] bin, int W, int H, bool horiz, List<Hit> hits)
    {
        int lines = horiz ? H : W, L = horiz ? W : H;
        var rs = new int[L + 1];
        var rl = new int[L + 1];
        var rd = new bool[L + 1];
        var buf = new double[11];
        for (int line = 0; line < lines; line++)
        {
            int n = 0, s = 0;
            bool cur = horiz ? bin[line * W] : bin[line];
            for (int i = 1; i <= L; i++)
            {
                bool v = i < L ? (horiz ? bin[line * W + i] : bin[i * W + line]) : !cur;
                if (v != cur)
                {
                    rs[n] = s; rl[n] = i - s; rd[n] = cur; n++;
                    s = i; cur = v;
                }
            }
            for (int i = 0; i + 10 < n; i++)
            {
                if (!rd[i]) continue;
                for (int k = 0; k < 11; k++) buf[k] = rl[i + k];
                if (!CheckPattern(buf, out double module)) continue;
                double c = rs[i + 5] + rl[i + 5] / 2.0;
                hits.Add(horiz ? new Hit(c, line + 0.5, module, true) : new Hit(line + 0.5, c, module, false));
            }
        }
    }

    private static bool CheckPattern(double[] r, out double module)
    {
        double total = 0, other = 0;
        for (int k = 0; k < 11; k++) total += r[k];
        module = total / 9.0;
        other = total - r[5];
        double m = other / 10;
        if (m < 1.0) return false;
        for (int k = 0; k < 11; k++)
        {
            if (k == 5) continue;
            if (r[k] < 0.35 * m - 0.5 || r[k] > 2.0 * m + 1) return false;
        }
        double c = r[5];
        if (c < 1.05 * m - 0.5 || c > 4.5 * m + 1) return false;
        double lightMax = Math.Max(Math.Max(r[1], r[3]), Math.Max(r[7], r[9]));
        if (c + 1 < lightMax || c + 0.5 < 1.1 * (r[1] + r[3] + r[7] + r[9]) / 4) return false;
        foreach (int k in new[] { 0, 1, 2, 3, 6, 7, 8, 9 })
        {
            double s = r[k] + r[k + 1];
            if (Math.Abs(s - 2 * m) > 0.4 * 2 * m + 1) return false;
        }
        double left = 0, right = 0;
        for (int k = 0; k < 5; k++) { left += r[k]; right += r[6 + k]; }
        return Math.Abs(left - right) <= 0.22 * Math.Max(left, right) + 1;
    }

    private static List<BullseyeCandidate> Cluster(List<Hit> hits)
    {
        var groups = new List<List<Hit>>();
        var centers = new List<(double x, double y, double m)>();
        double maxM = hits.Count > 0 ? hits.Max(h => h.Module) : 1;
        double cell = Math.Clamp(4.5 * maxM, 8, 400);
        var grid = new Dictionary<(int, int), List<int>>();
        foreach (var h in hits)
        {
            int found = -1;
            int gx = (int)Math.Floor(h.X / cell), gy = (int)Math.Floor(h.Y / cell);
            for (int ax = gx - 1; ax <= gx + 1 && found < 0; ax++)
                for (int ay = gy - 1; ay <= gy + 1 && found < 0; ay++)
                {
                    if (!grid.TryGetValue((ax, ay), out var lst)) continue;
                    foreach (int g in lst)
                    {
                        var c = centers[g];
                        double r = 2.0 * Math.Max(c.m, h.Module);
                        if (Math.Abs(c.x - h.X) < r && Math.Abs(c.y - h.Y) < r) { found = g; break; }
                    }
                }
            if (found < 0)
            {
                groups.Add(new List<Hit> { h });
                centers.Add((h.X, h.Y, h.Module));
                if (!grid.TryGetValue((gx, gy), out var l2)) grid[(gx, gy)] = l2 = new List<int>();
                l2.Add(groups.Count - 1);
            }
            else
            {
                var gl = groups[found];
                gl.Add(h);
                var c = centers[found];
                int n = gl.Count;
                centers[found] = (c.x + (h.X - c.x) / n, c.y + (h.Y - c.y) / n, c.m + (h.Module - c.m) / n);
            }
        }

        var cands = new List<BullseyeCandidate>();
        foreach (var g in groups)
        {
            var hs = g.Where(h => h.Horizontal).ToList();
            var vs = g.Where(h => !h.Horizontal).ToList();
            double x = hs.Count > 0 ? Median(hs.Select(h => h.X)) : g.Average(h => h.X);
            double y = vs.Count > 0 ? Median(vs.Select(h => h.Y)) : g.Average(h => h.Y);
            cands.Add(new BullseyeCandidate { X = x, Y = y, Module = Median(g.Select(h => h.Module)), HHits = hs.Count, VHits = vs.Count });
        }
        return cands;
    }

    public static double Median(IEnumerable<double> values)
    {
        var a = values.OrderBy(v => v).ToArray();
        if (a.Length == 0) return 0;
        return a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2;
    }

    // ---------------- precise measurement ----------------

    public static BullseyeFit? Refine(GrayImage img, BullseyeCandidate cand, int rays = 96)
    {
        double X = cand.Module;
        double cx = cand.X, cy = cand.Y;

        var disk = new List<double>();
        double step = Math.Max(1.0, X / 3);
        for (double dy = -5 * X; dy <= 5 * X; dy += step)
            for (double dx = -5 * X; dx <= 5 * X; dx += step)
                if (dx * dx + dy * dy <= 25 * X * X) disk.Add(img.Sample(cx + dx, cy + dy));
        disk.Sort();
        double dark = disk[(int)(disk.Count * 0.05)], light = disk[(int)(disk.Count * 0.95)];
        if (light - dark < 20) return null;
        double T = (dark + light) / 2, hyst = 0.12 * (light - dark);

        double[]?[] hitsR = Array.Empty<double[]?>();
        double[] med = new double[6];
        for (int iter = 0; iter < 8; iter++)
        {
            hitsR = CastAll(img, cx, cy, X, T, hyst, rays);
            double sxx = 0, sxy = 0, syy = 0, bx = 0, by = 0;
            int pairs = 0;
            for (int k = 0; k < rays / 2; k++)
            {
                var a = hitsR[k];
                var b = hitsR[k + rays / 2];
                if (a == null || b == null) continue;
                double ang = 2 * Math.PI * k / rays, dx = Math.Cos(ang), dy = Math.Sin(ang);
                for (int j = 0; j < 6; j++)
                {
                    double delta = (a[j] - b[j]) / 2;
                    sxx += dx * dx; sxy += dx * dy; syy += dy * dy;
                    bx += dx * delta; by += dy * delta;
                }
                pairs++;
            }
            if (pairs < 4) break;
            double det = sxx * syy - sxy * sxy;
            if (Math.Abs(det) < 1e-9) break;
            double ox = (syy * bx - sxy * by) / det, oy = (sxx * by - sxy * bx) / det;
            double lim = 0.6 * X;
            ox = Math.Clamp(ox, -lim, lim); oy = Math.Clamp(oy, -lim, lim);
            cx += ox; cy += oy;
            if (ox * ox + oy * oy < 0.0025) break;
        }
        hitsR = CastAll(img, cx, cy, X, T, hyst, rays);
        med = Consensus(hitsR);

        int ok = hitsR.Count(h => h != null);
        Trace?.Invoke($"refine ({cx:0.0},{cy:0.0}) rays ok {ok}/{rays} median ratios {string.Join(" ", med.Select(v => v.ToString("0.000")))}");
        if (ok < rays * 0.35) return null;
        if (med[0] < 0.04 || med[0] > 0.42) return null;
        for (int j = 0; j < 5; j++)
        {
            double g = med[j + 1] - med[j];
            if (g < 0.05 || g > 0.33) return null;
        }

        // ellipse  a x^2 + 2 b x y + c y^2 = 1 through edge points rescaled to the outer edge (= 4.5 X)
        var pts = new List<(double x, double y)>();
        var fit = new BullseyeFit { Cx = cx, Cy = cy, RaysOk = ok, RaysTotal = rays, Threshold = T, Dark = dark, Light = light };
        fit.RingRadii = new[] { (med[0] + med[1]) / 2 * 4.5, (med[2] + med[3]) / 2 * 4.5, (med[4] + med[5]) / 2 * 4.5, 4.5 };
        for (int k = 0; k < rays; k++)
        {
            var h = hitsR[k];
            if (h == null) continue;
            double ang = 2 * Math.PI * k / rays, dx = Math.Cos(ang), dy = Math.Sin(ang);
            for (int j = 1; j < 6; j++)
            {
                double m = h[j] / med[j] / 4.5;
                pts.Add((m * dx, m * dy));
            }
            foreach (double t in h) fit.EdgePoints.Add(new[] { Math.Round(cx + t * dx, 2), Math.Round(cy + t * dy, 2) });
        }
        if (!FitEllipse(pts, out double ea, out double eb, out double ec)) return null;
        var resid = pts.Select(p => Math.Abs(Math.Sqrt(Math.Max(0, ea * p.x * p.x + 2 * eb * p.x * p.y + ec * p.y * p.y)) - 1)).ToList();
        double medRes = Median(resid);
        var keep = pts.Where((p, i) => resid[i] <= 3 * medRes + 0.02).ToList();
        if (keep.Count >= 12 && keep.Count < pts.Count) FitEllipse(keep, out ea, out eb, out ec);

        // M = Q^(-1/2)
        double tr = (ea + ec) / 2, df = Math.Sqrt((ea - ec) * (ea - ec) / 4 + eb * eb);
        double l1 = tr + df, l2 = tr - df;
        if (l2 <= 0) return null;
        double v1x, v1y;
        if (Math.Abs(eb) > 1e-12) { v1x = eb; v1y = l1 - ea; }
        else if (ea >= ec) { v1x = 1; v1y = 0; }
        else { v1x = 0; v1y = 1; }
        double nv = Math.Sqrt(v1x * v1x + v1y * v1y);
        v1x /= nv; v1y /= nv;
        double v2x = -v1y, v2y = v1x;
        double s1 = 1 / Math.Sqrt(l1), s2 = 1 / Math.Sqrt(l2);
        fit.M11 = s1 * v1x * v1x + s2 * v2x * v2x;
        fit.M12 = s1 * v1x * v1y + s2 * v2x * v2y;
        fit.M21 = fit.M12;
        fit.M22 = s1 * v1y * v1y + s2 * v2y * v2y;
        fit.ModulePx = Math.Sqrt(Math.Abs(fit.M11 * fit.M22 - fit.M12 * fit.M21));
        if (fit.ModulePx < 1.0 || s1 / s2 > 4 || s2 / s1 > 4) return null;
        return fit;
    }

    /// <summary>Median edge ratios over all rays; rays disagreeing with the consensus are discarded.</summary>
    private static double[] Consensus(double[]?[] rays)
    {
        var med = new double[6];
        var valid = rays.Where(r => r != null).ToList();
        if (valid.Count == 0) return med;
        for (int j = 0; j < 6; j++) med[j] = Median(valid.Select(r => r![j] / r[5]));
        for (int k = 0; k < rays.Length; k++)
        {
            var r = rays[k];
            if (r == null) continue;
            for (int j = 0; j < 5; j++)
                if (Math.Abs(r[j] / r[5] - med[j]) > Math.Max(0.06, 1.3 / r[5])) { rays[k] = null; break; }
        }
        return med;
    }

    private static double[]?[] CastAll(GrayImage img, double cx, double cy, double X, double T, double hyst, int rays)
    {
        var res = new double[]?[rays];
        for (int k = 0; k < rays; k++)
        {
            double ang = 2 * Math.PI * k / rays;
            res[k] = CastRay(img, cx, cy, Math.Cos(ang), Math.Sin(ang), X, T, hyst);
        }
        return res;
    }

    private static double[]? CastRay(GrayImage img, double cx, double cy, double dx, double dy, double X, double T, double h)
    {
        double step = Math.Clamp(X / 8, 0.15, 1.0);
        double maxT = 4.5 * X * 2.2;
        double prev = img.Sample(cx, cy);
        if (prev < T - h) return null;
        bool dark = false;
        double lastCross = 0;
        var tc = new double[6];
        int n = 0;
        for (double t = step; t <= maxT; t += step)
        {
            double v = Smooth(img, cx + t * dx, cy + t * dy, -dy, dx);
            if ((prev >= T) != (v >= T))
                lastCross = t - step + step * (Math.Abs(prev - v) < 1e-9 ? 0.5 : (prev - T) / (prev - v));
            if (!dark && v < T - h) { dark = true; tc[n++] = lastCross; }
            else if (dark && v > T + h) { dark = false; tc[n++] = lastCross; }
            if (n == 6) break;
            prev = v;
        }
        if (n < 6 || tc[5] < 3) return null;
        double r0 = tc[0] / tc[5];
        if (r0 < 0.04 || r0 > 0.42) return null;
        for (int k = 0; k < 5; k++)
        {
            double g = (tc[k + 1] - tc[k]) / tc[5];
            if (g < 0.04 || g > 0.35) return null;
        }
        return tc;
    }
    private static bool FitEllipse(List<(double x, double y)> pts, out double a, out double b, out double c)
    {
        a = b = c = 0;
        if (pts.Count < 6) return false;
        double s11 = 0, s12 = 0, s13 = 0, s22 = 0, s23 = 0, s33 = 0, r1 = 0, r2 = 0, r3 = 0;
        foreach (var (x, y) in pts)
        {
            double f1 = x * x, f2 = 2 * x * y, f3 = y * y;
            s11 += f1 * f1; s12 += f1 * f2; s13 += f1 * f3; s22 += f2 * f2; s23 += f2 * f3; s33 += f3 * f3;
            r1 += f1; r2 += f2; r3 += f3;
        }
        var A = new[,] { { s11, s12, s13 }, { s12, s22, s23 }, { s13, s23, s33 } };
        var B = new[] { r1, r2, r3 };
        if (!Solve3(A, B, out var sol)) return false;
        a = sol[0]; b = sol[1]; c = sol[2];
        return a > 0 && c > 0 && a * c - b * b > 0;
    }

    private static bool Solve3(double[,] A, double[] B, out double[] x)
    {
        x = new double[3];
        var m = new double[3, 4];
        for (int i = 0; i < 3; i++) { for (int j = 0; j < 3; j++) m[i, j] = A[i, j]; m[i, 3] = B[i]; }
        for (int col = 0; col < 3; col++)
        {
            int piv = col;
            for (int r = col + 1; r < 3; r++) if (Math.Abs(m[r, col]) > Math.Abs(m[piv, col])) piv = r;
            if (Math.Abs(m[piv, col]) < 1e-15) return false;
            for (int j = 0; j < 4; j++) (m[col, j], m[piv, j]) = (m[piv, j], m[col, j]);
            for (int r = 0; r < 3; r++)
            {
                if (r == col) continue;
                double f = m[r, col] / m[col, col];
                for (int j = col; j < 4; j++) m[r, j] -= f * m[col, j];
            }
        }
        for (int i = 0; i < 3; i++) x[i] = m[i, 3] / m[i, i];
        return true;
    }
}
