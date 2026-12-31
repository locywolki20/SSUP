using System;
using System.Globalization;
using System.Text;

namespace MaxiCodeDecoder.Core;

/// <summary>Draws a MaxiCode symbol (ISO/IEC 16023 geometry) as SVG or as a raster image.</summary>
public static class SymbolRenderer
{
    /// <summary>Nominal module pitch X: ISO symbol width 28.14 mm = 30 X.</summary>
    public const double NominalModuleMm = 28.14 / 30.0;

    // symbol extent in X units, relative to the finder centre
    private const double Left = -14.5, Right = 15.5;
    private static readonly double Top = -(16 * MaxiTables.RowStep + 0.57735);
    private static readonly double Bottom = 16 * MaxiTables.RowStep + 0.57735;

    public static double WidthX(double quiet) => Right - Left + 2 * quiet;
    public static double HeightX(double quiet) => Bottom - Top + 2 * quiet;

    private static readonly (double R0, double R1)[] Rings =
    {
        (MaxiTables.RingEdges[0], MaxiTables.RingEdges[1]),
        (MaxiTables.RingEdges[2], MaxiTables.RingEdges[3]),
        (MaxiTables.RingEdges[4], MaxiTables.RingEdges[5]),
    };

    private static string F(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);

    public static string ToSvg(bool[,] dark, double moduleMm, double fill, double quiet = 1.0)
    {
        double w = WidthX(quiet), h = HeightX(quiet);
        double ox = quiet - Left, oy = quiet - Top;
        double a = fill / 2, R = a * 2 / Math.Sqrt(3);
        var sb = new StringBuilder();
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(w * moduleMm)}mm\" height=\"{F(h * moduleMm)}mm\" viewBox=\"0 0 {F(w)} {F(h)}\" shape-rendering=\"geometricPrecision\">");
        sb.Append($"<rect width=\"{F(w)}\" height=\"{F(h)}\" fill=\"#fff\"/><path fill=\"#000\" d=\"");
        for (int r = 0; r < MaxiTables.Rows; r++)
            for (int c = 0; c < MaxiTables.Cols; c++)
            {
                if (!dark[r, c] || MaxiTables.BitNr[r, c] == MaxiTables.Unused) continue;
                var (sx, sy) = MaxiTables.SymbolCoord(r, c);
                double cx = sx + ox, cy = sy + oy;
                sb.Append($"M{F(cx)} {F(cy - R)}L{F(cx + a)} {F(cy - R / 2)}L{F(cx + a)} {F(cy + R / 2)}L{F(cx)} {F(cy + R)}L{F(cx - a)} {F(cy + R / 2)}L{F(cx - a)} {F(cy - R / 2)}Z");
            }
        sb.Append("\"/>");
        foreach (var (r0, r1) in Rings)
            sb.Append($"<circle cx=\"{F(ox)}\" cy=\"{F(oy)}\" r=\"{F((r0 + r1) / 2)}\" fill=\"none\" stroke=\"#000\" stroke-width=\"{F(r1 - r0)}\"/>");
        sb.Append("</svg>");
        return sb.ToString();
    }

    public static GrayImage ToImage(bool[,] dark, double modulePx, double fill, double quiet = 1.0, bool antialias = false)
    {
        int W = (int)Math.Ceiling(WidthX(quiet) * modulePx), H = (int)Math.Ceiling(HeightX(quiet) * modulePx);
        var pix = new byte[W * H];
        const int ss = 4;
        double a = fill / 2;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int cnt = 0;
                for (int j = 0; j < ss; j++)
                    for (int i = 0; i < ss; i++)
                    {
                        double u = (x + (i + 0.5) / ss) / modulePx - quiet + Left;
                        double v = (y + (j + 0.5) / ss) / modulePx - quiet + Top;
                        if (IsDark(dark, u, v, a)) cnt++;
                    }
                double frac = cnt / (double)(ss * ss);
                pix[y * W + x] = antialias ? (byte)Math.Round(255 * (1 - frac)) : (byte)(frac >= 0.5 ? 0 : 255);
            }
        return new GrayImage(W, H, pix);
    }

    private static bool IsDark(bool[,] dark, double u, double v, double a)
    {
        double rr = Math.Sqrt(u * u + v * v);
        if (rr <= 4.8)
        {
            foreach (var (r0, r1) in Rings) if (rr >= r0 && rr <= r1) return true;
            return false;
        }
        int row0 = (int)Math.Round(v / MaxiTables.RowStep) + MaxiTables.CenterRow;
        for (int row = row0 - 1; row <= row0 + 1; row++)
        {
            if (row < 0 || row >= MaxiTables.Rows) continue;
            int col = (int)Math.Round(u - 0.5 * (row & 1)) + MaxiTables.CenterCol;
            if (col < 0 || col >= MaxiTables.Cols || !dark[row, col] || MaxiTables.BitNr[row, col] == MaxiTables.Unused) continue;
            var (sx, sy) = MaxiTables.SymbolCoord(row, col);
            double dx = Math.Abs(u - sx), dy = Math.Abs(v - sy);
            if (dx <= a && dx * 0.5 + dy * 0.8660254 <= a) return true;
        }
        return false;
    }
}
