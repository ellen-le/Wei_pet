using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace YuiDesktopPet
{
    // Each drawing has its own silhouette. Only loose auburn strands and the crown
    // curl bend; colored eyes, barrettes, instruments and clothing stay on the cel.
    internal sealed class HairMotion
    {
        private const int Steps = 6;
        private const int CacheLimit = 72;
        private readonly Dictionary<BitmapSource, Pose> poses = new Dictionary<BitmapSource, Pose>();
        private readonly LinkedList<Variant> recent = new LinkedList<Variant>();

        private sealed class Variant
        {
            public Pose Pose;
            public int Slot;
            public BitmapSource Image;
        }

        internal BitmapSource Apply(BitmapSource pose, double sway)
        {
            if (pose == null || double.IsNaN(sway)) return pose;
            int step = (int)Math.Round(Math.Max(-1, Math.Min(1, sway)) * Steps);
            if (step == 0) return pose;
            Pose data;
            if (!poses.TryGetValue(pose, out data))
            {
                data = new Pose(pose);
                poses.Add(pose, data);
            }
            if (data.Fixed) return pose;
            int slot = step + Steps;
            var node = data.Variants[slot];
            if (node != null)
            {
                recent.Remove(node);
                recent.AddFirst(node);
                return node.Value.Image;
            }
            var value = new Variant { Pose = data, Slot = slot, Image = data.Render(pose, (double)step / Steps) };
            data.Variants[slot] = recent.AddFirst(value);
            if (recent.Count > CacheLimit)
            {
                Variant old = recent.Last.Value;
                old.Pose.Variants[old.Slot] = null;
                recent.RemoveLast();
            }
            return value.Image;
        }

        private struct StrandPixel
        {
            public int X, Y;
            public float BendX, BendY;
        }

        private sealed class Pose
        {
            public readonly LinkedListNode<Variant>[] Variants = new LinkedListNode<Variant>[Steps * 2 + 1];
            private readonly BitmapSource basePixels;
            private readonly byte[] hairPatch;
            private readonly int patchX, patchY, patchWidth;
            private readonly int width, height;
            private readonly List<StrandPixel> strands = new List<StrandPixel>();
            public bool Fixed { get { return strands.Count == 0; } }

            public Pose(BitmapSource source)
            {
                width = source.PixelWidth;
                height = source.PixelHeight;
                basePixels = source.Format == PixelFormats.Pbgra32 ? source
                    : new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
                if (!ReferenceEquals(basePixels, source)) basePixels.Freeze();
                var pixels = new byte[width * height * 4];
                basePixels.CopyPixels(pixels, width * 4, 0);
                FindStrands(pixels);
                if (Fixed) return;

                // Keep only the small patch used for bilinear samples. The original
                // WPF cel already owns the body pixels; duplicating every whole cel
                // here would grow the working set with each new animation state.
                int x0 = width, x1 = 0, y0 = height, y1 = 0;
                foreach (var p in strands)
                {
                    int dx = (int)Math.Ceiling(Math.Abs(p.BendX)) + 1;
                    int dy = (int)Math.Ceiling(Math.Abs(p.BendY)) + 1;
                    x0 = Math.Min(x0, p.X - dx); x1 = Math.Max(x1, p.X + dx);
                    y0 = Math.Min(y0, p.Y - dy); y1 = Math.Max(y1, p.Y + dy);
                }
                patchX = Math.Max(0, x0); patchY = Math.Max(0, y0);
                patchWidth = Math.Min(width - 1, x1) - patchX + 1;
                int patchHeight = Math.Min(height - 1, y1) - patchY + 1;
                hairPatch = new byte[patchWidth * patchHeight * 4];
                for (int y = 0; y < patchHeight; y++)
                    Buffer.BlockCopy(pixels, ((y + patchY) * width + patchX) * 4,
                        hairPatch, y * patchWidth * 4, patchWidth * 4);
            }

            // Mark the connected chestnut hair mass. The upper-body limit excludes
            // loafers even on a crouching drawing and the component test excludes Giita.
            private void FindStrands(byte[] pixels)
            {
                int top = height, bottom = -1;
                for (int i = 0; i < width * height; i++)
                {
                    if (pixels[i * 4 + 3] < 96) continue;
                    int y = i / width;
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
                if (bottom <= top) return;
                int limit = Math.Min(height, top + (bottom - top) * 7 / 10 + 1);
                var hair = new bool[limit * width];
                for (int i = top * width; i < hair.Length; i++)
                {
                    int b = pixels[i * 4], g = pixels[i * 4 + 1], r = pixels[i * 4 + 2], a = pixels[i * 4 + 3];
                    hair[i] = a >= 130 && r * 255 < a * 215 && r > g * 1.22 && r - g > 12
                        && r > b * 1.35 && g + 3 >= b;
                }
                var region = new int[hair.Length];
                var queue = new int[hair.Length];
                int sequence = 0, best = 0, bestSize = 0;
                for (int i = top * width; i < hair.Length; i++)
                {
                    if (!hair[i] || region[i] != 0) continue;
                    region[i] = ++sequence;
                    queue[0] = i;
                    int write = 1;
                    for (int read = 0; read < write; read++)
                    {
                        int pos = queue[read], x = pos % width, y = pos / width;
                        for (int ny = Math.Max(top, y - 1); ny <= Math.Min(limit - 1, y + 1); ny++)
                        for (int nx = Math.Max(0, x - 1); nx <= Math.Min(width - 1, x + 1); nx++)
                        {
                            int next = ny * width + nx;
                            if (!hair[next] || region[next] != 0) continue;
                            region[next] = sequence;
                            queue[write++] = next;
                        }
                    }
                    if (write > bestSize) { best = sequence; bestSize = write; }
                }
                if (bestSize < 40) return;
                int left = width, right = -1, crown = limit, tip = top;
                for (int i = top * width; i < region.Length; i++)
                {
                    if (region[i] != best) continue;
                    int x = i % width, y = i / width;
                    left = Math.Min(left, x); right = Math.Max(right, x);
                    crown = Math.Min(crown, y); tip = Math.Max(tip, y);
                }
                // A small gap in the ink can separate the crown curl from the main bob.
                for (int y = Math.Max(top, crown - (tip - crown) / 3); y < crown; y++)
                for (int x = left; x <= right; x++)
                {
                    if (!hair[y * width + x]) continue;
                    crown = y;
                    break;
                }
                double cellScale = Math.Min(width, height) / 256.0;
                int pad = Math.Max(3, (int)Math.Ceiling(9 * cellScale));
                int x0 = Math.Max(1, left - pad), x1 = Math.Min(width - 2, right + pad);
                int y0 = Math.Max(1, crown - pad), y1 = Math.Min(limit - 1, tip + pad);
                BuildBends(pixels, hair, region, best, left, right, crown, tip, x0, x1, y0, y1, cellScale);
            }

            private void BuildBends(byte[] pixels, bool[] hair, int[] region, int best, int left, int right,
                int crown, int tip, int x0, int x1, int y0, int y1, double scale)
            {
                int w = x1 - x0 + 1, h = y1 - y0 + 1;
                if (w < 3 || h < 3) return;
                var hairDistance = new int[w * h];
                var protectedDistance = new int[w * h];
                double halfWidth = Math.Max(1, (right - left) * .5);
                double cx = left + halfWidth;
                double hairHeight = Math.Max(1, tip - crown);
                for (int y = y0; y <= y1; y++)
                {
                    int faceLeft = x1 + 1, faceRight = x0 - 1;
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = (y * width + x) * 4;
                        int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], a = pixels[i + 3];
                        if (a > 170 && r * 255 > 182 * a && g > .65 * r && b > .54 * r)
                        { faceLeft = Math.Min(faceLeft, x); faceRight = Math.Max(faceRight, x); }
                    }
                    for (int x = x0; x <= x1; x++)
                    {
                        int p = y * width + x, j = (y - y0) * w + x - x0;
                        int i = p * 4, b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], a = pixels[i + 3];
                        // Near the chin a long side-lock can overlap the space between
                        // ear and cheek. The connected hair color distinguishes it
                        // from the mouth or eyes within the skin envelope.
                        bool skin = r * 255 > 182 * a && g > .65 * r && b > .54 * r;
                        bool sideLock = y > crown + .76 * hairHeight && region[p] == best && !skin;
                        bool face = x >= faceLeft && x <= faceRight && !sideLock;
                        bool curl = hair[p] && y < crown + hairHeight * .25 && x >= left && x <= right;
                        bool moves = !face && (region[p] == best || curl);
                        hairDistance[j] = moves ? 0 : 10000;
                        bool accessoryOrClothes = b >= .79 * r || g >= .74 * r || r * 255 >= a * 215;
                        protectedDistance[j] = a > 125 && (face || (!moves && accessoryOrClothes)) ? 0 : 10000;
                    }
                }
                DistanceTransform(hairDistance, w, h);
                DistanceTransform(protectedDistance, w, h);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int j = (y - y0) * w + x - x0;
                    double t = (y - crown) / hairHeight, side = (x - cx) / halfWidth;
                    double curl = 1.8 * (1 - Ease(.025, .22, t));
                    double tips = 4.0 * Ease(.43, .97, t) * (.26 + .74 * Ease(.18, .85, Math.Abs(side)));
                    double mask = (1 - Ease(1.2, 7.8, hairDistance[j] / (3 * scale)))
                        * Ease(1.05, 6.5, protectedDistance[j] / (3 * scale));
                    double bend = Math.Max(curl, tips) * scale * mask;
                    if (bend < .025) continue;
                    strands.Add(new StrandPixel { X = x, Y = y, BendX = (float)bend,
                        BendY = (float)(-.18 * Math.Max(-1, Math.Min(1, side)) * bend) });
                }
            }

            private static double Ease(double start, double end, double x)
            {
                double t = Math.Max(0, Math.Min(1, (x - start) / (end - start)));
                return t * t * (3 - 2 * t);
            }

            // Chamfer distance (3 units horizontally, 4 diagonally), over the head
            // rectangle only. Feathering into transparent pixels keeps thin ink intact.
            private static void DistanceTransform(int[] d, int w, int h)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    int step = pass == 0 ? 1 : -1, i = pass == 0 ? 0 : d.Length - 1;
                    for (int row = 0; row < h; row++)
                    for (int col = 0; col < w; col++, i += step)
                    {
                        int distance = d[i];
                        if (col > 0) distance = Math.Min(distance, d[i - step] + 3);
                        if (row > 0)
                        {
                            int prev = i - step * w;
                            distance = Math.Min(distance, d[prev] + 3);
                            if (col > 0) distance = Math.Min(distance, d[prev - step] + 4);
                            if (col < w - 1) distance = Math.Min(distance, d[prev + step] + 4);
                        }
                        d[i] = distance;
                    }
                }
            }

            public BitmapSource Render(BitmapSource original, double sway)
            {
                var output = new byte[width * height * 4];
                basePixels.CopyPixels(output, width * 4, 0);
                foreach (var p in strands)
                {
                    double sx = Math.Max(0, Math.Min(width - 1.001, p.X - sway * p.BendX));
                    double sy = Math.Max(0, Math.Min(height - 1.001, p.Y - sway * p.BendY));
                    int x = (int)sx, y = (int)sy, src = ((y - patchY) * patchWidth + x - patchX) * 4;
                    double fx = sx - x, fy = sy - y;
                    int dst = (p.Y * width + p.X) * 4;
                    for (int c = 0; c < 4; c++)
                    {
                        double upper = hairPatch[src + c] + fx * (hairPatch[src + 4 + c] - hairPatch[src + c]);
                        int lowerIndex = src + patchWidth * 4 + c;
                        double lower = hairPatch[lowerIndex] + fx * (hairPatch[lowerIndex + 4] - hairPatch[lowerIndex]);
                        output[dst + c] = (byte)(upper + fy * (lower - upper) + .5);
                    }
                }
                var bitmap = BitmapSource.Create(width, height, original.DpiX, original.DpiY,
                    PixelFormats.Pbgra32, null, output, width * 4);
                bitmap.Freeze();
                return bitmap;
            }
        }
    }
}
