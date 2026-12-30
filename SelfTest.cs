using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MaxiCodeDecoder.Core;

namespace MaxiCodeDecoder;

public static class SelfTest
{
    public const string UpsSecondary = "[)>\u001E01\u001D96" + "1Z00004951\u001DUPSN\u001D06X610\u001D159\u001D1234567\u001D1/1\u001D\u001DY\u001D634 ALPHA DR\u001DPITTSBURGH\u001DPA\u001E\u0004";
    public const string UpsExpected = "[)>\u001E01\u001D96152382802\u001D840\u001D001\u001D" + "1Z00004951\u001DUPSN\u001D06X610\u001D159\u001D1234567\u001D1/1\u001D\u001DY\u001D634 ALPHA DR\u001DPITTSBURGH\u001DPA\u001E\u0004";

    private static int _fail;

    private static void Check(bool ok, string name)
    {
        Console.ForegroundColor = ok ? ConsoleColor.Green : ConsoleColor.Red;
        Console.Write(ok ? "  PASS " : "  FAIL ");
        Console.ResetColor();
        Console.WriteLine(name);
        if (!ok) _fail++;
    }

    public static int Run(string? refDir)
    {
        var rnd = new Random(1234);

        Console.WriteLine("Reed-Solomon GF(64):");
        int rsOk = 0, rsN = 300;
        for (int t = 0; t < rsN; t++)
        {
            int k = new[] { 10, 42, 34 }[t % 3], e = new[] { 10, 20, 28 }[t % 3];
            var data = Enumerable.Range(0, k).Select(_ => rnd.Next(64)).ToArray();
            var cw = ReedSolomon64.Encode(data, e);
            var bad = (int[])cw.Clone();
            int nerr = rnd.Next(e / 2 + 1);
            foreach (int p in Enumerable.Range(0, cw.Length).OrderBy(_ => rnd.Next()).Take(nerr)) bad[p] ^= 1 + rnd.Next(63);
            var fix = ReedSolomon64.Decode(bad, e);
            if (fix != null && bad.SequenceEqual(cw) && fix.Count == nerr) rsOk++;
        }
        Check(rsOk == rsN, $"{rsOk}/{rsN} random blocks corrected up to capacity");

        Console.WriteLine("Codeword round trip:");
        var ups = TestEncoder.EncodeScm(2, "152382802", 840, 1, UpsSecondary);
        var r2 = SymbolDecoder.DecodeCodewords(ups);
        Check(r2.Ok && r2.Message!.Text == UpsExpected, "mode 2 UPS structured carrier message");
        var r3 = SymbolDecoder.DecodeCodewords(TestEncoder.EncodeScm(3, "B1050", 56, 11, "[)>\u001E01\u001D96TEST\u001E\u0004"));
        Check(r3.Ok && r3.Message!.Text == "[)>\u001E01\u001D96B1050 \u001D056\u001D011\u001DTEST\u001E\u0004", "mode 3 alphanumeric postcode");
        var r4 = SymbolDecoder.DecodeCodewords(TestEncoder.EncodeStandard(4, "Hello MaxiCode 123 [abc]"));
        Check(r4.Ok && r4.Message!.Text == "Hello MaxiCode 123 [abc]", "mode 4 mixed sets A/B");
        var r5 = SymbolDecoder.DecodeCodewords(TestEncoder.EncodeStandard(5, "FULL EEC"));
        Check(r5.Ok && r5.Message!.Text == "FULL EEC", "mode 5");
        var dmg = (int[])ups.Clone();
        foreach (int p in new[] { 1, 7, 25, 26, 60, 61, 100, 143 }) dmg[p] ^= 0x2A;
        var rd = SymbolDecoder.DecodeCodewords(dmg);
        Check(rd.Ok && rd.Message!.Text == UpsExpected && rd.TotalCorrected == 8, "8 damaged codewords corrected");

        Console.WriteLine("Synthetic images (random rotation / mirror / scale / perspective / blur / noise):");
        int imgOk = 0, imgN = 60;
        var fails = new List<string>();
        for (int t = 0; t < imgN; t++)
        {
            double X = 3 + rnd.NextDouble() * 9;
            double ang = rnd.NextDouble() * 360;
            bool mirror = t % 10 == 9;
            double p1 = (rnd.NextDouble() - 0.5) * 0.02, p2 = (rnd.NextDouble() - 0.5) * 0.02;
            double shear = (rnd.NextDouble() - 0.5) * 0.2;
            double blur = rnd.NextDouble() * 0.3 * X;
            double noise = rnd.NextDouble() * 18;
            double ink = (rnd.NextDouble() - 0.5) * 0.12;
            int size = (int)(X * 50);
            var H = TestEncoder.Transform(size / 2.0 + rnd.Next(-5, 5), size / 2.0 + rnd.Next(-5, 5), X, ang, mirror, p1 / X, p2 / X, shear);
            var img = TestEncoder.Render(ups, size, size, H, blur, noise, t, ink);
            var traceLines = new List<string>();
            BullseyeFinder.Trace = s => { if (traceLines.Count < 400) traceLines.Add(s); };
            var rr = MaxiCodeReader.Read(img);
            BullseyeFinder.Trace = null;
            bool ok = rr.Symbols.Any(s => s.Success && s.Decode!.Message!.Text == UpsExpected);
            if (ok) imgOk++;
            else
            {
                fails.Add($"X={X:0.0} ang={ang:0} mirror={mirror} blur={blur:0.0} noise={noise:0} p=({p1:0.000},{p2:0.000}) → {rr.Error}");
                if (Environment.GetEnvironmentVariable("MAXI_TRACE") == "1")
                    foreach (var l in traceLines.Where(l => l.StartsWith("refine")).Take(4)) fails.Add("            " + l);
                var dump = Environment.GetEnvironmentVariable("MAXI_DUMP");
                if (!string.IsNullOrEmpty(dump)) File.WriteAllBytes(Path.Combine(dump, $"synthetic_{t}.png"), img.ToPng());
            }
        }
        Check(imgOk >= imgN * 0.95, $"{imgOk}/{imgN} synthetic images decoded");
        foreach (var f in fails) Console.WriteLine("       " + f);

        Console.WriteLine("Full shipping label (text, 1D barcode, boxes + MaxiCode):");
        foreach (var (W, H, X, ang) in new[] { (812, 1218, 6.9, 0.0), (1218, 1827, 10.3, 3.0), (3000, 4000, 24.0, -11.0) })
        {
            var label = MakeLabel(ups, W, H, X, ang, W * 0.06, H * 0.32);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rr = MaxiCodeReader.Read(label);
            sw.Stop();
            bool ok = rr.Symbols.Any(s => s.Success && s.Decode!.Message!.Text == UpsExpected);
            Check(ok, $"{W}×{H} px label, module {X} px, rotation {ang}° → {(ok ? "decoded" : rr.Error)} in {sw.ElapsedMilliseconds} ms");
        }

        if (refDir != null && Directory.Exists(refDir))
        {
            Console.WriteLine($"Reference images in {refDir}:");
            foreach (var f in Directory.EnumerateFiles(refDir, "*.*", SearchOption.AllDirectories)
                         .Where(f => Regex.IsMatch(f, @"\.(png|jpe?g|gif|bmp|tif|tiff|webp)$", RegexOptions.IgnoreCase)).OrderBy(f => f))
            {
                string? expected = Expected(f);
                ReadResult? rr;
                try { rr = ImageService.DecodeFile(File.ReadAllBytes(f), out _, out string? err); if (rr == null) { Check(false, $"{Rel(refDir, f)}: {err}"); continue; } }
                catch (Exception ex) { Check(false, $"{Rel(refDir, f)}: {ex.Message}"); continue; }
                var sym = rr.Symbols.FirstOrDefault(s => s.Success);
                string got = sym?.Decode?.Message?.Text ?? "";
                if (expected != null && expected.StartsWith("HEX:")) { expected = expected.Substring(4); got = sym?.Decode?.Message?.RawHex ?? ""; }
                if (expected == null)
                    Check(sym != null, $"{Rel(refDir, f)} → {(sym != null ? MaxiTables.Visible(got) : rr.Error)}");
                else
                    Check(got == expected, $"{Rel(refDir, f)} → {(sym != null ? MaxiTables.Visible(got) : rr.Error)}" + (got == expected ? "" : $"   expected {MaxiTables.Visible(expected)}"));
            }
        }

        Console.WriteLine(_fail == 0 ? "ALL TESTS PASSED" : $"{_fail} TEST(S) FAILED");
        return _fail == 0 ? 0 : 1;
    }

    private static string Rel(string dir, string f) => Path.GetRelativePath(dir, f);

    /// <summary>Synthetic shipping label: text blocks, a 1D barcode, frame lines and the MaxiCode.</summary>
    private static GrayImage MakeLabel(int[] cw, int W, int H, double X, double angle, double mx, double my)
    {
        var bg = GrayImage.RunSta(() =>
        {
            var rnd = new Random(42);
            var dv = new System.Windows.Media.DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(System.Windows.Media.Brushes.White, null, new System.Windows.Rect(0, 0, W, H));
                var pen = new System.Windows.Media.Pen(System.Windows.Media.Brushes.Black, Math.Max(2, W / 300.0));
                dc.DrawRectangle(null, pen, new System.Windows.Rect(W * 0.02, H * 0.02, W * 0.96, H * 0.96));
                dc.DrawLine(pen, new System.Windows.Point(W * 0.02, H * 0.3), new System.Windows.Point(W * 0.98, H * 0.3));
                dc.DrawLine(pen, new System.Windows.Point(W * 0.02, H * 0.62), new System.Windows.Point(W * 0.98, H * 0.62));
                var tf = new System.Windows.Media.Typeface("Arial");
                string[] words = { "SHIP TO:", "UPS NEXT DAY AIR", "1 OF 1", "WEIGHT 10 LBS", "PITTSBURGH PA 15238-2802", "634 ALPHA DR", "TRACKING #: 1Z 06X 610 01 0000 4951", "BILLING: P/P", "REF1: 0000123", "NY 100 9-24" };
                for (int i = 0; i < 14; i++)
                {
                    var ft = new System.Windows.Media.FormattedText(words[i % words.Length], System.Globalization.CultureInfo.InvariantCulture,
                        System.Windows.FlowDirection.LeftToRight, tf, H * (0.015 + rnd.NextDouble() * 0.02), System.Windows.Media.Brushes.Black, 1.0);
                    double tx = i < 6 ? W * 0.05 : W * (0.05 + rnd.NextDouble() * 0.4);
                    double ty = i < 6 ? H * (0.04 + i * 0.04) : H * (0.64 + (i - 6) * 0.035);
                    dc.DrawText(ft, new System.Windows.Point(tx, ty));
                }
                double bx = W * 0.1, by = H * 0.87, bw = W * 0.8, bh = H * 0.08, x = bx;
                while (x < bx + bw)
                {
                    double w = (1 + rnd.Next(4)) * W / 400.0;
                    if (rnd.Next(2) == 0) dc.DrawRectangle(System.Windows.Media.Brushes.Black, null, new System.Windows.Rect(x, by, w, bh));
                    x += w;
                }
            }
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(W, H, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(dv);
            var buf = new byte[W * H * 4];
            rtb.CopyPixels(buf, W * 4, 0);
            var g = new byte[W * H];
            for (int i = 0; i < g.Length; i++) g[i] = (byte)((buf[4 * i] + buf[4 * i + 1] + buf[4 * i + 2]) / 3);
            return g;
        });
        int size = (int)(X * 36);
        var sym = TestEncoder.Render(cw, size, size, TestEncoder.Transform(size / 2.0, size / 2.0, X, angle, false), 0.3, 3, 1);
        int ox = (int)mx, oy = (int)my;
        for (int y = 0; y < size && oy + y < H; y++)
            for (int x = 0; x < size && ox + x < W; x++)
                bg[(oy + y) * W + ox + x] = Math.Min(bg[(oy + y) * W + ox + x], sym.Pix[y * size + x]);
        return new GrayImage(W, H, bg);
    }

    private static string? Expected(string imagePath)
    {
        string b = Path.Combine(Path.GetDirectoryName(imagePath)!, Path.GetFileNameWithoutExtension(imagePath));
        if (File.Exists(b + ".txt")) return File.ReadAllText(b + ".txt", Encoding.UTF8);
        if (File.Exists(b + ".toml"))
        {
            foreach (var line in File.ReadAllLines(b + ".toml"))
            {
                var m = Regex.Match(line, "^(TextEscaped|TextPlain|TextHex)\\s*=\\s*\"(.*)\"\\s*$");
                if (!m.Success) continue;
                string v = m.Groups[2].Value;
                if (m.Groups[1].Value == "TextHex")
                    return "HEX:" + v.Trim();
                return TextAnalyzer.Unescape(v);
            }
        }
        return null;
    }
}
