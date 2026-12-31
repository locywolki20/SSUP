using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using MaxiCodeDecoder.Core;
using MaxiCodeDecoder.Ups;

namespace MaxiCodeDecoder;

/// <summary>Encode → render → read back with the decoder → compare. Used by the web UI and the CLI.</summary>
public static class EncodeService
{
    public static object Run(UpsEncodeRequest req)
    {
        var sw = Stopwatch.StartNew();
        UpsBuildResult build;
        if (req.Raw)
        {
            build = new UpsBuildResult { Text = TextAnalyzer.Unescape(req.RawText ?? "") };
            if (build.Text.Length == 0) build.Errors.Add("Enter the data to encode");
        }
        else build = UpsMessageBuilder.Build(req);

        int mode = req.Mode switch { "2" => 2, "3" => 3, "4" => 4, "5" => 5, "6" => 6, _ => 0 };
        var errors = build.Errors.ToList();
        EncodeOutput? enc = null;
        bool legacy = req.PadStyle == "legacy";
        if (errors.Count == 0)
        {
            if (req.PadStyle == "auto" && req.Compare is { Length: 144 })
            {
                int Same(EncodeOutput e) => e.Ok ? Enumerable.Range(0, 144).Count(i => e.Codewords[i] == req.Compare[i]) : -1;
                legacy = Same(MaxiEncoder.Encode(build.Text, mode, req.NumericShift, true)) > Same(MaxiEncoder.Encode(build.Text, mode, req.NumericShift, false));
            }
            enc = MaxiEncoder.Encode(build.Text, mode, req.NumericShift, legacy);
            errors.AddRange(enc.Errors);
        }
        var warnings = build.Warnings.Concat(enc?.Warnings ?? new List<string>()).ToList();
        if (enc == null || !enc.Ok)
            return new { ok = false, errors, warnings, notes = build.Notes, text = build.Text, visible = MaxiTables.Visible(build.Text) };

        var decode = SymbolDecoder.DecodeCodewords(enc.Codewords);
        var ups = decode.Message != null ? UpsParser.Parse(decode.Message) : null;
        var grid = SymbolDecoder.WriteModules(enc.Codewords);
        var modules = MaxiTables.Modules.Select(m =>
        {
            int bit = MaxiTables.BitNr[m.Row, m.Col];
            return new
            {
                row = m.Row, col = m.Col, dark = grid[m.Row, m.Col], bit, value = grid[m.Row, m.Col] ? 0 : 255, x = 0, y = 0, flipped = false,
                codeword = bit >= 0 ? bit / 6 : -1, bitInCodeword = bit >= 0 ? 5 - bit % 6 : -1,
                kind = bit >= 0 ? "data" : bit == MaxiTables.FixedDark ? "fixed-dark" : "fixed-light",
            };
        }).ToList();

        double moduleMm = Math.Clamp(req.ModuleMm, 0.3, 5), fill = Math.Clamp(req.Fill, 0.6, 1.0);
        int dpi = Math.Clamp(req.Dpi, 96, 1200);
        double modulePx = moduleMm / 25.4 * dpi;
        var img = SymbolRenderer.ToImage(grid, modulePx, fill, 1.0, req.Antialias);
        var png = img.ToPng(dpi);
        string svg = SymbolRenderer.ToSvg(grid, moduleMm, fill);

        // read the rendered symbol back with the full image decoder
        var vsw = Stopwatch.StartNew();
        var check = modulePx >= 4 ? img : SymbolRenderer.ToImage(grid, 8, fill);
        var rr = MaxiCodeReader.Read(check);
        var back = rr.Symbols.FirstOrDefault(s => s.Success);
        bool textOk = back?.Decode?.Message?.Text == decode.Message?.Text;
        bool cwOk = back != null && back.Decode!.Codewords.SequenceEqual(enc.Codewords);
        var verify = new
        {
            ok = back != null && textOk && cwOk, read = back != null, textEqual = textOk, codewordsEqual = cwOk,
            corrected = back?.Decode?.TotalCorrected ?? -1, ms = Math.Round(vsw.Elapsed.TotalMilliseconds),
            status = back != null ? back.Status : rr.Error,
        };

        object? compare = null;
        if (req.Compare is { Length: 144 })
        {
            var diffs = Enumerable.Range(0, 144).Where(i => req.Compare[i] != enc.Codewords[i]).ToList();
            compare = new { equal = 144 - diffs.Count, total = 144, identical = diffs.Count == 0, diffs, original = req.Compare, style = legacy ? "legacy" : "current" };
        }

        return new
        {
            ok = true, errors, warnings, notes = build.Notes,
            mode = enc.Mode, modeName = MaxiTables.ModeName(enc.Mode),
            text = enc.Text, visible = MaxiTables.Visible(enc.Text),
            postalCode = enc.PostalCode, country = enc.Country, serviceClass = enc.ServiceClass,
            secondaryUsed = enc.SecondaryUsed, secondaryCapacity = enc.SecondaryCapacity,
            codewords = enc.Codewords, decode, ups, modules,
            trackingFull = build.TrackingFull ?? ups?.TrackingFull, trackingCheckOk = build.TrackingCheckOk ?? ups?.TrackingCheckOk,
            svg, png = "data:image/png;base64," + Convert.ToBase64String(png), pngWidth = img.Width, pngHeight = img.Height,
            dpi, moduleMm, modulePx = Math.Round(modulePx, 2),
            widthMm = Math.Round(SymbolRenderer.WidthX(1) * moduleMm, 2), heightMm = Math.Round(SymbolRenderer.HeightX(1) * moduleMm, 2),
            verify, compare, ms = Math.Round(sw.Elapsed.TotalMilliseconds),
        };
    }
}
