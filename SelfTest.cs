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

        Console.WriteLine("Encoder:");
        // random text over all code sets (A–E, numeric runs) must decode back identically
        var pool = "ABCDEFGHIJKLMNOPQRSTUVWXYZ abcdefghijklmnopqrstuvwxyz0123456789!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~ÀÉÎÕÜßàéîõüÿ¡¿©®°±µ¶×÷\u001C\u001D\u001E\u0004\r\n\t";
        int encOk = 0, encN = 400;
        for (int t = 0; t < encN; t++)
        {
            var sb = new StringBuilder();
            int len = rnd.Next(1, 60);
            while (sb.Length < len)
            {
                if (rnd.Next(6) == 0) sb.Append(rnd.Next(100000000, 999999999).ToString().Substring(0, rnd.Next(1, 10)));
                else if (rnd.Next(4) == 0) { char c = pool[rnd.Next(pool.Length)]; sb.Append(c, rnd.Next(1, 6)); }
                else sb.Append(pool[rnd.Next(pool.Length)]);
            }
            string txt = sb.ToString();
            int mode = t % 3 == 0 ? 5 : 4;
            var e = MaxiEncoder.Encode(txt, mode, t % 2 == 0);
            if (!e.Ok) { if (e.Errors.All(x => x.StartsWith("Message too long"))) encOk++; continue; }
            var back = SymbolDecoder.DecodeCodewords(e.Codewords);
            if (back.Ok && back.Message!.Text == txt) encOk++;
            else Console.WriteLine($"       mismatch: {MaxiTables.Visible(txt)} → {MaxiTables.Visible(back.Message?.Text ?? back.Error ?? "")}");
        }
        Check(encOk == encN, $"{encOk}/{encN} random texts (all code sets, numeric shift) encode → decode identically");

        // UPS shipments: build → encode → render → read the image back
        int upsOk = 0, upsN = 40;
        string[] cities = { "NEW YORK", "UTRECHT", "REGENSBURG", "MUENCHEN", "LONDON", "TORONTO", "PARIS" };
        for (int t = 0; t < upsN; t++)
        {
            bool us = t % 3 == 0;
            var req = new Ups.UpsEncodeRequest
            {
                Postal = us ? rnd.Next(10000, 99999).ToString() : $"{rnd.Next(1000, 9999)} {(char)('A' + rnd.Next(26))}{(char)('A' + rnd.Next(26))}",
                Country = us ? "840" : new[] { "528", "276", "826", "124", "250" }[rnd.Next(5)],
                Service = new[] { "001", "002", "003", "011", "091", "068", "065" }[rnd.Next(7)],
                Tracking = "1Z" + RandomUpsBody(rnd),
                PickupDay = rnd.Next(1, 366).ToString(), PackageN = "1", PackageX = rnd.Next(1, 30).ToString(),
                Weight = (rnd.NextDouble() * 40).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
                AddrValid = rnd.Next(2) == 0 ? "Y" : "N", City = cities[rnd.Next(cities.Length)], State = rnd.Next(3) == 0 ? "" : "NY",
                Street = rnd.Next(3) == 0 ? "634 ALPHA DR" : "", Dpi = new[] { 203, 300, 600 }[rnd.Next(3)],
            };
            dynamic res = EncodeService.Run(req);
            if (res.ok && res.verify.ok) upsOk++;
            else Console.WriteLine($"       UPS encode failed: {string.Join("; ", (List<string>)res.errors)}");
        }
        Check(upsOk == upsN, $"{upsOk}/{upsN} UPS shipments encoded, rendered (203/300/600 dpi) and read back identically");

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

        Console.WriteLine("Code 128 (UPS label barcodes, code set choice as printed by UPS):");
        string trk = FictionalTracking("999AA1", "68", "0012345");
        foreach (var (data, expect) in new[]
        {
            ("4215281015CW", "[Start C]4215281015[B]CW"),
            (trk, "[Start B]1Z999AA1[C]" + trk[8..]),
            ("1Z1234567890123456", "[Start B]1Z[C]1234567890123456"),
            ("RMA1234567", "[Start B]RMA1[C]234567"),
        })
        {
            string d = Code128.Describe(Code128.Encode(data));
            Check(d.StartsWith(expect + "[check"), $"{data} → {d}");
        }
        const string c128Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz -./+%$";
        int c128Ok = 0, c128N = 300;
        for (int i = 0; i < c128N; i++)
        {
            var s = new string(Enumerable.Range(0, rnd.Next(1, 31)).Select(_ => rnd.Next(3) == 0 ? (char)('0' + rnd.Next(10)) : c128Chars[rnd.Next(c128Chars.Length)]).ToArray());
            if (Code128.Decode(Code128.Widths(Code128.Encode(s))) == s) c128Ok++;
        }
        Check(c128Ok == c128N, $"{c128Ok}/{c128N} random strings encode → decode identically");

        Console.WriteLine("UPS label generator (fictional shipments, printed and read back):");
        foreach (var (tpl, dpi) in new[] { ("standard", 200), ("return", 200), ("return", 600) })
        {
            bool ret = tpl == "return";
            var lr = new Ups.UpsLabelRequest
            {
                Template = tpl, From = "MAX MUSTERMANN\n0941 1234567\nMUSTERSTRASSE 12\n93055  REGENSBURG\nGERMANY",
                ToName = "JANE DOE", ToPhone = "0201234567", ToCompany = "EXAMPLE B.V.", ToStreet = "KEIZERSGRACHT 100", ToPostal = "1015CW",
                ToCity = "AMSTERDAM", ToState = ret ? "NH" : "", Country = "528", Weight = "2", ShipmentNo = "999AA14K7PQ", Urc = "104 0-01",
                Tracking = FictionalTracking("999AA1", ret ? "91" : "68", "0012345"), PickupDate = "2026-01-15",
                Edi = !ret, RetAuth = ret ? "RMA1234567" : null, Dpi = dpi,
            };
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var res = Ups.UpsLabel.Build(lr);
            sw.Stop();
            int px = 800 * dpi / 200;
            bool ok = res.Ok && res.MaxiVerified && res.Barcodes.All(b => b.Verified) && res.Image != null && res.Image.Width == px && res.Image.Height == px * 3 / 2;
            Check(ok, $"{tpl} label {px}×{px * 3 / 2} px: MaxiCode {(res.MaxiVerified ? "read back" : res.MaxiStatus)}, " +
                $"{res.Barcodes.Count(b => b.Verified)}/{res.Barcodes.Count} barcodes read back ({sw.ElapsedMilliseconds} ms)" + (res.Errors.Count > 0 ? " – " + string.Join("; ", res.Errors) : ""));
        }
        var uk = Ups.UpsLabel.Build(new Ups.UpsLabelRequest
        {
            From = "MAX MUSTERMANN", ToName = "JANE DOE", ToStreet = "MAIN STREET 1", ToPostal = "SW1A 1AA", ToCity = "LONDON", Country = "826",
            Weight = "3", Urc = "123 4-56", Tracking = FictionalTracking("X9Y8Z7", "65", "0000001"), PickupDate = "2026-01-15",
        });
        Check(uk.Ok && uk.MaxiVerified && uk.MaxiText.Contains("96SW1A1A\u001D826") && uk.Printed["city"].StartsWith("SW1A1AA ") && uk.Warnings.Any(w => w.Contains("6 postal-code characters")),
            "7-character UK postcode: printed in full, MaxiCode shows the 6 characters it really stores + warning");

        var la = Ups.UpsLabel.Build(new Ups.UpsLabelRequest
        {
            From = "MAX MUSTERMANN", ToName = "JANE DOE", ToPostal = "1015CW", ToCity = "AMSTERDAM", Country = "528", Weight = "2", Urc = "104 0-01",
            Tracking = FictionalTracking("999AA1", "68", "0012345"), PickupDate = "2026-01-15",
        });
        var lb = Ups.UpsLabel.Build(new Ups.UpsLabelRequest
        {
            From = "MAX MUSTERMANN", ToName = "JEAN DUPONT", ToPostal = "75008", ToCity = "PARIS", Country = "250", Weight = "2", Urc = "750 0-08",
            Tracking = FictionalTracking("123456", "66", "7890123"), PickupDate = "2026-01-15",
        });
        bool Centred(Ups.LabelResult l, string name, double c) => l.Barcodes.First(x => x.Name == name) is var q && Math.Abs(q.X + q.Width / 2 - c) <= 0.5;
        Check(la.Ok && lb.Ok && la.Barcodes[1].X == 65 && la.Barcodes[0].X == 280
              && Centred(la, "Tracking barcode", 348.5) && Centred(lb, "Tracking barcode", 348.5) && Centred(la, "Postal barcode", 464.5) && Centred(lb, "Postal barcode", 464.5)
              && la.Barcodes.Concat(lb.Barcodes).All(x => x.Verified),
            $"barcodes stay centred when the data length changes (tracking {la.Barcodes[1].Modules}/{lb.Barcodes[1].Modules} modules, postal {la.Barcodes[0].Modules}/{lb.Barcodes[0].Modules} modules; UPS positions x 65 / 280 kept)");

        var opt = Ups.UpsLabel.Build(new Ups.UpsLabelRequest
        {
            Template = "standard", From = "MAX MUSTERMANN", ToName = "JANE DOE", ToPostal = "1015CW", ToCity = "AMSTERDAM", Country = "528", Weight = "2", Urc = "104 0-01",
            Tracking = FictionalTracking("999AA1", "68", "0012345"), PickupDate = "2026-01-15",
            Indicator = "RS", Icon = false, ReturnText = "RETURN SERVICE - PAYMENT GUARANTEED", RetAuth = "RMA1234567",
        });
        Check(opt.Ok && opt.MaxiVerified && opt.Barcodes.Count == 3 && opt.Barcodes.All(x => x.Verified) && opt.Notes.Any(n => n.Contains("compact")),
            "standard layout + RS mark, text under DESC, Ret Auth no. and reference barcode: compact tracking section, 3/3 barcodes read back");

        var pdf91 = LabelService.File(new Ups.UpsLabelRequest
        {
            From = "MAX MUSTERMANN", ToName = "JANE DOE", ToPostal = "1015CW", ToCity = "AMSTERDAM", Country = "528", Weight = "2", Urc = "104 0-01",
            Tracking = FictionalTracking("999AA1", "68", "0012345"), PickupDate = "2026-01-15", PdfScale = 91,
        }, "pdf");
        Check(pdf91 != null && Encoding.Latin1.GetString(pdf91.Value.Bytes).Contains("q 262.08 0 0 393.12 12.96 19.44 cm /Im0 Do Q") && pdf91.Value.Name.EndsWith("-4x6-91pct.pdf"),
            "PDF print size 91 %: label drawn at 262.08 × 393.12 pt, centred on the 4 × 6 in page");

        if (refDir != null && Directory.Exists(refDir))
        {
            Console.WriteLine($"Reference images in {refDir}:");
            int reTotal = 0, reSame = 0;
            foreach (var f in Directory.EnumerateFiles(refDir, "*.*", SearchOption.AllDirectories)
                         .Where(f => Regex.IsMatch(f, @"\.(png|jpe?g|gif|bmp|tif|tiff|webp|pdf)$", RegexOptions.IgnoreCase)).OrderBy(f => f))
            {
                string? expected = Expected(f);
                ReadResult? rr;
                try { rr = ImageService.DecodeFile(File.ReadAllBytes(f), out _, out string? err); if (rr == null) { Check(false, $"{Rel(refDir, f)}: {err}"); continue; } }
                catch (Exception ex) { Check(false, $"{Rel(refDir, f)}: {ex.Message}"); continue; }
                var sym = rr.Symbols.FirstOrDefault(s => s.Success);
                string got = sym?.Decode?.Message?.Text ?? "";
                if (sym != null)
                {
                    string style = "current";
                    var re = MaxiEncoder.Encode(got, sym.Decode!.Mode);
                    int same = re.Ok ? Enumerable.Range(0, 144).Count(i => re.Codewords[i] == sym.Decode.Codewords[i]) : 0;
                    if (same < 144)
                    {
                        var re2 = MaxiEncoder.Encode(got, sym.Decode.Mode, true, legacyPad: true);
                        int same2 = re2.Ok ? Enumerable.Range(0, 144).Count(i => re2.Codewords[i] == sym.Decode.Codewords[i]) : 0;
                        if (same2 > same) { same = same2; style = "legacy"; }
                    }
                    bool upsMade = got.Contains("\u001DUPSN\u001D");
                    if (upsMade) { reTotal++; if (same == 144) reSame++; }
                    Console.WriteLine($"       re-encode {Rel(refDir, f)}: {same}/144 codewords identical with '{style}' style{(upsMade ? " (real UPS symbol)" : " (other encoder)")}");
                }
                if (expected != null && expected.StartsWith("HEX:")) { expected = expected.Substring(4); got = sym?.Decode?.Message?.RawHex ?? ""; }
                if (expected == null)
                    Check(sym != null, $"{Rel(refDir, f)} → {(sym != null ? MaxiTables.Visible(got) : rr.Error)}");
                else
                    Check(got == expected, $"{Rel(refDir, f)} → {(sym != null ? MaxiTables.Visible(got) : rr.Error)}" + (got == expected ? "" : $"   expected {MaxiTables.Visible(expected)}"));
            }
            if (reTotal > 0) Check(reSame == reTotal, $"{reSame}/{reTotal} real UPS symbols re-encoded with all 144 codewords identical");
        }

        Console.WriteLine(_fail == 0 ? "ALL TESTS PASSED" : $"{_fail} TEST(S) FAILED");
        return _fail == 0 ? 0 : 1;
    }

    private static string Rel(string dir, string f) => Path.GetRelativePath(dir, f);

    private static string FictionalTracking(string shipper, string service, string package)
    {
        string body = shipper + service + package;
        for (char c = '0'; c <= '9'; c++) if (Ups.UpsParser.CheckDigitOk("1Z" + body + c)) return "1Z" + body + c;
        return "1Z" + body + "0";
    }

    /// <summary>16 characters after "1Z": shipper (6) + service indicator (2) + package (7) + valid check digit.</summary>
    private static string RandomUpsBody(Random rnd)
    {
        const string an = "0123456789ABCDEFGHJKLMNPRSTUVWXYZ";
        var sb = new StringBuilder();
        for (int i = 0; i < 6; i++) sb.Append(an[rnd.Next(an.Length)]);
        sb.Append(rnd.Next(0, 99).ToString("00"));
        sb.Append(rnd.Next(0, 9999999).ToString("0000000"));
        for (int c = 0; c <= 9; c++)
            if (Ups.UpsParser.CheckDigitOk("1Z" + sb + c)) return sb.ToString() + c;
        return sb + "0";
    }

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
