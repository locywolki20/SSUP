using System;
using System.Collections.Generic;
using System.Linq;

namespace MaxiCodeDecoder.Core;

public sealed class EncodeOutput
{
    public bool Ok { get; set; }
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public int Mode { get; set; }
    public string Text { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string Country { get; set; } = "";
    public string ServiceClass { get; set; } = "";
    public string SecondaryText { get; set; } = "";
    public int SecondaryUsed { get; set; }
    public int SecondaryCapacity { get; set; }
    public int[] Codewords { get; set; } = Array.Empty<int>();
}

/// <summary>
/// MaxiCode encoder (ISO/IEC 16023). Code-set selection follows the behaviour observed in real UPS symbols:
/// stay in code set A, single SHIFT B for '[' and '>', SHIFT E for EOT, PAD (33) to fill.
/// </summary>
public static class MaxiEncoder
{
    private const int PadA = 33, NsCode = 31;

    private static int IndexIn(int set, char ch)
    {
        var t = MaxiTables.CodeSets[set];
        for (int i = 0; i < 64; i++) if (t[i] == ch) return i;
        return -1;
    }

    private static bool OnlyB(char c) => IndexIn(0, c) < 0 && IndexIn(1, c) >= 0;
    private static bool OnlyA(char c) => IndexIn(0, c) >= 0 && IndexIn(1, c) < 0;

    private static int ExtSet(char c)
    {
        for (int s = 2; s <= 4; s++) if (IndexIn(s, c) >= 0) return s;
        return -1;
    }

    private static int DigitRun(string s, int i)
    {
        int n = 0;
        while (i + n < s.Length && s[i + n] >= '0' && s[i + n] <= '9') n++;
        return n;
    }

    public static List<int> EncodeText(string s, bool numericShift, List<string> errors) => EncodeText(s, numericShift, errors, out _);

    /// <summary>Encodes text into data codewords (code sets A–E, shifts, latches, numeric shift).</summary>
    public static List<int> EncodeText(string s, bool numericShift, List<string> errors, out int finalSet)
    {
        var o = new List<int>();
        int set = 0; // 0 A, 1 B, 2..4 locked C/D/E
        for (int i = 0; i < s.Length;)
        {
            char ch = s[i];

            if (numericShift && DigitRun(s, i) >= 9)
            {
                long v = long.Parse(s.Substring(i, 9));
                o.Add(NsCode);
                for (int k = 4; k >= 0; k--) o.Add((int)((v >> (6 * k)) & 0x3F));
                i += 9;
                continue;
            }

            int cur = IndexIn(set, ch);
            if (cur >= 0) { o.Add(cur); i++; continue; }

            if (set >= 2)
            {
                // leave a locked extended set: latch back to A or B
                if (IndexIn(0, ch) >= 0) { o.Add(58); set = 0; continue; }
                if (IndexIn(1, ch) >= 0) { o.Add(63); set = 1; continue; }
            }

            if (set == 0 && IndexIn(1, ch) >= 0)
            {
                bool nextB = i + 1 < s.Length && OnlyB(s[i + 1]);
                if (nextB) { o.Add(63); set = 1; }
                else o.Add(59);
                o.Add(IndexIn(1, ch));
                i++;
                continue;
            }

            if (set == 1 && IndexIn(0, ch) >= 0)
            {
                int run = 0;
                while (i + run < s.Length && IndexIn(1, s[i + run]) < 0 && IndexIn(0, s[i + run]) >= 0) run++;
                if (run >= 4) { o.Add(63); set = 0; continue; }
                o.Add(run == 1 ? 59 : run == 2 ? 56 : 57);
                for (int k = 0; k < run; k++) o.Add(IndexIn(0, s[i + k]));
                i += run;
                continue;
            }

            int ext = ExtSet(ch);
            if (ext < 0)
            {
                errors.Add($"Character U+{(int)ch:X4} '{ch}' cannot be encoded in MaxiCode code sets A–E");
                i++;
                continue;
            }
            int extRun = 0;
            while (i + extRun < s.Length && IndexIn(ext, s[i + extRun]) >= 0 && IndexIn(set < 2 ? set : 0, s[i + extRun]) < 0) extRun++;
            int shiftCode = 58 + ext; // SHIFT C = 60, D = 61, E = 62 – same index in every other set; in the target set this index is LOCK
            if (extRun >= 4)
            {
                o.Add(shiftCode);
                o.Add(IndexOfFunction(ext, MaxiTables.LOCK));
                set = ext;
                continue;
            }
            o.Add(shiftCode);
            o.Add(IndexIn(ext, ch));
            i++;
        }
        finalSet = set;
        return o;
    }

    /// <summary>Padding (33) is PAD only in code sets A/B: leave a locked C/D/E set first.
    /// Older UPS systems also write LATCH B (63) after EOT before the padding.</summary>
    private static void EndBeforePadding(List<int> data, int finalSet, int capacity, bool legacyPad)
    {
        if (data.Count >= capacity) return;
        if (finalSet >= 2) data.Add(58);
        else if (legacyPad && finalSet == 0) data.Add(63);
    }

    private static int IndexOfFunction(int set, int fn)
    {
        var t = MaxiTables.CodeSets[set];
        for (int i = 0; i < 64; i++) if (t[i] == fn) return i;
        return -1;
    }

    private static void SetBits(int[] dw, int[] bits, long value)
    {
        for (int i = 0; i < bits.Length; i++)
        {
            int bit = bits[i] - 1;
            if (((value >> (bits.Length - 1 - i)) & 1) != 0) dw[bit / 6] |= 1 << (5 - bit % 6);
        }
    }

    public static int[] PrimaryScm(int mode, string postal, int country, int service)
    {
        var prim = new int[10];
        if (mode == 2)
        {
            SetBits(prim, MaxiTables.PostCode2Bits, postal.Length == 0 ? 0 : long.Parse(postal));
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
        return prim;
    }

    public static int[] Assemble(int[] prim10, List<int> sec, int secData)
    {
        sec = sec.ToList();
        while (sec.Count < secData) sec.Add(PadA);
        var cw = new int[144];
        Array.Copy(ReedSolomon64.Encode(prim10, 10), cw, 20);
        int ecc = 124 - secData;
        for (int parity = 0; parity < 2; parity++)
        {
            var d = Enumerable.Range(0, secData / 2).Select(j => sec[2 * j + parity]).ToArray();
            var blk = ReedSolomon64.Encode(d, ecc / 2);
            for (int j = 0; j < blk.Length; j++) cw[20 + 2 * j + parity] = blk[j];
        }
        return cw;
    }

    /// <summary>
    /// Encodes a complete message. For modes 2/3 the text must be a structured carrier message:
    /// "[)&gt;RS01GSyy" + postal GS country GS service GS rest (exactly what the decoder outputs), or postal GS country GS service GS rest.
    /// mode 0 = automatic (2 for numeric postal codes, 3 otherwise, 4 for non-SCM text).
    /// </summary>
    public static EncodeOutput Encode(string text, int mode = 0, bool numericShift = true, bool legacyPad = false)
    {
        var res = new EncodeOutput { Text = text };
        const string header = "[)>\u001E01\u001D";
        bool hasHeader = text.Length >= 9 && text.StartsWith(header);
        int fieldStart = hasHeader ? 9 : 0;

        string? postal = null, country = null, service = null, secondary = text;
        if (mode == 0 || mode == 2 || mode == 3)
        {
            var parts = text.Substring(fieldStart).Split('\u001D', 4);
            if (parts.Length == 4 && parts[1].Length is >= 1 and <= 3 && parts[2].Length is >= 1 and <= 3
                && parts[1].All(char.IsDigit) && parts[2].All(char.IsDigit))
            {
                postal = parts[0]; country = parts[1]; service = parts[2];
                secondary = (hasHeader ? text.Substring(0, 9) : "") + parts[3];
            }
            else if (mode == 2 || mode == 3)
            {
                res.Errors.Add("Modes 2/3 need a structured carrier message: [)>RS01GS96 + postal GS country GS service GS …");
                return res;
            }
            if (mode == 0) mode = postal == null ? 4 : postal.Length > 0 && postal.Length <= 9 && postal.All(char.IsDigit) ? 2 : 3;
        }
        res.Mode = mode;

        int secData = mode == 5 ? 68 : 84;
        List<int> data;
        int[] prim;
        if (mode == 2 || mode == 3)
        {
            if (mode == 2 && (postal!.Length > 9 || !postal.All(char.IsDigit)))
                res.Errors.Add("Mode 2 needs a numeric postal code of at most 9 digits");
            if (mode == 3)
            {
                foreach (char c in postal!)
                    if (IndexIn(0, c) < 0 || c is '\r' or '\u001C' or '\u001D' or '\u001E')
                        res.Errors.Add($"Postal code character '{c}' is not allowed in mode 3 (use A–Z, 0–9, space)");
                if (postal.Length > 6) res.Warnings.Add($"Mode 3 stores only 6 postal-code characters – '{postal}' is stored as '{postal.Substring(0, 6)}'");
            }
            int ctry = int.Parse(country!), svc = int.Parse(service!);
            res.PostalCode = mode == 3 ? postal!.PadRight(6).Substring(0, 6) : postal!;
            res.Country = ctry.ToString("000");
            res.ServiceClass = svc.ToString("000");
            if (res.Errors.Count > 0) return res;
            prim = PrimaryScm(mode, postal!, ctry, svc);
            res.SecondaryText = secondary;
            data = EncodeText(secondary, numericShift, res.Errors, out int fin);
            EndBeforePadding(data, fin, secData, legacyPad);
        }
        else if (mode is 4 or 5 or 6)
        {
            var all = new List<int> { mode };
            all.AddRange(EncodeText(text, numericShift, res.Errors, out int fin));
            EndBeforePadding(all, fin, 10 + secData, legacyPad);
            res.SecondaryText = text;
            prim = all.Take(10).ToArray();
            if (prim.Length < 10) prim = prim.Concat(Enumerable.Repeat(PadA, 10 - prim.Length)).ToArray();
            data = all.Skip(10).ToList();
        }
        else
        {
            res.Errors.Add($"Unsupported mode {mode}");
            return res;
        }

        res.SecondaryUsed = data.Count;
        res.SecondaryCapacity = secData;
        if (data.Count > secData)
            res.Errors.Add($"Message too long: needs {data.Count} secondary codewords, mode {mode} holds {secData}");
        if (res.Errors.Count > 0) return res;

        res.Codewords = Assemble(prim, data, secData);
        res.Ok = true;
        return res;
    }
}
