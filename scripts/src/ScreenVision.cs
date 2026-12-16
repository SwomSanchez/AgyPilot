using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;

public static partial class AgyPilotNative {
    // Lightweight zero-disk-I/O pixel-diff verification (strided FNV-1a 64-bit hash)
    private static ulong ComputeScreenHash(int x, int y, int w, int h) {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb)) {
            using (var g = Graphics.FromImage(bmp)) {
                g.CopyFromScreen(x, y, 0, 0, new Size(w, h));
            }
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                ulong hash = 14695981039346656037UL;
                int rowStep = Math.Max(1, h / 64);
                int colStep = Math.Max(1, w / 64);
                byte[] row = new byte[w * 4];
                for (int r = 0; r < h; r += rowStep) {
                    Marshal.Copy(IntPtr.Add(data.Scan0, r * data.Stride), row, 0, row.Length);
                    for (int c = 0; c < w; c += colStep) {
                        int idx = c * 4;
                        hash ^= row[idx];     hash *= 1099511628211UL;
                        hash ^= row[idx + 1]; hash *= 1099511628211UL;
                        hash ^= row[idx + 2]; hash *= 1099511628211UL;
                    }
                }
                return hash;
            } finally {
                bmp.UnlockBits(data);
            }
        }
    }

    public static bool WaitForChange(int x, int y, int w, int h, int timeoutMs, int pollMs) {
        if (w <= 0 || h <= 0) {
            x = 0; y = 0;
            w = Math.Max(1, GetSystemMetrics(SM_CXSCREEN));
            h = Math.Max(1, GetSystemMetrics(SM_CYSCREEN));
        }
        if (pollMs <= 0) pollMs = 50;
        if (timeoutMs <= 0) timeoutMs = 1500;

        ulong baseline = ComputeScreenHash(x, y, w, h);
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs) {
            System.Threading.Thread.Sleep(pollMs);
            if (ComputeScreenHash(x, y, w, h) != baseline) return true;
        }
        return false;
    }

    public static string CapturePrimaryScreen(string outPath, int x, int y, int w, int h, int maxWidth) {
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb)) {
            using (var g = Graphics.FromImage(bmp)) {
                g.CopyFromScreen(x, y, 0, 0, new Size(w, h));
            }
            if (maxWidth > 0 && w > maxWidth) {
                int nh = (int)Math.Round(h * ((double)maxWidth / w));
                using (var scaled = new Bitmap(maxWidth, nh, PixelFormat.Format32bppArgb)) {
                    using (var sg = Graphics.FromImage(scaled)) {
                        sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        sg.DrawImage(bmp, 0, 0, maxWidth, nh);
                    }
                    scaled.Save(outPath, ImageFormat.Png);
                }
            } else {
                bmp.Save(outPath, ImageFormat.Png);
            }
        }
        return outPath;
    }

    public static string CaptureGridScreenshot(string outPath, int x, int y, int w, int h, int maxWidth, int gridStep) {
        if (w <= 0 || h <= 0) {
            x = 0; y = 0;
            w = Math.Max(1, GetSystemMetrics(SM_CXSCREEN));
            h = Math.Max(1, GetSystemMetrics(SM_CYSCREEN));
        }
        if (gridStep <= 0) gridStep = 100;

        using (var raw = new Bitmap(w, h, PixelFormat.Format32bppArgb)) {
            using (var g = Graphics.FromImage(raw)) {
                g.CopyFromScreen(x, y, 0, 0, new Size(w, h));
            }
            int outW = (maxWidth > 0 && w > maxWidth) ? maxWidth : w;
            int outH = (outW != w) ? (int)Math.Round(h * ((double)outW / w)) : h;
            double scale = (double)outW / w;

            using (var target = new Bitmap(outW, outH, PixelFormat.Format32bppArgb)) {
                using (var sg = Graphics.FromImage(target)) {
                    sg.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    sg.DrawImage(raw, 0, 0, outW, outH);

                    using (var pen = new Pen(Color.FromArgb(95, 0, 210, 255), 1f))
                    using (var bgBrush = new SolidBrush(Color.FromArgb(165, 15, 20, 30)))
                    using (var fgBrush = new SolidBrush(Color.FromArgb(235, 255, 250, 160)))
                    using (var font = new Font("Consolas", 8.5f, FontStyle.Bold)) {
                        int startX = ((x + gridStep - 1) / gridStep) * gridStep;
                        int startY = ((y + gridStep - 1) / gridStep) * gridStep;

                        for (int gx = startX; gx < x + w; gx += gridStep) {
                            float px = (float)((gx - x) * scale);
                            sg.DrawLine(pen, px, 0, px, outH);
                            string lbl = gx.ToString();
                            var sz = sg.MeasureString(lbl, font);
                            sg.FillRectangle(bgBrush, px + 2, 2, sz.Width, sz.Height);
                            sg.DrawString(lbl, font, fgBrush, px + 2, 2);
                        }
                        for (int gy = startY; gy < y + h; gy += gridStep) {
                            float py = (float)((gy - y) * scale);
                            sg.DrawLine(pen, 0, py, outW, py);
                            string lbl = gy.ToString();
                            var sz = sg.MeasureString(lbl, font);
                            sg.FillRectangle(bgBrush, 2, py + 2, sz.Width, sz.Height);
                            sg.DrawString(lbl, font, fgBrush, 2, py + 2);
                        }
                        int majorStep = gridStep >= 120 ? gridStep : gridStep * 2;
                        for (int gx = startX; gx < x + w; gx += majorStep) {
                            for (int gy = startY; gy < y + h; gy += majorStep) {
                                float px = (float)((gx - x) * scale);
                                float py = (float)((gy - y) * scale);
                                if (px < 40 || py < 24 || px > outW - 65 || py > outH - 20) continue;
                                string lbl = gx + "," + gy;
                                var sz = sg.MeasureString(lbl, font);
                                sg.FillRectangle(bgBrush, px + 2, py + 2, sz.Width, sz.Height);
                                sg.DrawString(lbl, font, fgBrush, px + 2, py + 2);
                            }
                        }
                    }
                }
                target.Save(outPath, ImageFormat.Png);
            }
        }
        return outPath;
    }
}
