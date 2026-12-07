using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace AutoCamBrightness;

internal static class FrameDump
{
    /// <summary>Saves the sampled luminance grid as a grayscale PNG with periphery and center regions outlined.</summary>
    public static bool TrySaveGridPng(
        string outputPath,
        byte[] grid,
        int gridW,
        int gridH,
        int frameWidth,
        int frameHeight,
        int stepX,
        int stepY,
        string rowOrderNote,
        out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(outputPath) || gridW <= 0 || gridH <= 0 || grid.Length < gridW * gridH)
        {
            error = I18n.T("Invalid frame grid data for PNG dump.", "PNG dökümü için geçersiz kare verisi.");
            return false;
        }

        try
        {
            string fullPath = Path.GetFullPath(outputPath.Trim());
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            int scale = Math.Clamp(480 / Math.Max(1, gridW), 2, 6);
            int imgW = gridW * scale;
            int imgH = gridH * scale;
            const int footerH = 22;

            using var smallBmp = new Bitmap(gridW, gridH, PixelFormat.Format24bppRgb);
            var rect = new Rectangle(0, 0, gridW, gridH);
            BitmapData bmpData = smallBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = bmpData.Stride;
                byte[] rowBuf = new byte[gridW * 3];
                for (int gy = 0; gy < gridH; gy++)
                {
                    int srcOff = gy * gridW;
                    for (int gx = 0; gx < gridW; gx++)
                    {
                        byte lum = grid[srcOff + gx];
                        int dstOff = gx * 3;
                        rowBuf[dstOff] = lum;
                        rowBuf[dstOff + 1] = lum;
                        rowBuf[dstOff + 2] = lum;
                    }
                    Marshal.Copy(rowBuf, 0, IntPtr.Add(bmpData.Scan0, gy * stride), rowBuf.Length);
                }
            }
            finally
            {
                smallBmp.UnlockBits(bmpData);
            }

            using var outBmp = new Bitmap(imgW, imgH + footerH, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(outBmp))
            {
                g.Clear(Color.FromArgb(20, 20, 20));
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(smallBmp, new Rectangle(0, 0, imgW, imgH), new Rectangle(0, 0, gridW, gridH), GraphicsUnit.Pixel);

                g.PixelOffsetMode = PixelOffsetMode.Default;
                g.SmoothingMode = SmoothingMode.None;

                // Region boundaries matching WebcamLightSensor.AnalyzeSampleFrame
                int xLeft = (int)(frameWidth * 0.22);
                int xRight = (int)(frameWidth * 0.78);
                int yUpper = (int)(frameHeight * 0.35);

                int gxLeft = Math.Clamp((xLeft + stepX - 1) / stepX, 0, gridW - 1);
                int gxRight = Math.Clamp(xRight / stepX, gxLeft, gridW - 1);
                int gyUpper = Math.Clamp((yUpper + stepY - 1) / stepY, 0, gridH - 1);

                int centerX = gxLeft * scale;
                int centerY = gyUpper * scale;
                int centerW = Math.Max(1, (gxRight - gxLeft + 1) * scale - 1);
                int centerH = Math.Max(1, imgH - centerY - 1);

                using var periphPen = new Pen(Color.Cyan, 2f);
                g.DrawRectangle(periphPen, 1, 1, imgW - 3, imgH - 3);
                g.DrawLine(periphPen, 1, centerY, imgW - 2, centerY);

                using var centerPen = new Pen(Color.Lime, 2f);
                g.DrawRectangle(centerPen, centerX, centerY, centerW, centerH);

                using var font = new Font("Consolas", 9f, FontStyle.Bold, GraphicsUnit.Point);
                using var periphBrush = new SolidBrush(Color.Cyan);
                using var centerBrush = new SolidBrush(Color.Lime);
                using var textBg = new SolidBrush(Color.FromArgb(140, 0, 0, 0));
                using var footerBrush = new SolidBrush(Color.Gainsboro);

                DrawTaggedLabel(g, "PERIPHERY", font, periphBrush, textBg, 5, 5);
                DrawTaggedLabel(g, "CENTER", font, centerBrush, textBg, centerX + 5, centerY + 5);

                string footer = $"{frameWidth}x{frameHeight} | grid {gridW}x{gridH} | {rowOrderNote}";
                g.DrawString(footer, font, footerBrush, new PointF(4, imgH + 3));
            }

            outBmp.Save(fullPath, ImageFormat.Png);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void DrawTaggedLabel(
        Graphics g,
        string text,
        Font font,
        Brush fg,
        Brush bg,
        int x,
        int y)
    {
        SizeF size = g.MeasureString(text, font);
        g.FillRectangle(bg, x - 2, y - 1, size.Width + 4, size.Height + 1);
        g.DrawString(text, font, fg, x, y);
    }
}
