using System;
using System.Linq;
using MaxiCodeDecoder.Core;

namespace MaxiCodeDecoder;

public static class ConsoleReport
{
    private static void C(ConsoleColor c, string s) { Console.ForegroundColor = c; Console.Write(s); Console.ResetColor(); }
    private static void Line(ConsoleColor c, string s) { C(c, s); Console.WriteLine(); }
    private static void Kv(string k, string v, ConsoleColor vc = ConsoleColor.White)
    {
        C(ConsoleColor.DarkGray, $"  {k,-22}"); C(vc, v); Console.WriteLine();
    }

    public static void Print(string file, ReadResult? rr, string? loadError, bool full)
    {
        Console.WriteLine();
        Line(ConsoleColor.Cyan, $"══════════ {System.IO.Path.GetFileName(file)} ══════════");
        if (rr == null) { Line(ConsoleColor.Red, "  " + loadError); return; }
        foreach (var s in rr.Symbols)
        {
            var d = s.Detection;
            var dec = s.Decode;
            Line(ConsoleColor.Cyan, $"── SYMBOL {s.Index} " + new string('─', 50));
            Kv("STATUS", (s.Success ? "READ OK  " : "NO READ  ") + s.Status, s.Success ? ConsoleColor.Green : ConsoleColor.Red);
            if (dec != null) Kv("MODE", dec.ModeName);
            Kv("LOCATION", $"centre ({d.CenterX:0.0}, {d.CenterY:0.0}) px · module {d.ModulePx:0.00} px · rotation {d.RotationDeg:0.0}°{(d.Mirrored ? " · MIRRORED" : "")}{(d.Perspective ? " · perspective" : "")}");
            Kv("SAMPLING", $"{d.Strategy} · threshold {d.Threshold} · orientation modules {d.FixedMatch}/20 · finder rays {d.RaysValid}/{d.RaysTotal}");

            var ups = s.Ups;
            if (ups != null && ups.Fields.Count > 0)
            {
                Line(ConsoleColor.Yellow, "  ┌─ SORTER VIEW " + new string('─', 44));
                foreach (var f in ups.Fields.Where(f => f.Key is not ("header" or "format" or "rs" or "eot")))
                {
                    C(ConsoleColor.DarkGray, $"  │ {f.Name,-36} ");
                    C(ConsoleColor.White, f.Visible.Length == 0 ? "(empty)" : f.Visible);
                    if (f.Meaning.Length > 0) C(ConsoleColor.DarkCyan, "   " + f.Meaning);
                    Console.WriteLine();
                }
                if (ups.TrackingFull != null)
                {
                    C(ConsoleColor.DarkGray, $"  │ {"Full tracking number",-36} ");
                    C(ups.TrackingCheckOk == true ? ConsoleColor.Green : ConsoleColor.Yellow, ups.TrackingFull);
                    C(ConsoleColor.DarkCyan, "   " + ups.TrackingNote);
                    Console.WriteLine();
                }
                foreach (var w in ups.Warnings) Line(ConsoleColor.Yellow, "  │ ⚠ " + w);
                Line(ConsoleColor.Yellow, "  └" + new string('─', 58));
            }

            if (dec?.Message != null)
            {
                Kv("DATA (visible)", dec.Message.Visible, ConsoleColor.Green);
                if (dec.Message.Ecis.Count > 0) Kv("ECI", string.Join(", ", dec.Message.Ecis));
                if (dec.Message.AppendCount != null) Kv("STRUCTURED APPEND", $"{dec.Message.AppendIndex + 1} of {dec.Message.AppendCount}");
            }
            if (dec != null)
            {
                Line(ConsoleColor.Cyan, "  REED-SOLOMON");
                foreach (var b in dec.Blocks)
                    Kv("  " + b.Name, $"{b.DataCodewords} data + {b.EccCodewords} ECC · errors corrected {b.ErrorsCorrected}/{b.Capacity} · {(b.Ok ? "OK" : "FAILED")}"
                        + (b.CorrectedCodewords.Count > 0 ? " · fixed CW " + string.Join(",", b.CorrectedCodewords) : ""),
                        b.Ok ? (b.ErrorsCorrected > 0 ? ConsoleColor.Yellow : ConsoleColor.Green) : ConsoleColor.Red);
                if (dec.Message?.Primary != null)
                {
                    Line(ConsoleColor.Cyan, "  PRIMARY MESSAGE BIT FIELDS");
                    foreach (var f in dec.Message.Primary.Fields) Kv("  " + f.Name, $"{f.Binary,-30} = {f.Value,-10} → {f.Text}");
                }
                if (full)
                {
                    Line(ConsoleColor.Cyan, "  CODEWORDS  (index:value, * = corrected)");
                    for (int i = 0; i < 144; i += 12)
                    {
                        Console.Write("   ");
                        for (int j = i; j < i + 12 && j < 144; j++)
                        {
                            var ci = dec.CodewordInfos[j];
                            C(ci.Corrected ? ConsoleColor.Red : ci.IsEcc ? ConsoleColor.DarkGray : ConsoleColor.Gray, $"{j,3}:{ci.Value,2}{(ci.Corrected ? "*" : " ")} ");
                        }
                        Console.WriteLine();
                    }
                }
                if (dec.Message != null)
                {
                    Line(ConsoleColor.Cyan, "  CHARACTER TRACE");
                    C(ConsoleColor.DarkGray, $"   {"#",3} {"CW",-12} {"VAL",-12} {"SET",-3} {"OUTPUT",-16} FIELD / NOTE\n");
                    foreach (var ch in dec.Message.Chars)
                    {
                        string cws = string.Join(",", ch.Codewords.Take(4)) + (ch.Codewords.Count > 4 ? "…" : "");
                        string vals = string.Join(",", ch.Values.Take(4)) + (ch.Values.Count > 4 ? "…" : "");
                        var col = ch.Kind switch { "char" => ConsoleColor.White, "primary" => ConsoleColor.Yellow, "pad" => ConsoleColor.DarkGray, _ => ConsoleColor.Magenta };
                        Console.Write($"   {ch.Seq,3} {cws,-12} {vals,-12} {ch.Set,-3} ");
                        C(col, $"{ch.Display,-16}");
                        C(ConsoleColor.DarkCyan, " " + (ch.Field ?? "") + (ch.Field != null && ch.Note.Length > 0 ? " · " : "") + ch.Note);
                        Console.WriteLine();
                    }
                }
            }
        }
        if (rr.Error != null) Line(ConsoleColor.Red, "  " + rr.Error);
        Line(ConsoleColor.DarkGray, "  MACHINE LOG");
        foreach (var l in rr.Log) Line(ConsoleColor.DarkGray, "   " + l);
    }
}
