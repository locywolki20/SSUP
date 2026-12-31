using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MaxiCodeDecoder.Core;

/// <summary>
/// Code 128 (ISO/IEC 15417). Code-set selection follows Annex E – the same choices UPS makes:
/// start C for a leading run of ≥ 4 digits, switch to C for ≥ 4 trailing / ≥ 6 embedded digits
/// (odd runs keep their first digit in the current set).
/// Bar patterns from ZXing (Apache-2.0), see NOTICE.txt.
/// </summary>
public static class Code128
{
    public const int StartA = 103, StartB = 104, StartC = 105, Stop = 106, CodeC = 99, CodeB = 100, CodeA = 101, Fnc1 = 102;

    public static readonly int[][] Patterns =
    {
        new[]{2,1,2,2,2,2},new[]{2,2,2,1,2,2},new[]{2,2,2,2,2,1},new[]{1,2,1,2,2,3},new[]{1,2,1,3,2,2},new[]{1,3,1,2,2,2},new[]{1,2,2,2,1,3},new[]{1,2,2,3,1,2},new[]{1,3,2,2,1,2},new[]{2,2,1,2,1,3},
        new[]{2,2,1,3,1,2},new[]{2,3,1,2,1,2},new[]{1,1,2,2,3,2},new[]{1,2,2,1,3,2},new[]{1,2,2,2,3,1},new[]{1,1,3,2,2,2},new[]{1,2,3,1,2,2},new[]{1,2,3,2,2,1},new[]{2,2,3,2,1,1},new[]{2,2,1,1,3,2},
        new[]{2,2,1,2,3,1},new[]{2,1,3,2,1,2},new[]{2,2,3,1,1,2},new[]{3,1,2,1,3,1},new[]{3,1,1,2,2,2},new[]{3,2,1,1,2,2},new[]{3,2,1,2,2,1},new[]{3,1,2,2,1,2},new[]{3,2,2,1,1,2},new[]{3,2,2,2,1,1},
        new[]{2,1,2,1,2,3},new[]{2,1,2,3,2,1},new[]{2,3,2,1,2,1},new[]{1,1,1,3,2,3},new[]{1,3,1,1,2,3},new[]{1,3,1,3,2,1},new[]{1,1,2,3,1,3},new[]{1,3,2,1,1,3},new[]{1,3,2,3,1,1},new[]{2,1,1,3,1,3},
        new[]{2,3,1,1,1,3},new[]{2,3,1,3,1,1},new[]{1,1,2,1,3,3},new[]{1,1,2,3,3,1},new[]{1,3,2,1,3,1},new[]{1,1,3,1,2,3},new[]{1,1,3,3,2,1},new[]{1,3,3,1,2,1},new[]{3,1,3,1,2,1},new[]{2,1,1,3,3,1},
        new[]{2,3,1,1,3,1},new[]{2,1,3,1,1,3},new[]{2,1,3,3,1,1},new[]{2,1,3,1,3,1},new[]{3,1,1,1,2,3},new[]{3,1,1,3,2,1},new[]{3,3,1,1,2,1},new[]{3,1,2,1,1,3},new[]{3,1,2,3,1,1},new[]{3,3,2,1,1,1},
        new[]{3,1,4,1,1,1},new[]{2,2,1,4,1,1},new[]{4,3,1,1,1,1},new[]{1,1,1,2,2,4},new[]{1,1,1,4,2,2},new[]{1,2,1,1,2,4},new[]{1,2,1,4,2,1},new[]{1,4,1,1,2,2},new[]{1,4,1,2,2,1},new[]{1,1,2,2,1,4},
        new[]{1,1,2,4,1,2},new[]{1,2,2,1,1,4},new[]{1,2,2,4,1,1},new[]{1,4,2,1,1,2},new[]{1,4,2,2,1,1},new[]{2,4,1,2,1,1},new[]{2,2,1,1,1,4},new[]{4,1,3,1,1,1},new[]{2,4,1,1,1,2},new[]{1,3,4,1,1,1},
        new[]{1,1,1,2,4,2},new[]{1,2,1,1,4,2},new[]{1,2,1,2,4,1},new[]{1,1,4,2,1,2},new[]{1,2,4,1,1,2},new[]{1,2,4,2,1,1},new[]{4,1,1,2,1,2},new[]{4,2,1,1,1,2},new[]{4,2,1,2,1,1},new[]{2,1,2,1,4,1},
        new[]{2,1,4,1,2,1},new[]{4,1,2,1,2,1},new[]{1,1,1,1,4,3},new[]{1,1,1,3,4,1},new[]{1,3,1,1,4,1},new[]{1,1,4,1,1,3},new[]{1,1,4,3,1,1},new[]{4,1,1,1,1,3},new[]{4,1,1,3,1,1},new[]{1,1,3,1,4,1},
        new[]{1,1,4,1,3,1},new[]{3,1,1,1,4,1},new[]{4,1,1,1,3,1},new[]{2,1,1,4,1,2},new[]{2,1,1,2,1,4},new[]{2,1,1,2,3,2},new[]{2,3,3,1,1,1,2},
    };

    private static int DigitRun(string s, int i)
    {
        int n = 0;
        while (i + n < s.Length && char.IsAsciiDigit(s[i + n])) n++;
        return n;
    }

    /// <summary>Symbol values including start, check and stop.</summary>
    public static List<int> Encode(string data)
    {
        foreach (char ch in data)
            if (ch > 127) throw new ArgumentException($"Character '{ch}' is not available in Code 128");
        var codes = new List<int>();
        int i = 0;
        int lead = DigitRun(data, 0);
        char set;
        if (lead >= 4 || (lead == data.Length && lead >= 2 && lead % 2 == 0))
        {
            codes.Add(StartC); set = 'C';
        }
        else if (data.Any(c => c < 32) && !data.Any(c => c >= 96))
        {
            codes.Add(StartA); set = 'A';
        }
        else
        {
            codes.Add(StartB); set = 'B';
        }

        while (i < data.Length)
        {
            if (set == 'C')
            {
                if (DigitRun(data, i) >= 2) { codes.Add((data[i] - '0') * 10 + (data[i + 1] - '0')); i += 2; continue; }
                char nx = data[i];
                bool toA = nx < 32;
                codes.Add(toA ? CodeA : CodeB); set = toA ? 'A' : 'B';
                continue;
            }
            int run = DigitRun(data, i);
            bool atEnd = i + run == data.Length;
            if ((atEnd && run >= 4) || (!atEnd && run >= 6))
            {
                if (run % 2 == 1) { codes.Add(Value(set, data[i])); i++; }
                codes.Add(CodeC); set = 'C';
                continue;
            }
            char c = data[i];
            if (set == 'B' && c < 32) { codes.Add(CodeA); set = 'A'; continue; }
            if (set == 'A' && c >= 96) { codes.Add(CodeB); set = 'B'; continue; }
            codes.Add(Value(set, c));
            i++;
        }
        int sum = codes[0];
        for (int k = 1; k < codes.Count; k++) sum += k * codes[k];
        codes.Add(sum % 103);
        codes.Add(Stop);
        return codes;
    }

    private static int Value(char set, char c) => set == 'A' ? (c < 32 ? c + 64 : c - 32) : c - 32;

    /// <summary>Bar/space widths in modules (starting with a bar).</summary>
    public static List<int> Widths(IEnumerable<int> codes) => codes.SelectMany(c => Patterns[c]).ToList();

    public static int ModuleCount(IReadOnlyCollection<int> codes) => (codes.Count - 1) * 11 + 13;

    public static string Describe(IReadOnlyList<int> codes)
    {
        var sb = new StringBuilder();
        char set = codes[0] == StartA ? 'A' : codes[0] == StartB ? 'B' : 'C';
        sb.Append($"[Start {set}]");
        for (int k = 1; k < codes.Count - 2; k++)
        {
            int v = codes[k];
            if (v == CodeC && set != 'C') { set = 'C'; sb.Append("[C]"); continue; }
            if (v == CodeB && set != 'B') { set = 'B'; sb.Append("[B]"); continue; }
            if (v == CodeA && set != 'A') { set = 'A'; sb.Append("[A]"); continue; }
            if (v == Fnc1) { sb.Append("[FNC1]"); continue; }
            sb.Append(set == 'C' ? v.ToString("00") : ((char)(set == 'A' && v >= 64 ? v - 64 : v + 32)).ToString());
        }
        sb.Append($"[check {codes[^2]}][Stop]");
        return sb.ToString();
    }

    /// <summary>Reads one scan line of run lengths (bar first). Returns the text or null.</summary>
    public static string? Decode(IReadOnlyList<int> runs)
    {
        if (runs.Count < 6 * 3 + 7) return null;
        var codes = new List<int>();
        int i = 0;
        while (i + 6 <= runs.Count)
        {
            if (i + 7 == runs.Count)
            {
                codes.Add(Stop);
                break;
            }
            double unit = 0;
            for (int j = 0; j < 6; j++) unit += runs[i + j];
            unit /= 11.0;
            int best = -1;
            double bv = double.MaxValue;
            for (int k = 0; k < 106; k++)
            {
                double v = 0;
                for (int j = 0; j < 6; j++) v += Math.Abs(runs[i + j] / unit - Patterns[k][j]);
                if (v < bv) { bv = v; best = k; }
            }
            if (bv > 2.0) return null;
            codes.Add(best);
            i += 6;
        }
        if (codes.Count < 4 || codes[^1] != Stop || codes[0] < StartA || codes[0] > StartC) return null;
        int sum = codes[0];
        for (int k = 1; k < codes.Count - 2; k++) sum += k * codes[k];
        if (sum % 103 != codes[^2]) return null;
        var sb = new StringBuilder();
        char set = codes[0] == StartA ? 'A' : codes[0] == StartB ? 'B' : 'C';
        for (int k = 1; k < codes.Count - 2; k++)
        {
            int v = codes[k];
            if (set == 'C' && v < 100) { sb.Append(v.ToString("00")); continue; }
            if (v == CodeC) { set = 'C'; continue; }
            if (v == CodeB && set != 'B') { set = 'B'; continue; }
            if (v == CodeA && set != 'A') { set = 'A'; continue; }
            if (v == Fnc1) { sb.Append('\u001D'); continue; }
            sb.Append((char)(set == 'A' && v >= 64 ? v - 64 : v + 32));
        }
        return sb.ToString();
    }
}
