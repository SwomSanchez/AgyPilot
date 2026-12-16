using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static partial class AgyPilotNative {
    private static readonly uint[] CursorIds = new uint[] { 32512, 32513, 32514, 32649, 32650 };
    private static bool cursorActive = false;

    private static byte[] BuildCurFrame(Bitmap bmp, int hotX, int hotY) {
        int w = bmp.Width;
        int h = bmp.Height;
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms)) {
            int xorBytes = w * h * 4;
            int maskStride = ((w + 31) / 32) * 4;
            int andBytes = maskStride * h;
            int imgSize = 40 + xorBytes + andBytes;

            bw.Write((ushort)0); bw.Write((ushort)2); bw.Write((ushort)1);
            bw.Write((byte)(w >= 256 ? 0 : w)); bw.Write((byte)(h >= 256 ? 0 : h));
            bw.Write((byte)0); bw.Write((byte)0);
            bw.Write((ushort)hotX); bw.Write((ushort)hotY);
            bw.Write((uint)imgSize); bw.Write((uint)22);

            bw.Write((uint)40); bw.Write((int)w); bw.Write((int)(h * 2));
            bw.Write((ushort)1); bw.Write((ushort)32); bw.Write((uint)0);
            bw.Write((uint)(xorBytes + andBytes));
            bw.Write((int)0); bw.Write((int)0); bw.Write((uint)0); bw.Write((uint)0);

            var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                byte[] row = new byte[w * 4];
                for (int y = h - 1; y >= 0; y--) {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    bw.Write(row);
                }
            } finally {
                bmp.UnlockBits(data);
            }
            bw.Write(new byte[andBytes]);
            return ms.ToArray();
        }
    }

    public static string EnsureGeminiAniCursor(string stateName, string outPath) {
        if (File.Exists(outPath)) return outPath;

        Color[] pal;
        if (stateName == "waiting") {
            pal = new Color[] { Color.FromArgb(255, 253, 224, 71), Color.FromArgb(255, 251, 191, 36), Color.FromArgb(255, 249, 115, 22) };
        } else if (stateName == "success") {
            pal = new Color[] { Color.FromArgb(255, 110, 231, 183), Color.FromArgb(255, 52, 211, 153), Color.FromArgb(255, 45, 212, 191) };
        } else if (stateName == "error") {
            pal = new Color[] { Color.FromArgb(255, 253, 164, 175), Color.FromArgb(255, 251, 113, 133), Color.FromArgb(255, 244, 63, 94) };
        } else {
            pal = new Color[] { Color.FromArgb(255, 110, 206, 255), Color.FromArgb(255, 146, 139, 252), Color.FromArgb(255, 239, 122, 234) };
        }

        const int frameCount = 30;
        const int sz = 32;
        const float cx = sz / 2.0f;
        const float cy = sz / 2.0f;
        const float drawSize = 28.0f;
        float sc = drawSize / 24.0f;
        float ox = cx - drawSize / 2.0f;
        float oy = cy - drawSize / 2.0f;
        Func<float, float, PointF> P = (x, y) => new PointF(ox + x * sc, oy + y * sc);

        var frames = new List<byte[]>(frameCount);
        for (int f = 0; f < frameCount; f++) {
            double ang = ((double)f / frameCount) * Math.PI * 2.0;
            using (var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb))
            using (var gr = Graphics.FromImage(bmp)) {
                gr.SmoothingMode = SmoothingMode.HighQuality;
                gr.PixelOffsetMode = PixelOffsetMode.HighQuality;
                gr.Clear(Color.Transparent);

                using (var star = new GraphicsPath()) {
                    star.AddBezier(P(10.95f, 2.1f),  P(11.35f, 0.55f),  P(12.65f, 0.55f),  P(13.05f, 2.1f));
                    star.AddBezier(P(13.05f, 2.1f),  P(14.3f, 7.5f),    P(16.5f, 9.7f),    P(21.9f, 10.95f));
                    star.AddBezier(P(21.9f, 10.95f), P(23.45f, 11.35f), P(23.45f, 12.65f), P(21.9f, 13.05f));
                    star.AddBezier(P(21.9f, 13.05f), P(16.5f, 14.3f),   P(14.3f, 16.5f),   P(13.05f, 21.9f));
                    star.AddBezier(P(13.05f, 21.9f), P(12.65f, 23.45f), P(11.35f, 23.45f), P(10.95f, 21.9f));
                    star.AddBezier(P(10.95f, 21.9f), P(9.7f, 16.5f),    P(7.5f, 14.3f),    P(2.1f, 13.05f));
                    star.AddBezier(P(2.1f, 13.05f),  P(0.55f, 12.65f),  P(0.55f, 11.35f),  P(2.1f, 10.95f));
                    star.AddBezier(P(2.1f, 10.95f),  P(7.5f, 9.7f),     P(9.7f, 7.5f),     P(10.95f, 2.1f));
                    star.CloseFigure();

                    float dx = (float)(Math.Cos(ang) * drawSize * 0.48);
                    float dy = (float)(Math.Sin(ang) * drawSize * 0.48);
                    using (var lgb = new LinearGradientBrush(new PointF(cx - dx, cy - dy), new PointF(cx + dx, cy + dy), pal[0], pal[2])) {
                        var cb = new ColorBlend(3);
                        cb.Positions = new float[] { 0f, 0.52f, 1f };
                        cb.Colors = new Color[] { pal[0], pal[1], pal[2] };
                        lgb.InterpolationColors = cb;
                        gr.FillPath(lgb, star);
                    }
                }
                frames.Add(BuildCurFrame(bmp, sz / 2, sz / 2));
            }
        }

        using (var listMs = new MemoryStream())
        using (var lbw = new BinaryWriter(listMs)) {
            lbw.Write(Encoding.ASCII.GetBytes("fram"));
            foreach (var fr in frames) {
                lbw.Write(Encoding.ASCII.GetBytes("icon"));
                lbw.Write((uint)fr.Length);
                lbw.Write(fr);
                if ((fr.Length & 1) == 1) lbw.Write((byte)0);
            }
            byte[] listData = listMs.ToArray();

            using (var fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs)) {
                uint anihSize = 36;
                uint riffSize = 4 + (8 + anihSize) + (8 + (uint)listData.Length);
                bw.Write(Encoding.ASCII.GetBytes("RIFF")); bw.Write(riffSize); bw.Write(Encoding.ASCII.GetBytes("ACON"));
                bw.Write(Encoding.ASCII.GetBytes("anih")); bw.Write(anihSize);
                bw.Write((uint)36); bw.Write((uint)frameCount); bw.Write((uint)frameCount);
                bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0);
                bw.Write((uint)4); bw.Write((uint)1);
                bw.Write(Encoding.ASCII.GetBytes("LIST")); bw.Write((uint)listData.Length); bw.Write(listData);
            }
        }
        return outPath;
    }

    public static void ApplyGeminiAnimatedCursor(string stateName, string tempDir) {
        string aniPath = Path.Combine(tempDir, "agypilot-v4-" + stateName + ".ani");
        EnsureGeminiAniCursor(stateName, aniPath);
        foreach (uint id in CursorIds) {
            IntPtr hCur = LoadImage(IntPtr.Zero, aniPath, IMAGE_CURSOR, 0, 0, LR_LOADFROMFILE);
            if (hCur != IntPtr.Zero) {
                SetSystemCursor(hCur, id);
                cursorActive = true;
            }
        }
    }

    public static void RestoreSystemCursors() {
        if (!cursorActive) return;
        SystemParametersInfo(0x0057, 0, IntPtr.Zero, 0);
        cursorActive = false;
    }
}
