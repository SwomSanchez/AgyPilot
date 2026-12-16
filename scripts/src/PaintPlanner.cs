using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static partial class AgyPilotNative {
    // Pure native C# K-means++ 3-pass painterly stroke planner (zero Python dependency, ~40ms via LockBits!)
    public static string BuildPaintPlanJson(string imagePath, int ox, int oy, int targetW, int targetH, int numColors, string outJsonPath) {
        if (!File.Exists(imagePath)) throw new FileNotFoundException("Image not found", imagePath);
        int k = Math.Max(4, Math.Min(24, numColors));
        int gw = 150;
        int gh = Math.Max(40, (int)Math.Round(gw * ((double)targetH / Math.Max(1, targetW))));

        byte[] rgb = new byte[gw * gh * 3];
        using (var src = new Bitmap(imagePath))
        using (var scaled = new Bitmap(gw, gh, PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(scaled)) {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, 0, 0, gw, gh);
            }
            var bd = scaled.LockBits(new Rectangle(0, 0, gw, gh), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try {
                byte[] row = new byte[bd.Stride];
                for (int y = 0; y < gh; y++) {
                    Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, row.Length);
                    for (int x = 0; x < gw; x++) {
                        int di = (y * gw + x) * 3;
                        rgb[di]     = row[x * 3 + 2]; // R
                        rgb[di + 1] = row[x * 3 + 1]; // G
                        rgb[di + 2] = row[x * 3];     // B
                    }
                }
            } finally {
                scaled.UnlockBits(bd);
            }
        }

        var fg = new List<int[]>();
        for (int i = 0; i < gw * gh; i++) {
            int r = rgb[i * 3], g = rgb[i * 3 + 1], b = rgb[i * 3 + 2];
            if (!(r > 236 && g > 236 && b > 236)) fg.Add(new int[] { r, g, b });
        }
        if (fg.Count == 0) fg.Add(new int[] { 32, 32, 32 });

        var rng = new Random(7);
        int sampleCount = Math.Min(3500, fg.Count);
        var sample = new int[sampleCount][];
        for (int i = 0; i < sampleCount; i++) sample[i] = fg[rng.Next(fg.Count)];

        var centers = new double[k][];
        var first = sample[rng.Next(sampleCount)];
        centers[0] = new double[] { first[0], first[1], first[2] };
        for (int c = 1; c < k; c++) {
            double total = 0;
            double[] dists = new double[sampleCount];
            for (int i = 0; i < sampleCount; i++) {
                double best = double.MaxValue;
                for (int j = 0; j < c; j++) {
                    double dr = sample[i][0] - centers[j][0], dg = sample[i][1] - centers[j][1], db = sample[i][2] - centers[j][2];
                    double d = 2.0 * dr * dr + 3.0 * dg * dg + 1.5 * db * db;
                    if (d < best) best = d;
                }
                dists[i] = best; total += best;
            }
            double pick = rng.NextDouble() * total, acc = 0;
            int chosen = 0;
            for (int i = 0; i < sampleCount; i++) { acc += dists[i]; if (acc >= pick) { chosen = i; break; } }
            centers[c] = new double[] { sample[chosen][0], sample[chosen][1], sample[chosen][2] };
        }

        for (int iter = 0; iter < 14; iter++) {
            double[,] sums = new double[k, 3];
            int[] cnts = new int[k];
            for (int i = 0; i < sampleCount; i++) {
                int bi = 0; double best = double.MaxValue;
                for (int c = 0; c < k; c++) {
                    double dr = sample[i][0] - centers[c][0], dg = sample[i][1] - centers[c][1], db = sample[i][2] - centers[c][2];
                    double d = 2.0 * dr * dr + 3.0 * dg * dg + 1.5 * db * db;
                    if (d < best) { best = d; bi = c; }
                }
                sums[bi, 0] += sample[i][0]; sums[bi, 1] += sample[i][1]; sums[bi, 2] += sample[i][2]; cnts[bi]++;
            }
            for (int c = 0; c < k; c++) {
                if (cnts[c] > 0) { centers[c][0] = sums[c, 0] / cnts[c]; centers[c][1] = sums[c, 1] / cnts[c]; centers[c][2] = sums[c, 2] / cnts[c]; }
            }
        }

        // Sort light -> dark
        Array.Sort(centers, (a, b) => {
            double la = 0.299 * a[0] + 0.587 * a[1] + 0.114 * a[2];
            double lb = 0.299 * b[0] + 0.587 * b[1] + 0.114 * b[2];
            return lb.CompareTo(la);
        });

        int[] grid = new int[gw * gh];
        for (int i = 0; i < gw * gh; i++) {
            int r = rgb[i * 3], g = rgb[i * 3 + 1], b = rgb[i * 3 + 2];
            if (r > 236 && g > 236 && b > 236) { grid[i] = -1; continue; }
            int bi = 0; double best = double.MaxValue;
            for (int c = 0; c < k; c++) {
                double dr = r - centers[c][0], dg = g - centers[c][1], db = b - centers[c][2];
                double d = 2.0 * dr * dr + 3.0 * dg * dg + 1.5 * db * db;
                if (d < best) { best = d; bi = c; }
            }
            grid[i] = bi;
        }

        double sx = (double)targetW / gw;
        double sy = (double)targetH / gh;

        Func<int, int, int, int, int, List<int>> extractRuns = (ci, y0, y1, yStep, minLen) => {
            var pk = new List<int>();
            for (int y = y0; y < y1; y += yStep) {
                int x = 0;
                while (x < gw) {
                    if (grid[y * gw + x] == ci) {
                        int x0 = x;
                        while (x < gw && grid[y * gw + x] == ci) x++;
                        if ((x - x0) >= minLen) {
                            int px0 = ox + (int)Math.Round(x0 * sx);
                            int px1 = ox + (int)Math.Round((x - 1) * sx);
                            int py  = oy + (int)Math.Round(y * sy);
                            if (px1 - px0 > 60) {
                                pk.Add(3); pk.Add(px0); pk.Add(py); pk.Add((px0 + px1) / 2); pk.Add(py); pk.Add(px1); pk.Add(py);
                            } else {
                                pk.Add(2); pk.Add(px0); pk.Add(py); pk.Add(px1); pk.Add(py);
                            }
                        }
                    } else x++;
                }
            }
            return pk;
        };

        var sb = new StringBuilder(65536);
        sb.Append('[');
        bool firstLayer = true;
        int totalStrokes = 0;

        Action<int, int, List<int>> appendLayer = (ci, brushPx, pk) => {
            if (pk.Count == 0) return;
            if (!firstLayer) sb.Append(',');
            firstLayer = false;
            string hex = string.Format("{0:X2}{1:X2}{2:X2}",
                Math.Max(0, Math.Min(255, (int)Math.Round(centers[ci][0]))),
                Math.Max(0, Math.Min(255, (int)Math.Round(centers[ci][1]))),
                Math.Max(0, Math.Min(255, (int)Math.Round(centers[ci][2]))));
            sb.Append("{\"hex\":\"").Append(hex).Append("\",\"brushPx\":").Append(brushPx).Append(",\"packed\":[");
            for (int i = 0; i < pk.Count; i++) {
                if (i > 0) sb.Append(',');
                sb.Append(pk[i]);
            }
            sb.Append("]}");
            int idx = 0;
            while (idx < pk.Count) { idx += 1 + pk[idx] * 2; totalStrokes++; }
        };

        // Pass 1: 14px solid base fill
        for (int c = 0; c < k; c++) appendLayer(c, 14, extractRuns(c, 0, gh, 3, 3));
        // Pass 2: 7px smooth midtone shading
        for (int c = 0; c < k; c++) appendLayer(c, 7, extractRuns(c, (int)(gh * 0.05), (int)(gh * 0.85), 2, 2));
        // Pass 3: 3px crisp dark details
        for (int c = Math.Max(0, k - 4); c < k; c++) appendLayer(c, 3, extractRuns(c, (int)(gh * 0.10), (int)(gh * 0.75), 1, 2));

        sb.Append(']');
        File.WriteAllText(outJsonPath, sb.ToString(), new UTF8Encoding(false));
        return string.Format("OK:{0}:colors={1}:strokes={2}", outJsonPath, k, totalStrokes);
    }
}
