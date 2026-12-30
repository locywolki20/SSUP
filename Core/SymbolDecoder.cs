using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MaxiCodeDecoder.Core;

public sealed class CodewordInfo
{
    public int Index { get; set; }
    public int Raw { get; set; }
    public int Value { get; set; }
    public string Block { get; set; } = "";
    public bool IsEcc { get; set; }
    public bool Corrected { get; set; }
    public string Binary => Convert.ToString(Value, 2).PadLeft(6, '0');
    public string RawBinary => Convert.ToString(Raw, 2).PadLeft(6, '0');
}

public sealed class RsBlockInfo
{
    public string Name { get; set; } = "";
    public int DataCodewords { get; set; }
    public int EccCodewords { get; set; }
    public int Capacity { get; set; }
    public int ErrorsCorrected { get; set; }
    public bool Ok { get; set; }
    public List<int> CorrectedCodewords { get; set; } = new();
}

public sealed class BitFieldInfo
{
    public string Name { get; set; } = "";
    public int[] Bits { get; set; } = Array.Empty<int>();
    public string Binary { get; set; } = "";
    public long Value { get; set; }
    public string Text { get; set; } = "";
}

public sealed class PrimaryInfo
{
    public string PostalCode { get; set; } = "";
    public string Country { get; set; } = "";
    public string ServiceClass { get; set; } = "";
    public List<BitFieldInfo> Fields { get; set; } = new();
}

public sealed class CharInfo
{
    public int Seq { get; set; }
    public List<int> Codewords { get; set; } = new();
    public List<int> Values { get; set; } = new();
    public string Set { get; set; } = "";
    public string Kind { get; set; } = "char";
    public string Output { get; set; } = "";
    public string Display { get; set; } = "";
    public string Note { get; set; } = "";
    public int OutStart { get; set; } = -1;
    public string? Field { get; set; }
}

public sealed class MessageResult
{
    public int Mode { get; set; }
    public string ModeName { get; set; } = "";
    public string Text { get; set; } = "";
    public string Visible { get; set; } = "";
    public string Hex { get; set; } = "";
    public string RawHex { get; set; } = "";
    public List<CharInfo> Chars { get; set; } = new();
    public PrimaryInfo? Primary { get; set; }
    public List<int> Ecis { get; set; } = new();
    public int? AppendIndex { get; set; }
    public int? AppendCount { get; set; }
}

public sealed class SymbolDecodeResult
{
    public bool Ok { get; set; }
    public bool PrimaryOk { get; set; }
    public string? Error { get; set; }
    public int Mode { get; set; }
    public string ModeName { get; set; } = "";
    public int TotalCorrected { get; set; }
    public int[] RawCodewords { get; set; } = Array.Empty<int>();
    public int[] Codewords { get; set; } = Array.Empty<int>();
    public List<CodewordInfo> CodewordInfos { get; set; } = new();
    public List<RsBlockInfo> Blocks { get; set; } = new();
    public MessageResult? Message { get; set; }
}

public static class SymbolDecoder
{
    public static int[] ReadCodewords(bool[,] dark)
    {
        var cw = new int[144];
        for (int r = 0; r < MaxiTables.Rows; r++)
            for (int c = 0; c < MaxiTables.Cols; c++)
            {
                int bit = MaxiTables.BitNr[r, c];
                if (bit >= 0 && dark[r, c]) cw[bit / 6] |= 1 << (5 - bit % 6);
            }
        return cw;
    }

    public static bool[,] WriteModules(int[] codewords)
    {
        var dark = new bool[MaxiTables.Rows, MaxiTables.Cols];
        for (int r = 0; r < MaxiTables.Rows; r++)
            for (int c = 0; c < MaxiTables.Cols; c++)
            {
                int bit = MaxiTables.BitNr[r, c];
                if (bit >= 0) dark[r, c] = (codewords[bit / 6] & (1 << (5 - bit % 6))) != 0;
                else if (bit == MaxiTables.FixedDark) dark[r, c] = true;
            }
        return dark;
    }

    public static SymbolDecodeResult Decode(bool[,] dark) => DecodeCodewords(ReadCodewords(dark));

    public static SymbolDecodeResult DecodeCodewords(int[] raw)
    {
        var res = new SymbolDecodeResult { RawCodewords = (int[])raw.Clone() };
        var cw = (int[])raw.Clone();
        var infos = new CodewordInfo[144];
        for (int i = 0; i < 144; i++) infos[i] = new CodewordInfo { Index = i, Raw = raw[i] };
        for (int i = 0; i < 20; i++) { infos[i].Block = "Primary"; infos[i].IsEcc = i >= 10; }

        var prim = new int[20];
        Array.Copy(cw, prim, 20);
        var pfix = ReedSolomon64.Decode(prim, 10);
        var pBlock = new RsBlockInfo { Name = "Primary (EEC)", DataCodewords = 10, EccCodewords = 10, Capacity = 5, Ok = pfix != null };
        res.Blocks.Add(pBlock);
        if (pfix == null)
        {
            res.Error = "Primary message Reed-Solomon check failed (more than 5 codeword errors, or wrong orientation)";
            res.Mode = cw[0] & 0x0F;
            FinishInfos(res, cw, infos);
            return res;
        }
        Array.Copy(prim, cw, 20);
        pBlock.ErrorsCorrected = pfix.Count;
        pBlock.CorrectedCodewords = pfix.Select(f => f.Position).ToList();
        res.PrimaryOk = true;

        int mode = cw[0] & 0x0F;
        res.Mode = mode;
        res.ModeName = MaxiTables.ModeName(mode);
        int dataCw, eccCw;
        switch (mode)
        {
            case 2: case 3: case 4: case 6: dataCw = 84; eccCw = 40; break;
            case 5: dataCw = 68; eccCw = 56; break;
            default:
                res.Error = $"Invalid mode {mode}";
                FinishInfos(res, cw, infos);
                return res;
        }
        for (int i = 0; i < 124; i++)
        {
            infos[20 + i].Block = i % 2 == 0 ? "Secondary-Even" : "Secondary-Odd";
            infos[20 + i].IsEcc = i >= dataCw;
        }

        bool secOk = true;
        for (int parity = 0; parity < 2; parity++)
        {
            int total = (dataCw + eccCw) / 2;
            var blk = new int[total];
            for (int j = 0; j < total; j++) blk[j] = cw[20 + 2 * j + parity];
            var fix = ReedSolomon64.Decode(blk, eccCw / 2);
            var bi = new RsBlockInfo
            {
                Name = parity == 0 ? "Secondary EVEN" : "Secondary ODD",
                DataCodewords = dataCw / 2, EccCodewords = eccCw / 2, Capacity = eccCw / 4, Ok = fix != null,
            };
            res.Blocks.Add(bi);
            if (fix == null) { secOk = false; continue; }
            for (int j = 0; j < total; j++) cw[20 + 2 * j + parity] = blk[j];
            bi.ErrorsCorrected = fix.Count;
            bi.CorrectedCodewords = fix.Select(f => 20 + 2 * f.Position + parity).ToList();
        }

        var dw = new int[10 + dataCw];
        Array.Copy(cw, 0, dw, 0, 10);
        Array.Copy(cw, 20, dw, 10, dataCw);

        if (!secOk)
        {
            res.Error = "Secondary message Reed-Solomon check failed – only the primary message could be recovered";
            if (mode == 2 || mode == 3)
                res.Message = new MessageResult { Mode = mode, ModeName = res.ModeName, Primary = ParsePrimary(dw, mode) };
            FinishInfos(res, cw, infos);
            return res;
        }

        try
        {
            res.Message = MessageDecoder.Decode(dw, mode);
            res.Ok = true;
        }
        catch (Exception ex)
        {
            res.Error = "Bit stream error: " + ex.Message;
        }
        FinishInfos(res, cw, infos);
        return res;
    }

    private static void FinishInfos(SymbolDecodeResult res, int[] cw, CodewordInfo[] infos)
    {
        for (int i = 0; i < 144; i++)
        {
            infos[i].Value = cw[i];
            infos[i].Corrected = cw[i] != infos[i].Raw;
        }
        res.Codewords = cw;
        res.CodewordInfos = infos.ToList();
        res.TotalCorrected = res.Blocks.Sum(b => b.ErrorsCorrected);
        if (string.IsNullOrEmpty(res.ModeName)) res.ModeName = MaxiTables.ModeName(res.Mode);
    }

    internal static int GetBit(int[] dw, int bit)
    {
        bit--;
        return (dw[bit / 6] & (1 << (5 - bit % 6))) == 0 ? 0 : 1;
    }

    internal static long GetInt(int[] dw, int[] bits)
    {
        long v = 0;
        foreach (int b in bits) v = (v << 1) | (long)GetBit(dw, b);
        return v;
    }

    private static BitFieldInfo Field(int[] dw, string name, int[] bits, string text)
    {
        var sb = new StringBuilder();
        foreach (int b in bits) sb.Append(GetBit(dw, b));
        return new BitFieldInfo { Name = name, Bits = bits, Binary = sb.ToString(), Value = GetInt(dw, bits), Text = text };
    }

    public static PrimaryInfo ParsePrimary(int[] dw, int mode)
    {
        var p = new PrimaryInfo();
        p.Fields.Add(Field(dw, "Mode", MaxiTables.ModeBits, (dw[0] & 0x0F).ToString()));
        if (mode == 2)
        {
            long len = Math.Min(GetInt(dw, MaxiTables.PostCode2LengthBits), 9);
            long val = GetInt(dw, MaxiTables.PostCode2Bits);
            string s = val.ToString().PadLeft((int)len, '0');
            if (s.Length > len) s = s.Substring(0, (int)len);
            p.PostalCode = s;
            p.Fields.Add(Field(dw, "Postal code length", MaxiTables.PostCode2LengthBits, len.ToString()));
            p.Fields.Add(Field(dw, "Postal code (binary number)", MaxiTables.PostCode2Bits, s));
        }
        else
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 6; i++)
            {
                int v = (int)GetInt(dw, MaxiTables.PostCode3Bits[i]);
                char ch = (char)MaxiTables.CodeSets[0][v];
                sb.Append(ch);
                p.Fields.Add(Field(dw, $"Postal code char {i + 1} (code set A)", MaxiTables.PostCode3Bits[i], MaxiTables.Visible(ch)));
            }
            p.PostalCode = sb.ToString();
        }
        p.Country = Math.Min(GetInt(dw, MaxiTables.CountryBits), 999).ToString("000");
        p.ServiceClass = Math.Min(GetInt(dw, MaxiTables.ServiceBits), 999).ToString("000");
        p.Fields.Add(Field(dw, "Country code (ISO 3166)", MaxiTables.CountryBits, p.Country));
        p.Fields.Add(Field(dw, "Service class", MaxiTables.ServiceBits, p.ServiceClass));
        return p;
    }
}

public static class MessageDecoder
{
    static MessageDecoder()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private static int CwIndex(int dwIndex) => dwIndex < 10 ? dwIndex : dwIndex + 10;

    public static MessageResult Decode(int[] dw, int mode)
    {
        var res = new MessageResult { Mode = mode, ModeName = MaxiTables.ModeName(mode) };
        var chars = new List<CharInfo>();
        var segments = new List<(int Eci, List<byte> Bytes)> { (-1, new List<byte>()) };

        int start, len;
        switch (mode)
        {
            case 2: case 3: start = 10; len = 84; res.Primary = SymbolDecoder.ParsePrimary(dw, mode); break;
            case 5: start = 1; len = 77; break;
            default: start = 1; len = 93; break;
        }

        int shift = -1, set = 0, lastset = 0;
        int end = start + len;
        for (int i = start; i < end; i++)
        {
            int v = dw[i];
            int c = MaxiTables.CodeSets[set][v];
            var ci = new CharInfo { Set = MaxiTables.SetNames[set] };
            ci.Codewords.Add(CwIndex(i));
            ci.Values.Add(v);
            switch (c)
            {
                case MaxiTables.LCHA:
                    set = 0; shift = -1; ci.Kind = "function"; ci.Display = "LATCH A"; ci.Note = "Latch to code set A";
                    break;
                case MaxiTables.LCHB:
                    set = 1; shift = -1; ci.Kind = "function"; ci.Display = "LATCH B"; ci.Note = "Latch to code set B";
                    break;
                case MaxiTables.SHA: case MaxiTables.SHB: case MaxiTables.SHC: case MaxiTables.SHD: case MaxiTables.SHE:
                    lastset = set; set = c - MaxiTables.SHA; shift = 1;
                    ci.Kind = "function"; ci.Display = MaxiTables.FunctionName(c);
                    ci.Note = $"Next character from code set {MaxiTables.SetNames[set]}";
                    break;
                case MaxiTables.TWSA:
                    lastset = set; set = 0; shift = 2; ci.Kind = "function"; ci.Display = "2× SHIFT A"; ci.Note = "Next 2 characters from code set A";
                    break;
                case MaxiTables.TRSA:
                    lastset = set; set = 0; shift = 3; ci.Kind = "function"; ci.Display = "3× SHIFT A"; ci.Note = "Next 3 characters from code set A";
                    break;
                case MaxiTables.LOCK:
                    shift = -1; ci.Kind = "function"; ci.Display = "LOCK-IN"; ci.Note = $"Lock in code set {MaxiTables.SetNames[set]}";
                    break;
                case MaxiTables.NS:
                {
                    if (i + 5 >= end) throw new FormatException("Truncated numeric shift");
                    long val = 0;
                    for (int k = 1; k <= 5; k++)
                    {
                        val = (val << 6) | (long)dw[i + k];
                        ci.Codewords.Add(CwIndex(i + k));
                        ci.Values.Add(dw[i + k]);
                    }
                    string digits = val.ToString().PadLeft(9, '0');
                    if (digits.Length > 9) digits = digits.Substring(digits.Length - 9);
                    i += 5;
                    ci.Kind = "ns"; ci.Output = digits; ci.Display = digits;
                    ci.Note = $"Numeric shift: 5 codewords = 30-bit value {val} → 9 digits";
                    break;
                }
                case MaxiTables.ECI:
                {
                    int first = Next(dw, ref i, end, ci);
                    int eci;
                    if ((first & 0x20) == 0) eci = first;
                    else
                    {
                        int second = Next(dw, ref i, end, ci);
                        if ((first & 0x10) == 0) eci = ((first & 0x0F) << 6) | second;
                        else
                        {
                            int third = Next(dw, ref i, end, ci);
                            if ((first & 0x08) == 0) eci = ((first & 0x07) << 12) | (second << 6) | third;
                            else
                            {
                                int fourth = Next(dw, ref i, end, ci);
                                eci = ((first & 0x03) << 18) | (second << 12) | (third << 6) | fourth;
                            }
                        }
                    }
                    res.Ecis.Add(eci);
                    segments.Add((eci, new List<byte>()));
                    ci.Kind = "eci"; ci.Display = $"ECI {eci:000000}"; ci.Note = $"Extended Channel Interpretation → {EciName(eci)}";
                    break;
                }
                case MaxiTables.PAD:
                    if (i == start && i + 1 < end)
                    {
                        int b = dw[++i];
                        ci.Codewords.Add(CwIndex(i)); ci.Values.Add(b);
                        int idx = (b >> 3) & 0x07, cnt = (b & 0x07) + 1;
                        res.AppendIndex = idx; res.AppendCount = cnt;
                        ci.Kind = "append"; ci.Display = $"STRUCTURED APPEND {idx + 1}/{cnt}";
                        ci.Note = $"Symbol {idx + 1} of {cnt} in a structured-append sequence";
                    }
                    else
                    {
                        ci.Kind = "pad"; ci.Display = "PAD"; ci.Note = "Padding (end of data)";
                    }
                    shift = -1;
                    break;
                default:
                    ci.Kind = "char";
                    ci.Output = ((char)c).ToString();
                    ci.Display = MaxiTables.Visible((char)c);
                    ci.Note = DescribeChar((char)c);
                    break;
            }
            if (ci.Output.Length > 0)
                foreach (char ch in ci.Output) segments[^1].Bytes.Add((byte)ch);
            chars.Add(ci);
            if (shift-- == 0) set = lastset;
        }

        // collapse trailing padding into one entry
        int lastReal = chars.FindLastIndex(x => x.Kind != "pad");
        if (lastReal < chars.Count - 2)
        {
            var pads = chars.Skip(lastReal + 1).ToList();
            chars.RemoveRange(lastReal + 1, pads.Count);
            chars.Add(new CharInfo
            {
                Kind = "pad", Set = pads[0].Set, Display = $"PAD × {pads.Count}",
                Codewords = pads.SelectMany(p => p.Codewords).ToList(), Values = pads.SelectMany(p => p.Values).ToList(),
                Note = $"Padding: codewords {pads.First().Codewords[0]}–{pads.Last().Codewords[^1]} carry no data",
            });
        }

        // Mode 2/3: insert the primary message (postal code, country, service class)
        if (res.Primary != null)
        {
            var p = res.Primary;
            var virt = new List<CharInfo>
            {
                Virtual(p.PostalCode, "Postal code from primary message (codewords 0–9)", "primary"),
                Virtual("\u001D", "Field separator (inserted)", "primary-sep"),
                Virtual(p.Country, "Country code from primary message", "primary"),
                Virtual("\u001D", "Field separator (inserted)", "primary-sep"),
                Virtual(p.ServiceClass, "Service class from primary message", "primary"),
                Virtual("\u001D", "Field separator (inserted)", "primary-sep"),
            };
            string head = Latin1(segments[0].Bytes.Take(9).ToArray());
            int insertAt = 0;
            if (segments[0].Bytes.Count >= 9 && head.StartsWith("[)>\u001E01\u001D"))
            {
                int acc = 0;
                for (int k = 0; k < chars.Count; k++)
                {
                    acc += chars[k].Output.Length;
                    if (acc >= 9) { insertAt = k + 1; break; }
                }
                segments[0].Bytes.InsertRange(9, virt.SelectMany(x => x.Output.Select(ch => (byte)ch)));
            }
            else
            {
                segments[0].Bytes.InsertRange(0, virt.SelectMany(x => x.Output.Select(ch => (byte)ch)));
            }
            chars.InsertRange(insertAt, virt);
        }

        int pos = 0, seq = 1;
        foreach (var ci in chars)
        {
            ci.Seq = seq++;
            if (ci.Output.Length > 0) { ci.OutStart = pos; pos += ci.Output.Length; }
        }
        res.Chars = chars;

        var text = new StringBuilder();
        var allBytes = new List<byte>();
        foreach (var (eci, bytes) in segments)
        {
            text.Append(GetEncoding(eci).GetString(bytes.ToArray()));
            allBytes.AddRange(bytes);
        }
        res.Text = text.ToString();
        res.Visible = MaxiTables.Visible(res.Text);
        res.Hex = string.Join(" ", Encoding.UTF8.GetBytes(res.Text).Select(b => b.ToString("X2")));
        res.RawHex = string.Join(" ", allBytes.Select(b => b.ToString("X2")));
        return res;
    }

    private static int Next(int[] dw, ref int i, int end, CharInfo ci)
    {
        if (i + 1 >= end) throw new FormatException("Truncated ECI");
        int v = dw[++i];
        ci.Codewords.Add(CwIndex(i)); ci.Values.Add(v);
        return v;
    }

    private static CharInfo Virtual(string output, string note, string kind)
        => new() { Kind = kind, Set = "–", Output = output, Display = MaxiTables.Visible(output), Note = note };

    private static string Latin1(byte[] b) => Encoding.Latin1.GetString(b);

    private static string DescribeChar(char c)
    {
        if (c == '\u001D') return "GS – group separator (field delimiter)";
        if (c == '\u001E') return "RS – record separator";
        if (c == '\u0004') return "EOT – end of transmission";
        if (c == '\u001C') return "FS – file separator";
        if (c == '\r') return "CR – carriage return";
        if (c == ' ') return "space";
        string n = MaxiTables.ControlName(c);
        if (n.Length > 0) return n;
        return $"'{c}'  U+{(int)c:X4}";
    }

    public static string EciName(int eci) => eci switch
    {
        0 => "CP437 (2000)", 1 => "ISO-8859-1 (GLI)", 2 => "CP437", 3 => "ISO-8859-1", 4 => "ISO-8859-2", 5 => "ISO-8859-3",
        6 => "ISO-8859-4", 7 => "ISO-8859-5", 8 => "ISO-8859-6", 9 => "ISO-8859-7", 10 => "ISO-8859-8", 11 => "ISO-8859-9",
        12 => "ISO-8859-10", 13 => "ISO-8859-11", 15 => "ISO-8859-13", 16 => "ISO-8859-14", 17 => "ISO-8859-15",
        18 => "ISO-8859-16", 20 => "Shift_JIS", 21 => "windows-1250", 22 => "windows-1251", 23 => "windows-1252",
        24 => "windows-1256", 25 => "UTF-16BE", 26 => "UTF-8", 27 => "US-ASCII", 28 => "Big5", 29 => "GB2312",
        30 => "EUC-KR", 31 => "GBK", 32 => "GB18030", 33 => "UTF-16LE", 34 => "UTF-32BE", 35 => "UTF-32LE",
        170 => "ISO-646 invariant", 899 => "binary",
        _ => "unknown character set"
    };

    private static Encoding GetEncoding(int eci)
    {
        string name = eci switch
        {
            -1 or 1 or 3 or 899 => "iso-8859-1",
            0 or 2 => "ibm437",
            4 => "iso-8859-2", 5 => "iso-8859-3", 6 => "iso-8859-4", 7 => "iso-8859-5", 8 => "iso-8859-6",
            9 => "iso-8859-7", 10 => "iso-8859-8", 11 => "iso-8859-9", 13 => "windows-874", 15 => "iso-8859-13",
            17 => "iso-8859-15", 20 => "shift_jis", 21 => "windows-1250", 22 => "windows-1251", 23 => "windows-1252",
            24 => "windows-1256", 25 => "utf-16BE", 26 => "utf-8", 27 => "us-ascii", 28 => "big5", 29 => "gb2312",
            30 => "euc-kr", 31 => "gbk", 32 => "gb18030", 33 => "utf-16", 34 => "utf-32BE", 35 => "utf-32",
            _ => "iso-8859-1"
        };
        try { return Encoding.GetEncoding(name); }
        catch { return Encoding.Latin1; }
    }
}
