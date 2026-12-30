using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MaxiCodeDecoder.Core;

namespace MaxiCodeDecoder.Ups;

public sealed class UpsField
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Visible { get; set; } = "";
    public string Meaning { get; set; } = "";
    public int Start { get; set; } = -1;
    public int Length { get; set; }
}

public sealed class UpsInfo
{
    public bool IsIso15434 { get; set; }
    public bool IsUps { get; set; }
    public string Summary { get; set; } = "";
    public List<UpsField> Fields { get; set; } = new();
    public string? TrackingFull { get; set; }
    public bool? TrackingCheckOk { get; set; }
    public string? TrackingNote { get; set; }
    public List<string> Warnings { get; set; } = new();
}

public static class UpsParser
{
    private const char GS = '\u001D', RS = '\u001E', EOT = '\u0004';

    private static readonly (string Key, string Name)[] Format01 =
    {
        ("postal", "Ship-to postal code"),
        ("country", "Ship-to country (ISO 3166 numeric)"),
        ("service", "Class of service"),
        ("tracking", "Tracking number"),
        ("scac", "Carrier SCAC"),
        ("shipper", "UPS shipper (account) number"),
        ("pickupDay", "Julian day of pickup"),
        ("shipmentId", "Shipment ID"),
        ("package", "Package n/x"),
        ("weight", "Package weight"),
        ("addrValid", "Address validation"),
        ("street", "Ship-to street address"),
        ("city", "Ship-to city"),
        ("state", "Ship-to state / province"),
    };

    public static UpsInfo Parse(MessageResult msg)
    {
        var info = new UpsInfo();
        string t = msg.Text;

        if (t.StartsWith("[)>" + RS))
        {
            info.IsIso15434 = true;
            Add(info, t, "header", "Message header", 0, 4, "ISO/IEC 15434 envelope start  [)> + RS");
            int pos = 4;
            while (pos + 2 <= t.Length && t[pos] != EOT)
            {
                string fmt = t.Substring(pos, 2);
                int recEnd = t.IndexOf(RS, pos);
                if (recEnd < 0) recEnd = t.IndexOf(EOT, pos);
                if (recEnd < 0) { recEnd = t.Length; info.Warnings.Add("Record separator (RS) missing at end of format envelope"); }
                bool hasGs = pos + 2 < t.Length && t[pos + 2] == GS;
                Add(info, t, "format", "Format header", pos, hasGs ? 3 : 2, FormatName(fmt));
                int dataStart = pos + (hasGs ? 3 : 2);
                var elems = SplitWithPos(t, dataStart, recEnd);
                if (fmt == "01") ParseFormat01(info, msg, t, elems);
                else
                    for (int i = 0; i < elems.Count; i++)
                        Add(info, t, $"f{fmt}e{i}", $"Format {fmt} data element {i + 1}", elems[i].Start, elems[i].Value.Length, "");
                if (recEnd < t.Length && t[recEnd] == RS) Add(info, t, "rs", "Record separator", recEnd, 1, "RS – end of format envelope");
                pos = recEnd + 1;
            }
            if (pos < t.Length && t[pos] == EOT) Add(info, t, "eot", "End of message", pos, 1, "EOT – end of transmission");
            else info.Warnings.Add("EOT (end of transmission) missing");
        }
        else if (msg.Primary != null)
        {
            var p = msg.Primary;
            int o = 0;
            Add(info, t, "postal", "Ship-to postal code", o, p.PostalCode.Length, PostalMeaning(p.PostalCode, msg.Mode)); o += p.PostalCode.Length + 1;
            Add(info, t, "country", "Ship-to country (ISO 3166 numeric)", o, 3, Countries.Name(p.Country)); o += 4;
            Add(info, t, "service", "Class of service", o, 3, Services.Name(p.ServiceClass)); o += 4;
            if (o < t.Length) Add(info, t, "secondary", "Secondary message (no ISO 15434 header)", o, t.Length - o, "");
        }
        else
        {
            info.Summary = "Not a structured carrier message – free text / data symbol.";
        }

        // map characters to fields
        foreach (var c in msg.Chars)
        {
            if (c.OutStart < 0) continue;
            var f = info.Fields.FirstOrDefault(x => x.Start <= c.OutStart && c.OutStart < x.Start + Math.Max(1, x.Length));
            c.Field = f?.Name ?? (t.Length > c.OutStart && t[c.OutStart] == GS ? "Field separator (GS)" : null);
        }

        info.IsUps = info.Fields.Any(f => f.Key == "scac" && f.Value == "UPSN");
        if (info.IsIso15434 && info.Fields.Any(f => f.Key == "postal"))
        {
            string Get(string k) => info.Fields.FirstOrDefault(f => f.Key == k)?.Value ?? "";
            info.Summary = $"{(info.IsUps ? "UPS" : "Carrier")} package → {Get("postal")} / {Countries.Name(Get("country"))} · {Services.Name(Get("service"))}";
        }
        else if (string.IsNullOrEmpty(info.Summary) && msg.Primary != null)
            info.Summary = $"Structured carrier message → {msg.Primary.PostalCode} / {Countries.Name(msg.Primary.Country)} · service {msg.Primary.ServiceClass}";

        Tracking(info);
        return info;
    }

    private static void ParseFormat01(UpsInfo info, MessageResult msg, string t, List<(int Start, string Value)> elems)
    {
        if (elems.Count == 0) return;
        var first = elems[0];
        if (first.Value.Length >= 2)
        {
            Add(info, t, "version", "Format version (yy)", first.Start, 2, first.Value.Substring(0, 2) == "96"
                ? "96 = ANSI MH10.8.3 transportation data format (1996)" : "transportation data format version");
            elems[0] = (first.Start + 2, first.Value.Substring(2));
        }
        for (int i = 0; i < elems.Count; i++)
        {
            var (start, value) = elems[i];
            string key = i < Format01.Length ? Format01[i].Key : $"extra{i}";
            string name = i < Format01.Length ? Format01[i].Name : $"Additional data element {i + 1}";
            Add(info, t, key, name, start, value.Length, Meaning(key, value, msg));
        }
        if (msg.Primary != null)
        {
            string Get(string k) => info.Fields.FirstOrDefault(f => f.Key == k)?.Value ?? "";
            if (Get("postal") != msg.Primary.PostalCode) info.Warnings.Add("Postal code differs between primary and secondary message");
        }
    }

    private static string Meaning(string key, string v, MessageResult msg)
    {
        switch (key)
        {
            case "postal": return PostalMeaning(v, msg.Mode);
            case "country": return Countries.Name(v);
            case "service": return Services.Name(v);
            case "tracking": return v.StartsWith("1Z") ? "UPS tracking reference (1Z + package number + check digit)" : "";
            case "scac": return v == "UPSN" ? "UPSN = United Parcel Service" : "Standard Carrier Alpha Code";
            case "shipper": return "6-character UPS account number of the shipper";
            case "pickupDay":
                if (int.TryParse(v, out int d) && d >= 1 && d <= 366)
                {
                    int year = DateTime.Today.Year;
                    var date = new DateTime(year, 1, 1).AddDays(d - 1);
                    if (date > DateTime.Today.AddDays(7)) date = new DateTime(year - 1, 1, 1).AddDays(d - 1);
                    return $"day {d} of the year → {date.ToString("ddd dd MMM yyyy", CultureInfo.InvariantCulture)} (year assumed)";
                }
                return "";
            case "shipmentId": return v.Length == 0 ? "(empty)" : "";
            case "package":
            {
                var parts = v.Split('/');
                return parts.Length == 2 ? $"package {parts[0]} of {parts[1]}" : "";
            }
            case "weight": return v.Length == 0 ? "(empty)" : $"{v} (whole units – lb for US shipments)";
            case "addrValid": return v == "Y" ? "Y = ship-to address was validated" : v == "N" ? "N = address not validated" : "";
            default: return v.Length == 0 ? "(empty)" : "";
        }
    }

    private static string PostalMeaning(string v, int mode)
    {
        if (mode == 2 && v.Length == 9) return $"ZIP+4 {v.Substring(0, 5)}-{v.Substring(5)}";
        if (mode == 2 && v.Length == 5) return $"ZIP {v}";
        return mode == 3 ? "alphanumeric postal code (max 6 chars in primary message)" : "";
    }

    private static void Tracking(UpsInfo info)
    {
        string Get(string k) => info.Fields.FirstOrDefault(f => f.Key == k)?.Value ?? "";
        string tr = Get("tracking"), shipper = Get("shipper"), svc = Get("service");
        if (!tr.StartsWith("1Z")) return;
        string? full = null;
        if (tr.Length == 18) full = tr;
        else if (tr.Length == 10 && shipper.Length == 6 && svc.Length == 3)
            full = "1Z" + shipper + svc.Substring(1) + tr.Substring(2);
        if (full == null) { info.TrackingNote = "Could not rebuild an 18-character 1Z number from the fields."; return; }
        bool ok = CheckDigitOk(full);
        info.TrackingFull = full;
        info.TrackingCheckOk = ok;
        info.TrackingNote = tr.Length == 18
            ? (ok ? "Check digit valid." : "Check digit does NOT match.")
            : ok ? "Rebuilt as 1Z + shipper number + service indicator + package number – check digit valid."
                 : "Rebuilt as 1Z + shipper number + service indicator + package number – check digit does not match, so the service indicator probably differs from the class of service.";
    }

    public static bool CheckDigitOk(string full)
    {
        if (full.Length != 18) return false;
        int sum = 0;
        for (int i = 2; i < 17; i++)
        {
            char ch = char.ToUpperInvariant(full[i]);
            int v = char.IsDigit(ch) ? ch - '0' : ch >= 'A' && ch <= 'Z' ? (ch - 63) % 10 : -100;
            if (v < 0) return false;
            sum += (i - 2) % 2 == 0 ? v : 2 * v;
        }
        int check = (10 - sum % 10) % 10;
        return full[17] - '0' == check;
    }

    private static List<(int Start, string Value)> SplitWithPos(string t, int start, int end)
    {
        var list = new List<(int, string)>();
        int s = start;
        for (int i = start; i <= end; i++)
        {
            if (i == end || t[i] == GS)
            {
                list.Add((s, t.Substring(s, i - s)));
                s = i + 1;
            }
        }
        return list;
    }

    private static void Add(UpsInfo info, string t, string key, string name, int start, int len, string meaning)
    {
        len = Math.Max(0, Math.Min(len, t.Length - start));
        string v = start >= 0 && start <= t.Length ? t.Substring(start, len) : "";
        info.Fields.Add(new UpsField { Key = key, Name = name, Value = v, Visible = MaxiTables.Visible(v), Meaning = meaning, Start = start, Length = len });
    }

    private static string FormatName(string fmt) => fmt switch
    {
        "01" => "01 = Transportation (ANSI MH10.8.3) – used by UPS",
        "02" => "02 = Complete EDI message",
        "03" => "03 = Structured data (EDI X12)",
        "04" => "04 = Structured data (EDIFACT)",
        "05" => "05 = GS1 Application Identifiers",
        "06" => "06 = ASC MH10 Data Identifiers",
        "07" => "07 = Free-form text",
        _ => $"{fmt} = format"
    };
}
