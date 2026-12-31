using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MaxiCodeDecoder.Core;

public sealed class GrayImage
{
    public int Width { get; }
    public int Height { get; }
    public byte[] Pix { get; }

    public GrayImage(int w, int h, byte[] pix)
    {
        Width = w; Height = h; Pix = pix;
    }

    public int Get(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height ? Pix[y * Width + x] : 255;

    /// <summary>Bilinear sample; continuous coordinates where pixel i covers [i, i+1).</summary>
    public double Sample(double x, double y)
    {
        double fx = x - 0.5, fy = y - 0.5;
        int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
        double ax = fx - x0, ay = fy - y0;
        if (x0 >= 0 && y0 >= 0 && x0 + 1 < Width && y0 + 1 < Height)
        {
            int i = y0 * Width + x0;
            double p00 = Pix[i], p10 = Pix[i + 1], p01 = Pix[i + Width], p11 = Pix[i + Width + 1];
            return (p00 * (1 - ax) + p10 * ax) * (1 - ay) + (p01 * (1 - ax) + p11 * ax) * ay;
        }
        return (Get(x0, y0) * (1 - ax) + Get(x0 + 1, y0) * ax) * (1 - ay)
             + (Get(x0, y0 + 1) * (1 - ax) + Get(x0 + 1, y0 + 1) * ax) * ay;
    }

    public static List<GrayImage> Load(byte[] data, int maxFrames = 4)
    {
        if (data.Length > 4 && data[0] == '%' && data[1] == 'P' && data[2] == 'D' && data[3] == 'F')
        {
            var pages = new List<GrayImage>();
            foreach (var png in PdfRasterizer.RenderPages(data, maxFrames, 400)) pages.AddRange(Load(png, 1));
            return pages;
        }
        return RunSta(() =>
        {
            using var ms = new MemoryStream(data);
            var decoder = BitmapDecoder.Create(ms,
                BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.OnLoad);
            var list = new List<GrayImage>();
            foreach (var frame in decoder.Frames)
            {
                list.Add(FromBitmap(frame));
                if (list.Count >= maxFrames) break;
            }
            return list;
        });
    }

    private static GrayImage FromBitmap(BitmapSource src)
    {
        var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
        var buf = new byte[stride * h];
        conv.CopyPixels(buf, stride, 0);
        var g = new byte[w * h];
        for (int i = 0, j = 0; i < g.Length; i++, j += 4)
        {
            double lum = 0.114 * buf[j] + 0.587 * buf[j + 1] + 0.299 * buf[j + 2];
            double a = buf[j + 3] / 255.0;
            g[i] = (byte)Math.Clamp(Math.Round(lum * a + 255 * (1 - a)), 0, 255);
        }
        return new GrayImage(w, h, g);
    }

    public byte[] ToPng(double dpi = 96)
    {
        return RunSta(() =>
        {
            var bmp = BitmapSource.Create(Width, Height, dpi, dpi, PixelFormats.Gray8, null, Pix, Width);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        });
    }

    public static T RunSta<T>(Func<T> f)
    {
        T result = default!;
        Exception? error = null;
        var t = new Thread(() =>
        {
            try { result = f(); }
            catch (Exception ex) { error = ex; }
            finally { System.Windows.Threading.Dispatcher.FromThread(Thread.CurrentThread)?.InvokeShutdown(); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        t.Join();
        if (error != null) throw error;
        return result;
    }
}
