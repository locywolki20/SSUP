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
        switch (output)
        {
            case "ups":
                return (UpsLabel.ToUpsImageLayout(img).ToPng(res.Dpi), "image/png", baseName + "-landscape.png");
            case "pdf":
                // 4 x 6 inch page, label fills the page
                return (PdfWriter.ImagePage(img, 288, 432, 0, 0, 288, 432, !r.Antialias, baseName), "application/pdf", baseName + "-4x6.pdf");
            case "pdfa4":
            {
                // A4 page, label turned to landscape (as on the ups.com print page), 6 x 4 inch, top left
                var land = Rotate(img);
                double w = 432, h = 288, x = 54, y = 841.89 - 54 - h;
                return (PdfWriter.ImagePage(land, 595.28, 841.89, x, y, w, h, !r.Antialias, baseName), "application/pdf", baseName + "-A4.pdf");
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
