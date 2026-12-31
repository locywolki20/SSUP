using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MaxiCodeDecoder.Core;

namespace MaxiCodeDecoder.Ups;

/// <summary>Everything printed on a UPS 4 × 6 shipping label.</summary>
public sealed class UpsLabelRequest
{
    public string Template { get; set; } = "standard";          // standard | return
    public string? From { get; set; }                            // ship-from block, one line per row (max 6)
    public string? ToName { get; set; }
    public string? ToPhone { get; set; }
    public string? ToCompany { get; set; }
    public string? ToStreet { get; set; }
    public string? ToStreet2 { get; set; }
    public string? ToPostal { get; set; }
    public string? ToCity { get; set; }
    public string? ToState { get; set; }
    public string? Country { get; set; }                         // ISO numeric, e.g. 528
    public string? CountryName { get; set; }                     // printed country line (default from code)
    public string? Weight { get; set; }
    public string? WeightUnit { get; set; } = "KG";
    public string? PackageN { get; set; } = "1";
    public string? PackageX { get; set; } = "1";
    public string? ShipmentNo { get; set; }
    public string? Dwt { get; set; }
    public string? Urc { get; set; }                             // UPS routing code part, e.g. "104 0-01"
    public string? RoutingCode { get; set; }                     // full override, e.g. "NLD 104 0-01"
    public string? PostalBarcode { get; set; }                   // override, default 421 + country + postal
    public string? ServiceName { get; set; } = "UPS STANDARD";
    public string? ServiceClass { get; set; }
    public string? ServiceIcon { get; set; } = "box";            // box | none
    public string? Tracking { get; set; }
    public string? Shipper { get; set; }
    public string? PickupDate { get; set; }
    public string? Billing { get; set; } = "P/P";
    public string? Description { get; set; } = "goods";
    public bool Edi { get; set; }                                // legacy: EDI mark + icon, used when Indicator / Icon are not set
    public string? Indicator { get; set; }                       // big mark right in the bottom section: EDI, RS, any text, "" = none
    public bool? Icon { get; set; }                              // gift-box icon (as next to EDI)
    public string? ReturnText { get; set; }                      // extra line under DESC, e.g. RETURN SERVICE - PAYMENT GUARANTEED
    public string? RefCaption { get; set; }                      // caption of the reference line, default "Ret Auth No.:"
    public string? RetAuth { get; set; }                         // reference / return authorisation number
    public bool RefBarcode { get; set; } = true;                 // also print the reference as a centred Code 128 barcode
    public string? FooterLeft { get; set; } = "XOL 26.12.01";
    public string? FooterRight { get; set; } = "NV45 53.0A 12/2026*";
    public string? AddrValid { get; set; } = "N";
    public string? MaxiMode { get; set; } = "auto";
    public string? PadStyle { get; set; } = "current";
    public bool Uppercase { get; set; } = true;
    public bool SampleMark { get; set; } = true;
    public int Dpi { get; set; } = 200;
    public double PdfScale { get; set; } = 100;                  // PDF print size in % of the real 4 × 6 in label
    public bool Antialias { get; set; }
}

/// <summary>Positions of one UPS label layout at 200 dpi (portrait, 800 × 1200 px). Measured from real UPS labels.</summary>
public sealed class LabelTemplate
{
    public string Name = "";
    public double FromBaseline0, ShpX, RoutingX;
    public double PostalCenterX, TrackingCenterX;   // barcodes are centred, so they stay in place when the data length changes
    public int ServiceBandBottom, TrackingTop, TrackingHeight, TrackingRuleTop, TrackingRuleHeight;
    public bool BigService, Compact;
    public double ServiceBaseline, TrackingTextBaseline;
    public double BottomBaseline0;            // BILLING line
    public double FooterLeftX, FooterRightX;
    public double IndicatorX, IndicatorBaseline, SampleBaseline;

    public static readonly LabelTemplate Standard = new()
    {
        Name = "standard", FromBaseline0 = 21.9, ShpX = 500, RoutingX = 266, PostalCenterX = 464.5, TrackingCenterX = 348.5,
        ServiceBandBottom = 762, TrackingTop = 780, TrackingHeight = 205, TrackingRuleTop = 997, TrackingRuleHeight = 15,
        BigService = true, ServiceBaseline = 702.8, TrackingTextBaseline = 739.6, BottomBaseline0 = 1032.6,
        FooterLeftX = 218, FooterRightX = 364, IndicatorX = 585, IndicatorBaseline = 1067.3, SampleBaseline = 1118,
    };

    public static readonly LabelTemplate Return = new()
    {
        Name = "return", FromBaseline0 = 19.7, ShpX = 530, RoutingX = 256, PostalCenterX = 520.5, TrackingCenterX = 329,
        ServiceBandBottom = 720, TrackingTop = 732, TrackingHeight = 135, TrackingRuleTop = 872, TrackingRuleHeight = 5,
        BigService = false, Compact = true, ServiceBaseline = 683.0, TrackingTextBaseline = 714.6, BottomBaseline0 = 896.6,
        FooterLeftX = 426, FooterRightX = 572, IndicatorX = 589, IndicatorBaseline = 926.5, SampleBaseline = 1170,
    };

    /// <summary>This layout with the compact tracking section of the return label, which leaves room for a reference barcode.</summary>
    public LabelTemplate WithCompactTracking()
    {
        var c = (LabelTemplate)MemberwiseClone();
        var s = Return;
        c.ServiceBandBottom = s.ServiceBandBottom; c.TrackingTop = s.TrackingTop; c.TrackingHeight = s.TrackingHeight;
        c.TrackingRuleTop = s.TrackingRuleTop; c.TrackingRuleHeight = s.TrackingRuleHeight; c.BigService = s.BigService; c.Compact = true;
        c.ServiceBaseline = s.ServiceBaseline; c.TrackingTextBaseline = s.TrackingTextBaseline; c.BottomBaseline0 = s.BottomBaseline0;
        c.IndicatorX = s.IndicatorX; c.IndicatorBaseline = s.IndicatorBaseline; c.SampleBaseline = s.SampleBaseline;
        return c;
    }
}

public sealed class LabelBarcodeInfo
{
    public string Name { get; set; } = "";
    public string Data { get; set; } = "";
    public string Encoding { get; set; } = "";
    public int Modules { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public string? ReadBack { get; set; }
    public bool Verified { get; set; }
}

public sealed class LabelResult
{
    public bool Ok { get; set; }
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<string> Notes { get; set; } = new();
    public GrayImage? Image { get; set; }
    public int Dpi { get; set; }
    public string MaxiText { get; set; } = "";
    public int[] MaxiCodewords { get; set; } = Array.Empty<int>();
    public bool MaxiVerified { get; set; }
    public string MaxiStatus { get; set; } = "";
    public List<LabelBarcodeInfo> Barcodes { get; set; } = new();
    public Dictionary<string, string> Printed { get; set; } = new();
}

public static class UpsLabel
{
    private static readonly Dictionary<string, GlyphTypeface> Faces = new();

    private static GlyphTypeface Face(string style)
    {
        lock (Faces)
        {
            if (Faces.TryGetValue(style, out var g)) return g;
            string file = Path.Combine(AppContext.BaseDirectory, "fonts", $"OpenSans-{style}.ttf");
            return Faces[style] = new GlyphTypeface(new Uri(file));
        }
    }

    // text styles: font file, em size (px at 200 dpi), horizontal scale – jointly fitted on real UPS labels
    private static readonly (string F, double Em, double Xs) SmallText = ("SemiBold", 22.48, 0.905);
    private static readonly (string F, double Em, double Xs) ShpText = ("SemiBold", 23.45, 0.938);
    private static readonly (string F, double Em, double Xs) WeightText = ("CondensedBold", 34.69, 1.024);
    private static readonly (string F, double Em, double Xs) OfText = ("CondensedBold", 33.18, 1.026);
    private static readonly (string F, double Em, double Xs) ShipToHeader = ("CondensedBold", 32.55, 1.071);
    private static readonly (string F, double Em, double Xs) ToSmall = ("SemiBold", 30.81, 0.896);
    private static readonly (string F, double Em, double Xs) ToBig = ("CondensedBold", 51.9, 0.901);
    private static readonly (string F, double Em, double Xs) Routing = ("CondensedBold", 88.9, 0.815);
    private static readonly (string F, double Em, double Xs) ServiceBig = ("CondensedBold", 62.51, 0.986);
    private static readonly (string F, double Em, double Xs) ServiceSmall = ("CondensedBold", 34.63, 1.067);
    private static readonly (string F, double Em, double Xs) TrackingText = ("Bold", 28.63, 0.901);
    private static readonly (string F, double Em, double Xs) BillingText = ("Bold", 23.04, 0.944);
    private static readonly (string F, double Em, double Xs) BodyText = ("SemiBold", 22.56, 0.982);
    private static readonly (string F, double Em, double Xs) EdiText = ("CondensedBold", 68.59, 1.029);
    private static readonly (string F, double Em, double Xs) RsText = ("CondensedBold", 68.74, 1.114);
    private static readonly (string F, double Em, double Xs) Footer = ("SemiBold", 13.91, 1.201);

    private static readonly Dictionary<string, string> Alpha3 = new()
    {
        ["840"] = "USA", ["124"] = "CAN", ["484"] = "MEX", ["630"] = "PRI", ["276"] = "DEU", ["250"] = "FRA", ["826"] = "GBR", ["380"] = "ITA",
        ["724"] = "ESP", ["528"] = "NLD", ["056"] = "BEL", ["442"] = "LUX", ["040"] = "AUT", ["756"] = "CHE", ["616"] = "POL", ["203"] = "CZE",
        ["703"] = "SVK", ["348"] = "HUN", ["642"] = "ROU", ["100"] = "BGR", ["191"] = "HRV", ["705"] = "SVN", ["688"] = "SRB", ["300"] = "GRC",
        ["196"] = "CYP", ["470"] = "MLT", ["620"] = "PRT", ["372"] = "IRL", ["752"] = "SWE", ["578"] = "NOR", ["208"] = "DNK", ["246"] = "FIN",
        ["352"] = "ISL", ["233"] = "EST", ["428"] = "LVA", ["440"] = "LTU", ["804"] = "UKR", ["112"] = "BLR", ["643"] = "RUS", ["792"] = "TUR",
        ["376"] = "ISR", ["784"] = "ARE", ["682"] = "SAU", ["634"] = "QAT", ["414"] = "KWT", ["048"] = "BHR", ["512"] = "OMN", ["400"] = "JOR",
        ["422"] = "LBN", ["818"] = "EGY", ["504"] = "MAR", ["788"] = "TUN", ["012"] = "DZA", ["566"] = "NGA", ["404"] = "KEN", ["710"] = "ZAF",
        ["156"] = "CHN", ["344"] = "HKG", ["446"] = "MAC", ["158"] = "TWN", ["392"] = "JPN", ["410"] = "KOR", ["702"] = "SGP", ["458"] = "MYS",
        ["764"] = "THA", ["704"] = "VNM", ["360"] = "IDN", ["608"] = "PHL", ["356"] = "IND", ["586"] = "PAK", ["050"] = "BGD", ["144"] = "LKA",
        ["398"] = "KAZ", ["036"] = "AUS", ["554"] = "NZL", ["076"] = "BRA", ["032"] = "ARG", ["152"] = "CHL", ["170"] = "COL", ["604"] = "PER",
        ["218"] = "ECU", ["858"] = "URY", ["600"] = "PRY", ["068"] = "BOL", ["862"] = "VEN", ["188"] = "CRI", ["591"] = "PAN", ["320"] = "GTM",
        ["214"] = "DOM", ["388"] = "JAM", ["780"] = "TTO",
    };

    public static string? CountryAlpha3(string numeric) => Alpha3.TryGetValue(numeric, out var a) ? a : null;

    public static LabelResult Build(UpsLabelRequest r)
    {
        var res = new LabelResult();
        var t = r.Template == "return" ? LabelTemplate.Return : LabelTemplate.Standard;
        string U(string? s) => (r.Uppercase ? (s ?? "").ToUpperInvariant() : (s ?? "")).Trim();

        // ---------- MaxiCode (same rules as the encoder) ----------
        string country = (r.Country ?? "").Trim();
        if (Regex.IsMatch(country, @"^\d{1,3}$")) country = int.Parse(country).ToString("000");
        string maxiState = (r.ToState ?? "").Trim();
        if (maxiState.Length > 2) { res.Notes.Add($"MaxiCode state field holds 2 characters: '{maxiState}' is stored as '{maxiState[..2]}' (UPS does the same)"); maxiState = maxiState[..2]; }
        var maxiReq = new UpsEncodeRequest
        {
            Mode = r.MaxiMode ?? "auto", PadStyle = r.PadStyle ?? "current", Postal = r.ToPostal, Country = country, Service = r.ServiceClass,
            Tracking = r.Tracking, Shipper = r.Shipper, PickupDay = r.PickupDate, PackageN = r.PackageN, PackageX = r.PackageX,
            Weight = r.Weight, AddrValid = r.AddrValid, Street = "", City = r.ToCity, State = maxiState, Uppercase = true,
        };
        var build = UpsMessageBuilder.Build(maxiReq);
        res.Errors.AddRange(build.Errors);
        res.Warnings.AddRange(build.Warnings);
        EncodeOutput? enc = null;
        if (build.Errors.Count == 0)
        {
            int mode = maxiReq.Mode switch { "2" => 2, "3" => 3, _ => 0 };
            enc = MaxiEncoder.Encode(build.Text, mode, true, maxiReq.PadStyle == "legacy");
            res.Errors.AddRange(enc.Errors);
            res.Warnings.AddRange(enc.Warnings);
            if (enc.Ok) { res.MaxiText = enc.Text; res.MaxiCodewords = enc.Codewords; }
        }

        // ---------- printed texts ----------
        string tracking = Regex.Replace(U(r.Tracking), @"\s", "");
        if (tracking.Length != 18 || !tracking.StartsWith("1Z")) res.Errors.Add("The label needs the full 18-character 1Z tracking number");
        string postal = Regex.Replace(U(r.ToPostal), @"[\s\-]", "");
        string a3 = CountryAlpha3(country) ?? "";
        string countryName = U(string.IsNullOrWhiteSpace(r.CountryName) ? (Countries.All.TryGetValue(country, out var cn) ? cn : "") : r.CountryName);
        if (countryName.Length == 0) res.Warnings.Add("Country name unknown – enter it in 'Country name'");
        string routing = !string.IsNullOrWhiteSpace(r.RoutingCode) ? U(r.RoutingCode) : (a3 + " " + U(r.Urc)).Trim();
        if (string.IsNullOrWhiteSpace(r.RoutingCode) && string.IsNullOrWhiteSpace(r.Urc))
            res.Warnings.Add("UPS routing code (URC) is empty – it comes from UPS's routing tables, e.g. '104 0-01'");
        string postalBc = !string.IsNullOrWhiteSpace(r.PostalBarcode) ? U(r.PostalBarcode).Replace(" ", "")
            : country == "840" ? "420" + Regex.Replace(postal, @"\D", "") : "421" + country + postal;
        string weight = (r.Weight ?? "").Trim().Replace(',', '.');
        if (double.TryParse(weight, NumberStyles.Float, CultureInfo.InvariantCulture, out double w)) weight = ((int)Math.Ceiling(w - 1e-9)).ToString(CultureInfo.InvariantCulture);
        string unit = U(r.WeightUnit).Length > 0 ? U(r.WeightUnit) : "KG";
        string shp = Regex.Replace(U(r.ShipmentNo), @"\s", "");
        if (shp.Length == 11) shp = $"{shp[..4]} {shp[4..8]} {shp[8..]}";
        string date = "";
        if (DateTime.TryParseExact((r.PickupDate ?? "").Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            date = d.ToString("dd MMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant();

        var from = (r.From ?? "").Replace("\r", "").Split('\n').Select(U).Where(s => s.Length > 0).ToList();
        if (from.Count > 6) { res.Warnings.Add("Ship-from block has more than 6 lines – only 6 are printed"); from = from.Take(6).ToList(); }
        var toSmall = new[] { r.ToName, r.ToPhone, r.ToCompany, r.ToStreet, r.ToStreet2 }.Select(U).Where(s => s.Length > 0).ToList();
        string cityLine = postal + "  " + U(r.ToCity) + (U(r.ToState).Length > 0 ? "  " + U(r.ToState) : "");

        res.Printed["routing"] = routing;
        res.Printed["postalBarcode"] = postalBc;
        res.Printed["city"] = cityLine;
        res.Printed["country"] = countryName;
        res.Printed["date"] = date;
        if (res.Errors.Count > 0 || enc == null || !enc.Ok) return res;

        // ---------- render ----------
        int dpi = r.Dpi is 400 or 600 ? r.Dpi : 200;
        double k = dpi / 200.0;
        var grid = SymbolDecoder.WriteModules(enc.Codewords);
        var trackingCodes = Code128.Encode(tracking);
        var postalCodes = Code128.Encode(postalBc);

        // bottom section: every element is optional; the defaults reproduce the two UPS label types
        bool isReturn = t.Name == "return";
        string indicator = r.Indicator != null ? U(r.Indicator) : isReturn ? "RS" : r.Edi ? "EDI" : "";
        bool icon = r.Icon ?? (!isReturn && r.Edi);
        string extraLine = r.ReturnText != null ? U(r.ReturnText) : isReturn ? "RETURN SERVICE - PAYMENT GUARANTEED" : "";
        string retAuth = U(r.RetAuth);
        string refCaption = (r.RefCaption ?? "Ret Auth No.:").Trim();
        List<int>? retCodes = retAuth.Length > 0 && r.RefBarcode ? Code128.Encode(retAuth) : null;
        if (retCodes != null && !t.Compact)
        {
            t = t.WithCompactTracking();
            res.Notes.Add("The reference barcode needs room: the tracking section is printed compact, as on UPS return labels");
        }

        // barcodes are centred like on the UPS labels, so they do not move when the length of the data changes
        double trackW = Code128.ModuleCount(trackingCodes) * 3, postalW = Code128.ModuleCount(postalCodes) * 3;
        double trackX = Place(t.TrackingCenterX, trackW, 2, 797, "Tracking barcode", res);
        double postalX = Place(t.PostalCenterX, postalW, 244, 797, "Postal barcode", res);
        double refW = retCodes != null ? Code128.ModuleCount(retCodes) * 3 : 0;
        double refX = retCodes != null ? Place(399.5, refW, 2, 797, "Reference barcode", res) : 0;
        double refY = Math.Round(t.BottomBaseline0 + 165.4);
        if (retCodes != null && icon && refX + refW > 615)
            res.Warnings.Add("The reference barcode runs into the gift-box icon – switch the icon off or use a shorter reference");

        var img = GrayImage.RunSta(() =>
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 800 * k, 1200 * k));
                dc.PushTransform(new ScaleTransform(k, k));
                void Box(double x0, double y0, double x1, double y1) => dc.DrawRectangle(Brushes.Black, null, new Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1));

                // frame and rules
                Box(0, 0, 799, 1); Box(0, 0, 1, 1199); Box(797, 0, 799, 1199); Box(0, 1199, 799, 1199);
                Box(0, 417, 799, 420);
                Box(240, 421, 243, 637);
                Box(0, 638, 799, 651);
                if (r.ServiceIcon != "none") Box(678, 638, 799, t.ServiceBandBottom);
                Box(0, t.ServiceBandBottom + 1, 799, t.ServiceBandBottom + 4);
                Box(0, t.TrackingRuleTop, 799, t.TrackingRuleTop + t.TrackingRuleHeight - 1);

                // ship from
                for (int i = 0; i < from.Count; i++) Text(dc, SmallText, from[i], 15, t.FromBaseline0 + 19.7 * i);
                // weight, package, shipment block
                Text(dc, WeightText, $"{weight} {unit}", 438, 33.1);
                Text(dc, OfText, $"{r.PackageN?.Trim()} OF {r.PackageX?.Trim()}", 769, 32.5, align: 1);
                var shpLines = new List<string>();
                if (shp.Length > 0) shpLines.Add("SHP#: " + shp);
                shpLines.Add($"SHP WT: {weight} {unit}");
                if (date.Length > 0) shpLines.Add("DATE: " + date);
                if (!string.IsNullOrWhiteSpace(r.Dwt)) shpLines.Add("DWT: " + U(r.Dwt));
                for (int i = 0; i < shpLines.Count; i++) Text(dc, ShpText, shpLines[i], t.ShpX, 67.1 + 21.33 * i);

                // ship to: header moves with the ship-from block, address block is centred below it
                double header = 162.8 - 12 * (6 - Math.Max(1, from.Count));
                Text(dc, ShipToHeader, "SHIP TO:", 16, header);
                double span = Math.Max(0, toSmall.Count - 1) * 27.45 + 41.6 + 44.0;
                double first = (header + 417) / 2 - 20.52 - span / 2;
                for (int i = 0; i < toSmall.Count; i++) Text(dc, ToSmall, toSmall[i], 60, first + 27.45 * i);
                double big1 = first + Math.Max(0, toSmall.Count - 1) * 27.45 + 41.6;
                Text(dc, ToBig, cityLine, 60, big1);
                Text(dc, ToBig, countryName, 60, big1 + 44.0);

                // MaxiCode exactly as UPS prints it: 6x7 px hexagon stamps on a 7 x 6 px grid
                for (int row = 0; row < MaxiTables.Rows; row++)
                    for (int col = 0; col < MaxiTables.Cols; col++)
                    {
                        if (!grid[row, col] || MaxiTables.BitNr[row, col] == MaxiTables.Unused) continue;
                        Stamp(dc, LabelStamps.Module, 21 + 7 * col + ((row & 1) == 1 ? 4 : 0), 426 + 6 * row);
                    }
                Stamp(dc, LabelStamps.Bullseye, 93, 497);

                // routing code + postal barcode
                Text(dc, Routing, routing, t.RoutingX, 493.0);
                Bars(dc, postalCodes, postalX, 516, 106);

                // service + tracking
                if (t.BigService) Text(dc, ServiceBig, U(r.ServiceName), 9, t.ServiceBaseline);
                else Text(dc, ServiceSmall, U(r.ServiceName), 9, t.ServiceBaseline);
                Text(dc, TrackingText, $"TRACKING #: 1Z {tracking[2..5]} {tracking[5..8]} {tracking[8..10]} {tracking[10..14]} {tracking[14..18]}", 8.5, t.TrackingTextBaseline);
                Bars(dc, trackingCodes, trackX, t.TrackingTop, t.TrackingHeight);

                // bottom section
                double y = t.BottomBaseline0;
                Text(dc, BillingText, "BILLING: " + U(r.Billing), 11, y);
                Text(dc, BodyText, "DESC: " + (r.Description ?? "").Trim(), 10, y + 21.5);
                if (extraLine.Length > 0) Text(dc, BodyText, extraLine, 10, y + 43.5);
                if (retAuth.Length > 0)
                {
                    Text(dc, BodyText, (refCaption + " " + retAuth).Trim(), 10, y + 84.5);
                    if (retCodes != null)
                    {
                        Text(dc, BodyText, retAuth, 0, y + 150.5, align: 2, alignX: 399.5);
                        Bars(dc, retCodes, refX, refY, 78);
                    }
                }
                if (indicator.Length > 0)
                {
                    var st = indicator == "RS" ? RsText : EdiText;
                    Text(dc, st, indicator, Math.Min(t.IndicatorX, 790 - InkRight(st, indicator)), t.IndicatorBaseline);
                }
                if (icon) Stamp(dc, LabelStamps.EdiIcon, 621, 1131);
                Text(dc, Footer, U(r.FooterLeft), t.FooterLeftX, 1194.9);
                Text(dc, Footer, (r.FooterRight ?? "").Trim(), t.FooterRightX, 1194.9);
                if (r.SampleMark)
                    Text(dc, ("Bold", 18, 1.0), "SAMPLE – NOT VALID FOR SHIPPING", t.Compact && icon ? 612 : 784, t.SampleBaseline, align: 1);
                dc.Pop();
            }
            int W = (int)Math.Round(800 * k), H = (int)Math.Round(1200 * k);
            var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var px = new byte[W * H * 4];
            rtb.CopyPixels(px, W * 4, 0);
            var g = new byte[W * H];
            for (int i = 0; i < g.Length; i++)
            {
                int v = (px[4 * i] + px[4 * i + 1] + px[4 * i + 2]) / 3;
                g[i] = r.Antialias ? (byte)v : (byte)(v < 128 ? 0 : 255);
            }
            return new GrayImage(W, H, g);
        });

        res.Image = img;
        res.Dpi = dpi;
        res.Barcodes.Add(Info("Postal barcode", postalBc, postalCodes, postalX, 516, 106));
        res.Barcodes.Add(Info("Tracking barcode", tracking, trackingCodes, trackX, t.TrackingTop, t.TrackingHeight));
        if (retCodes != null) res.Barcodes.Add(Info("Reference barcode", retAuth, retCodes, refX, refY, 78));
        foreach (var b in res.Barcodes)
        {
            if (b.X + b.Width > 797) res.Warnings.Add($"{b.Name} is wider than the label ({b.Width:0} px)");
            b.ReadBack = ReadBarcode(img, k, b);
            b.Verified = b.ReadBack == b.Data;
        }
        var rr = MaxiCodeReader.Read(img);
        var sym = rr.Symbols.FirstOrDefault(s => s.Success);
        res.MaxiVerified = sym != null && sym.Decode!.Codewords.SequenceEqual(enc.Codewords);
        // show what the symbol really contains (e.g. only 6 characters of a longer mode-3 postcode)
        if (res.MaxiVerified && sym!.Decode!.Message != null) res.MaxiText = sym.Decode.Message.Text;
        res.MaxiStatus = sym != null ? sym.Status : rr.Error ?? "not read";
        res.Ok = true;
        return res;
    }

    private static LabelBarcodeInfo Info(string name, string data, List<int> codes, double x, double y, double h) => new()
    {
        Name = name, Data = data, Encoding = Code128.Describe(codes), Modules = Code128.ModuleCount(codes),
        X = x, Y = y, Width = Code128.ModuleCount(codes) * 3, Height = h,
    };

    /// <summary>Centres a barcode of width <paramref name="w"/> at <paramref name="centre"/> on whole pixels,
    /// keeping a 10-module quiet zone inside the area [<paramref name="areaL"/>, <paramref name="areaR"/>].</summary>
    private static double Place(double centre, double w, double areaL, double areaR, string name, LabelResult res)
    {
        double x = Math.Floor(centre - w / 2 + 0.5);
        double lo = areaL + 30, hi = areaR - 30 - w;
        if (hi >= lo) return Math.Clamp(x, lo, hi);
        res.Warnings.Add($"{name} is too wide for its area ({w:0} px) – the quiet zone next to it is shorter than 10 modules");
        return Math.Max(areaL, Math.Floor((areaL + areaR - w) / 2 + 0.5));
    }

    /// <summary>Scans the middle row of a printed barcode and decodes it again.</summary>
    private static string? ReadBarcode(GrayImage img, double k, LabelBarcodeInfo b)
    {
        int y = (int)Math.Round((b.Y + b.Height / 2) * k);
        int x0 = (int)Math.Floor((b.X - 6) * k), x1 = (int)Math.Ceiling((b.X + b.Width + 6) * k);
        var runs = new List<int>();
        bool cur = false;
        int len = 0, started = -1;
        for (int x = Math.Max(0, x0); x <= Math.Min(img.Width - 1, x1); x++)
        {
            bool d = img.Get(x, y) < 128;
            if (started < 0) { if (!d) continue; started = x; cur = true; len = 0; }
            if (d == cur) len++;
            else { runs.Add(len); len = 1; cur = d; }
        }
        if (cur && len > 0) runs.Add(len);
        return Code128.Decode(runs);
    }

    private static GlyphRun Run((string F, double Em, double Xs) st, string s)
    {
        var gt = Face(st.F);
        var idx = new List<ushort>();
        var adv = new List<double>();
        foreach (char c in s)
        {
            if (!gt.CharacterToGlyphMap.TryGetValue(c, out ushort gi)) gt.CharacterToGlyphMap.TryGetValue('?', out gi);
            idx.Add(gi);
            adv.Add(gt.AdvanceWidths[gi] * st.Em);
        }
        return new GlyphRun(gt, 0, false, st.Em, 1.0f, idx, new Point(0, 0), adv, null, null, null, null, null, null);
    }

    /// <summary>Right edge of the ink of <paramref name="s"/>, relative to the pen position.</summary>
    private static double InkRight((string F, double Em, double Xs) st, string s) =>
        string.IsNullOrEmpty(s) ? 0 : Run(st, s).ComputeInkBoundingBox().Right * st.Xs;

    private static void Text(DrawingContext dc, (string F, double Em, double Xs) st, string s, double x, double baseline, int align = 0, double alignX = 0)
    {
        if (string.IsNullOrEmpty(s)) return;
        var run = Run(st, s);
        double pen = x;
        if (align != 0)
        {
            var ink = run.ComputeInkBoundingBox();
            double l = ink.Left * st.Xs, rgt = ink.Right * st.Xs;
            pen = align == 1 ? x - rgt : alignX - (l + rgt) / 2;
        }
        dc.PushTransform(new TranslateTransform(pen, baseline));
        dc.PushTransform(new ScaleTransform(st.Xs, 1));
        dc.DrawGlyphRun(Brushes.Black, run);
        dc.Pop();
        dc.Pop();
    }

    private static void Stamp(DrawingContext dc, string[] rows, double x, double y)
    {
        for (int r = 0; r < rows.Length; r++)
        {
            string row = rows[r];
            for (int c = 0; c < row.Length;)
            {
                if (row[c] != '#') { c++; continue; }
                int s = c;
                while (c < row.Length && row[c] == '#') c++;
                dc.DrawRectangle(Brushes.Black, null, new Rect(x + s, y + r, c - s, 1));
            }
        }
    }

    private static void Bars(DrawingContext dc, List<int> codes, double x, double y, double h)
    {
        bool bar = true;
        foreach (int wm in Code128.Widths(codes))
        {
            if (bar) dc.DrawRectangle(Brushes.Black, null, new Rect(x, y, wm * 3, h));
            x += wm * 3;
            bar = !bar;
        }
    }

    /// <summary>UPS API image layout: landscape 1400 × 800 px with the label on the left (as in the UPS GIF).</summary>
    public static GrayImage ToUpsImageLayout(GrayImage portrait)
    {
        int ph = portrait.Height, pw = portrait.Width;
        double k = pw / 800.0;
        int W = (int)Math.Round(1400 * k), H = pw;
        var g = new byte[W * H];
        Array.Fill(g, (byte)255);
        // rotate 90° counter-clockwise: portrait (x, y) → landscape (y, pw-1-x)
        for (int y = 0; y < ph; y++)
            for (int x = 0; x < pw; x++)
                g[(pw - 1 - x) * W + y] = portrait.Pix[y * pw + x];
        return new GrayImage(W, H, g);
    }
}
