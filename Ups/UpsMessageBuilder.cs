using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace MaxiCodeDecoder.Ups;

/// <summary>Input for the encoder – the same data a UPS shipping system puts into the MaxiCode.</summary>
public sealed class UpsEncodeRequest
{
    public string Mode { get; set; } = "auto";      // auto | 2 | 3 | 4 | 5 | 6
    public bool Raw { get; set; }                    // true: encode RawText as-is
    public string? RawText { get; set; }
    public string? Postal { get; set; }
    public string? Country { get; set; }
    public string? Service { get; set; }
    public string? Tracking { get; set; }
    public string? Scac { get; set; }
    public string? Shipper { get; set; }
    public string? PickupDay { get; set; }
    public string? ShipmentId { get; set; }
    public string? PackageN { get; set; }
    public string? PackageX { get; set; }
    public string? Weight { get; set; }
    public string? AddrValid { get; set; }
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public bool Uppercase { get; set; } = true;
    public bool NumericShift { get; set; } = true;
    public string PadStyle { get; set; } = "current";  // current (ups.com 2026 labels) | legacy (LATCH B before padding)
    public bool UsZip4 { get; set; } = true;
    public double ModuleMm { get; set; } = Core.SymbolRenderer.NominalModuleMm;
    public int Dpi { get; set; } = 300;
    public double Fill { get; set; } = 0.88;
    public bool Antialias { get; set; }
    public int[]? Compare { get; set; }
}

public sealed class UpsBuildResult
{
    public string Text { get; set; } = "";
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public string? TrackingFull { get; set; }
    public bool? TrackingCheckOk { get; set; }
}

/// <summary>Builds the UPS MaxiCode message (ANSI MH10.8.3 format 01, version 96) from shipment fields.</summary>
public static class UpsMessageBuilder
{
    private const char GS = '\u001D', RS = '\u001E', EOT = '\u0004';

    public static UpsBuildResult Build(UpsEncodeRequest r)
    {
        var b = new UpsBuildResult();
        string U(string? s) => (r.Uppercase ? (s ?? "").ToUpperInvariant() : (s ?? "")).Trim();

        string postal = Regex.Replace(U(r.Postal), @"[\s\-]", "");
        if (postal != U(r.Postal)) b.Notes.Add($"Postal code normalised to '{postal}' (spaces/hyphens removed, as UPS does)");
        if (postal.Length == 0) b.Errors.Add("Postal code is required");

        string country = (r.Country ?? "").Trim();
        if (!Regex.IsMatch(country, @"^\d{1,3}$")) b.Errors.Add("Country must be the ISO 3166 numeric code (e.g. 840 USA, 276 Germany, 528 Netherlands)");
        else country = int.Parse(country).ToString("000");

        if (country == "840" && r.UsZip4 && Regex.IsMatch(postal, @"^\d{5}$"))
        {
            postal += "0000";
            b.Notes.Add($"US 5-digit ZIP extended to ZIP+4 '{postal}' (UPS writes 9 digits, e.g. 100110000)");
        }

        // tracking number: full 1Z (18) → shipper + service indicator + 10-character MaxiCode field
        string tracking = Regex.Replace(U(r.Tracking), @"\s", "");
        string shipper = Regex.Replace(U(r.Shipper), @"\s", "");
        string service = (r.Service ?? "").Trim();
        if (tracking.Length == 18 && tracking.StartsWith("1Z"))
        {
            b.TrackingFull = tracking;
            b.TrackingCheckOk = UpsParser.CheckDigitOk(tracking);
            if (b.TrackingCheckOk != true) b.Warnings.Add("The 1Z tracking number has an invalid check digit");
            string derivedShipper = tracking.Substring(2, 6), indicator = tracking.Substring(8, 2);
            if (shipper.Length == 0) { shipper = derivedShipper; b.Notes.Add($"Shipper number '{shipper}' taken from the tracking number"); }
            else if (shipper != derivedShipper) b.Warnings.Add($"Shipper number '{shipper}' differs from the one inside the tracking number ('{derivedShipper}')");
            if (service.Length == 0) { service = "0" + indicator; b.Notes.Add($"Class of service '{service}' derived from service indicator '{indicator}' in the tracking number"); }
            tracking = "1Z" + tracking.Substring(10);
            b.Notes.Add($"MaxiCode tracking field '{tracking}' = 1Z + package number + check digit (shipper and service are stored separately)");
        }
        else if (tracking.Length > 0 && !(tracking.Length == 10 && tracking.StartsWith("1Z")))
            b.Warnings.Add("UPS uses a 10-character tracking field (1Z + 8) – enter the full 18-character 1Z number to fill it automatically");
        if (tracking.Length == 10 && tracking.StartsWith("1Z") && shipper.Length == 6 && Regex.IsMatch(service, @"^\d{3}$") && b.TrackingFull == null)
        {
            b.TrackingFull = "1Z" + shipper + service.Substring(1) + tracking.Substring(2);
            b.TrackingCheckOk = UpsParser.CheckDigitOk(b.TrackingFull);
        }

        if (!Regex.IsMatch(service, @"^\d{1,3}$")) b.Errors.Add("Class of service must be a number (e.g. 001 Next Day Air, 003 Ground, 011/068/091 Standard)");
        else service = int.Parse(service).ToString("000");

        string pickup = (r.PickupDay ?? "").Trim();
        if (DateTime.TryParseExact(pickup, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) pickup = d.DayOfYear.ToString("000");
        else if (Regex.IsMatch(pickup, @"^\d{1,3}$")) pickup = int.Parse(pickup).ToString("000");
        else if (pickup.Length > 0) b.Errors.Add("Pickup day must be a date (yyyy-mm-dd) or a Julian day number 1–366");

        string n = (r.PackageN ?? "1").Trim(), x = (r.PackageX ?? "1").Trim();
        if (n.Length == 0) n = "1";
        if (x.Length == 0) x = "1";

        string weight = (r.Weight ?? "").Trim().Replace(',', '.');
        if (weight.Length > 0)
        {
            if (double.TryParse(weight, NumberStyles.Float, CultureInfo.InvariantCulture, out double w))
            {
                string wi = ((int)Math.Ceiling(w - 1e-9)).ToString(CultureInfo.InvariantCulture);
                if (wi != weight) b.Notes.Add($"Weight {weight} rounded up to whole units '{wi}' (UPS prints whole kg/lb)");
                weight = wi;
            }
            else b.Errors.Add("Weight must be a number");
        }

        string addr = U(r.AddrValid);
        if (addr.Length == 0) addr = "N";

        var fields = new[]
        {
            postal, country, service, tracking, string.IsNullOrWhiteSpace(r.Scac) ? "UPSN" : U(r.Scac), shipper, pickup,
            U(r.ShipmentId), $"{n}/{x}", weight, addr, U(r.Street), U(r.City), U(r.State),
        };
        foreach (var f in fields)
            if (f.IndexOfAny(new[] { GS, RS, EOT }) >= 0) b.Errors.Add("Fields must not contain GS / RS / EOT control characters");

        b.Text = "[)>" + RS + "01" + GS + "96" + string.Join(GS, fields) + RS + EOT;
        return b;
    }
}
