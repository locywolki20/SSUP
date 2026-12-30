using System;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MaxiCodeDecoder.Core;

namespace MaxiCodeDecoder;

/// <summary>Writes a colour PNG with the sampled module grid drawn on top of the image (CLI --overlay).</summary>
public static class OverlayWriter
{
    public static void Write(GrayImage img, ReadResult rr, string path)
    {
        int scale = img.Width < 800 ? 2 : 1;
        int W = img.Width * scale, H = img.Height * scale;
        var px = new byte[W * H * 4];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                byte g = (byte)(img.Pix[(y / scale) * img.Width + x / scale] * 0.6 + 60);
                int i = (y * W + x) * 4;
                px[i] = px[i + 1] = px[i + 2] = g; px[i + 3] = 255;
            }

        void Dot(double cx, double cy, int r, byte R, byte G, byte B)
        {
            int x0 = (int)Math.Round(cx * scale), y0 = (int)Math.Round(cy * scale);
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (dx * dx + dy * dy > r * r) continue;
                    int x = x0 + dx, y = y0 + dy;
                    if (x < 0 || y < 0 || x >= W || y >= H) continue;
                    int i = (y * W + x) * 4;
                    px[i] = B; px[i + 1] = G; px[i + 2] = R;
                }
        }

        foreach (var s in rr.Symbols)
        {
            int r = Math.Max(1, (int)(s.Detection.ModulePx * scale * 0.18));
            foreach (var p in s.Detection.EdgePoints) Dot(p[0], p[1], 0, 0, 200, 255);
            foreach (var m in s.Modules)
            {
                if (m.Flipped) Dot(m.X, m.Y, r + 1, 255, 220, 0);
                else if (m.Kind != "data") Dot(m.X, m.Y, r, 200, 0, 255);
                else if (m.Dark) Dot(m.X, m.Y, r, 255, 40, 40);
                else Dot(m.X, m.Y, r, 40, 220, 40);
            }
        }

        GrayImage.RunSta(() =>
        {
            var bmp = BitmapSource.Create(W, H, 96, 96, PixelFormats.Bgra32, null, px, W * 4);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(path);
            enc.Save(fs);
            return 0;
        });
    }
}
