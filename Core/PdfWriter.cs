using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace MaxiCodeDecoder.Core;

/// <summary>Minimal PDF writer: one page with one image (Flate-compressed, 1-bit or 8-bit grey).</summary>
public static class PdfWriter
{
    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <param name="x">image position on the page in points (from the bottom-left corner)</param>
    public static byte[] ImagePage(GrayImage img, double pageW, double pageH, double x, double y, double w, double h, bool bilevel, string title)
    {
        byte[] raw;
        if (bilevel)
        {
            int rowBytes = (img.Width + 7) / 8;
            raw = new byte[rowBytes * img.Height];
            for (int yy = 0; yy < img.Height; yy++)
                for (int xx = 0; xx < img.Width; xx++)
                    if (img.Pix[yy * img.Width + xx] >= 128) raw[yy * rowBytes + xx / 8] |= (byte)(0x80 >> (xx % 8));
        }
        else raw = img.Pix;
        byte[] data;
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.SmallestSize, true)) z.Write(raw, 0, raw.Length);
            data = ms.ToArray();
        }
        string content = $"q {F(w)} 0 0 {F(h)} {F(x)} {F(y)} cm /Im0 Do Q";

        var outp = new MemoryStream();
        var offsets = new List<long>();
        void W(string s) { var b = Encoding.Latin1.GetBytes(s); outp.Write(b, 0, b.Length); }
        void Obj(string body) { offsets.Add(outp.Position); W($"{offsets.Count} 0 obj\n{body}\nendobj\n"); }

        W("%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n");
        Obj("<< /Type /Catalog /Pages 2 0 R >>");
        Obj("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Obj($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {F(pageW)} {F(pageH)}] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>");
        offsets.Add(outp.Position);
        W($"4 0 obj\n<< /Type /XObject /Subtype /Image /Width {img.Width} /Height {img.Height} /ColorSpace /DeviceGray /BitsPerComponent {(bilevel ? 1 : 8)} /Filter /FlateDecode /Length {data.Length} >>\nstream\n");
        outp.Write(data, 0, data.Length);
        W("\nendstream\nendobj\n");
        Obj($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        Obj($"<< /Title ({title.Replace("(", "\\(").Replace(")", "\\)")}) /Producer (UPS MaxiCode Studio) >>");
        long xref = outp.Position;
        W($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets) W($"{o:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info {offsets.Count} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return outp.ToArray();
    }
}
