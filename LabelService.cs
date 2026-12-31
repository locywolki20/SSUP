using System;
using System.Linq;
using MaxiCodeDecoder.Core;
using MaxiCodeDecoder.Ups;

namespace MaxiCodeDecoder;

/// <summary>Builds UPS labels for the web UI: preview + downloadable PNG / PDF.</summary>
public static class LabelService
{
    public static object Preview(UpsLabelRequest r)
    {
        r.Dpi = 200;
        var res = UpsLabel.Build(r);
        return new
        {
            ok = res.Ok, errors = res.Errors, warnings = res.Warnings, notes = res.Notes,
            preview = res.Image != null ? "data:image/png;base64," + Convert.ToBase64String(res.Image.ToPng(200)) : null,
            maxi = new { text = MaxiTables.Visible(res.MaxiText), verified = res.MaxiVerified, status = res.MaxiStatus, codewords = res.MaxiCodewords },
            barcodes = res.Barcodes, printed = res.Printed,
        };
    }

    public static (byte[] Bytes, string Mime, string Name)? File(UpsLabelRequest r, string output)
    {
        var res = UpsLabel.Build(r);
        if (!res.Ok || res.Image == null) return null;
        var img = res.Image;
        string baseName = "ups-label-" + new string((r.Tracking ?? "label").Where(char.IsLetterOrDigit).ToArray());
        double s = Math.Clamp(r.PdfScale > 0 ? r.PdfScale : 100, 50, 150) / 100.0;
        string pct = Math.Abs(s - 1) < 1e-9 ? "" : $"-{s * 100:0.#}pct";
        switch (output)
        {
            case "ups":
                return (UpsLabel.ToUpsImageLayout(img).ToPng(res.Dpi), "image/png", baseName + "-landscape.png");
            case "pdf":
            {
                // 4 x 6 inch page; the label at real size (100 %) or scaled like a browser print, centred on the page
                double w = 288 * s, h = 432 * s;
                return (PdfWriter.ImagePage(img, 288, 432, (288 - w) / 2, (432 - h) / 2, w, h, !r.Antialias, baseName), "application/pdf", baseName + "-4x6" + pct + ".pdf");
            }
            case "pdfa4":
            {
                // A4 page, label turned to landscape (as on the ups.com print page), 6 x 4 inch at 100 %, top left
                var land = Rotate(img);
                double w = 432 * s, h = 288 * s, x = 54, y = 841.89 - 54 - h;
                return (PdfWriter.ImagePage(land, 595.28, 841.89, x, y, w, h, !r.Antialias, baseName), "application/pdf", baseName + "-A4" + pct + ".pdf");
            }
            default:
                return (img.ToPng(res.Dpi), "image/png", baseName + $"-{res.Dpi}dpi.png");
        }
    }

    /// <summary>Portrait label → landscape (90° counter-clockwise), cropped to the label itself.</summary>
    private static GrayImage Rotate(GrayImage p)
    {
        int W = p.Height, H = p.Width;
        var g = new byte[W * H];
        for (int y = 0; y < p.Height; y++)
            for (int x = 0; x < p.Width; x++)
                g[(p.Width - 1 - x) * W + y] = p.Pix[y * p.Width + x];
        return new GrayImage(W, H, g);
    }
}
