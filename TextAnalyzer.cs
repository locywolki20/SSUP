using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MaxiCodeDecoder.Core;
using MaxiCodeDecoder.Ups;

namespace MaxiCodeDecoder;

/// <summary>Analyses a raw data string (e.g. pasted from a hand scanner) without an image.</summary>
public static class TextAnalyzer
{
    private static readonly Dictionary<string, char> Names = new()
    {
        ["NUL"] = '\0', ["EOT"] = '\u0004', ["CR"] = '\r', ["LF"] = '\n', ["FS"] = '\u001C', ["GS"] = '\u001D',
        ["RS"] = '\u001E', ["US"] = '\u001F', ["ESC"] = '\u001B', ["HT"] = '\t',
    };

    public static string Unescape(string s)
    {
        s = s.Replace('\u241E', '\u001E').Replace('\u241D', '\u001D').Replace('\u2404', '\u0004').Replace('\u241C', '\u001C');
        s = Regex.Replace(s, @"<(NUL|EOT|CR|LF|FS|GS|RS|US|ESC|HT)>", m => Names[m.Groups[1].Value].ToString(), RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\\x([0-9A-Fa-f]{2})|\\u([0-9A-Fa-f]{4})", m =>
            ((char)int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value, NumberStyles.HexNumber)).ToString());
        s = Regex.Replace(s, @"\^(\d{3})", m => ((char)int.Parse(m.Groups[1].Value)).ToString());
        return s.TrimEnd('\r', '\n');
    }

    public static object Analyze(string input)
    {
        string text = Unescape(input);
        var msg = new MessageResult { Text = text, Visible = MaxiTables.Visible(text), ModeName = "Text input (no symbol)" };
        msg.Hex = string.Join(" ", Encoding.UTF8.GetBytes(text).Select(b => b.ToString("X2")));
        for (int i = 0; i < text.Length; i++)
            msg.Chars.Add(new CharInfo
            {
                Seq = i + 1, Kind = "char", Set = "–", Output = text[i].ToString(), Display = MaxiTables.Visible(text[i]),
                Note = MaxiTables.IsControl(text[i]) ? MaxiTables.ControlName(text[i]) : $"U+{(int)text[i]:X4}", OutStart = i,
            });
        var ups = UpsParser.Parse(msg);
        return new { message = msg, ups };
    }
}
