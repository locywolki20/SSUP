using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace MaxiCodeDecoder.Core;

/// <summary>Renders PDF pages to images with the PDF engine built into Windows (Windows.Data.Pdf).</summary>
public static class PdfRasterizer
{
    public static List<byte[]> RenderPages(byte[] pdf, int maxPages, double dpi)
    {
        List<byte[]>? pages = null;
        Exception? error = null;
        var t = new Thread(() =>
        {
            try { pages = Render(pdf, maxPages, dpi); }
            catch (Exception ex) { error = ex; }
            finally
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        });
        t.SetApartmentState(ApartmentState.MTA);
        t.IsBackground = true;
        t.Start();
        t.Join();
        if (error != null) throw new InvalidDataException("Could not render the PDF: " + error.Message, error);
        return pages!;
    }

    private static List<byte[]> Render(byte[] pdf, int maxPages, double dpi)
    {
        var pages = new List<byte[]>();
        using var input = new InMemoryRandomAccessStream();
        using (var writer = new DataWriter(input))
        {
            writer.WriteBytes(pdf);
            writer.StoreAsync().AsTask().GetAwaiter().GetResult();
            writer.DetachStream();
        }
        input.Seek(0);
        var doc = PdfDocument.LoadFromStreamAsync(input).AsTask().GetAwaiter().GetResult();
        for (uint i = 0; i < doc.PageCount && i < maxPages; i++)
        {
            using var page = doc.GetPage(i);
            double scale = dpi / 96.0;
            // keep very large pages below ~40 megapixels
            double area = page.Size.Width * scale * page.Size.Height * scale;
            if (area > 4e7) scale *= Math.Sqrt(4e7 / area);
            var opts = new PdfPageRenderOptions
            {
                DestinationWidth = (uint)Math.Round(page.Size.Width * scale),
                DestinationHeight = (uint)Math.Round(page.Size.Height * scale),
            };
            using var output = new InMemoryRandomAccessStream();
            page.RenderToStreamAsync(output, opts).AsTask().GetAwaiter().GetResult();
            using var ms = new MemoryStream();
            using (var s = output.AsStreamForRead()) s.CopyTo(ms);
            pages.Add(ms.ToArray());
        }
        return pages;
    }
}
