// Generates TinyFPS.ico: a dark rounded tile with the name. Large sizes show "tiny" over "FPS";
// small sizes (where "tiny" would be unreadable) show just "FPS".
//
// Copyright (C) 2026 ez4papiz1. Licensed under the GNU General Public License v3.0
// or (at your option) any later version. See LICENSE.txt.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class MakeIcon
{
    static readonly Color Tile = Color.FromArgb(255, 22, 22, 22);
    static readonly Color Edge = Color.FromArgb(255, 48, 48, 48);
    static readonly Color Accent = Color.FromArgb(255, 255, 0, 255);   // #FF00FF, same as the counter text
    static readonly Color Gray = Color.FromArgb(255, 170, 170, 170);

    static void Main(string[] args)
    {
        string ico = args[0], preview = args[1];
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };
        var images = new List<Bitmap>();
        foreach (int s in sizes) images.Add(Draw(s));
        WriteIco(ico, sizes, images);

        // Preview: every size at 1x on dark and light backgrounds, plus 4x zooms of the small ones.
        using (var sheet = new Bitmap(1100, 560))
        using (Graphics g = Graphics.FromImage(sheet))
        {
            g.Clear(Color.White);
            g.FillRectangle(new SolidBrush(Color.FromArgb(32, 32, 32)), 0, 0, 1100, 280);
            int x = 10;
            for (int i = 0; i < sizes.Length; i++) { g.DrawImage(images[i], x, 10, sizes[i], sizes[i]); g.DrawImage(images[i], x, 290, sizes[i], sizes[i]); x += sizes[i] + 12; }
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            x = 10;
            foreach (int i in new[] { 0, 2, 3, 5 }) { g.DrawImage(images[i], x, 160, sizes[i] * 4, sizes[i] * 4); g.DrawImage(images[i], x, 440, sizes[i] * 4, sizes[i] * 4); x += sizes[i] * 4 + 16; }
            sheet.Save(preview, ImageFormat.Png);
        }
    }

    static Bitmap Draw(int s)
    {
        var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            // Tile: square with rounded corners, a hair-thin lighter edge on bigger sizes.
            float inset = s >= 32 ? s / 32f : 0f;
            float r = s * 0.22f;
            using (GraphicsPath tile = Rounded(new RectangleF(inset, inset, s - 2 * inset, s - 2 * inset), r))
            {
                using (var b = new SolidBrush(Tile)) g.FillPath(b, tile);
                if (s >= 32) using (var p = new Pen(Edge, Math.Max(1f, s / 64f))) g.DrawPath(p, tile);
            }

            bool twoLines = s >= 40;
            if (twoLines)
            {
                // "tiny" small and quiet, "FPS" big in the accent color; together centred in the tile.
                RectangleF fps = Fit(g, "FPS", "Segoe UI Black", FontStyle.Regular, s * 0.70f, Accent, 0, 0, false);
                RectangleF tiny = Fit(g, "tiny", "Segoe UI Semibold", FontStyle.Regular, s * 0.42f, Gray, 0, 0, false);
                float gap = s * 0.04f;
                float total = tiny.Height + gap + fps.Height;
                float top = (s - total) / 2f;
                Fit(g, "tiny", "Segoe UI Semibold", FontStyle.Regular, s * 0.42f, Gray, s / 2f, top, true);
                Fit(g, "FPS", "Segoe UI Black", FontStyle.Regular, s * 0.70f, Accent, s / 2f, top + tiny.Height + gap, true);
            }
            else
            {
                RectangleF fps = Fit(g, "FPS", "Segoe UI Black", FontStyle.Regular, s * 0.84f, Accent, 0, 0, false);
                Fit(g, "FPS", "Segoe UI Black", FontStyle.Regular, s * 0.84f, Accent, s / 2f, (s - fps.Height) / 2f, true);
            }
        }
        return bmp;
    }

    // Scales text to the given width. With draw, its top centre goes at (cx, top). Returns the scaled size.
    static RectangleF Fit(Graphics g, string text, string family, FontStyle style, float width, Color color, float cx, float top, bool draw)
    {
        using (var fam = new FontFamily(family))
        using (var path = new GraphicsPath())
        {
            path.AddString(text, fam, (int)style, 100f, PointF.Empty, StringFormat.GenericTypographic);
            RectangleF b = path.GetBounds();
            float k = width / b.Width;
            if (draw)
            {
                using (var m = new Matrix())
                {
                    m.Translate(cx - b.Width * k / 2f, top);
                    m.Scale(k, k);
                    m.Translate(-b.X, -b.Y);
                    path.Transform(m);
                }
                using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
            }
            return new RectangleF(0, 0, b.Width * k, b.Height * k);
        }
    }

    static GraphicsPath Rounded(RectangleF rc, float r)
    {
        var p = new GraphicsPath();
        float d = r * 2;
        p.AddArc(rc.X, rc.Y, d, d, 180, 90);
        p.AddArc(rc.Right - d, rc.Y, d, d, 270, 90);
        p.AddArc(rc.Right - d, rc.Bottom - d, d, d, 0, 90);
        p.AddArc(rc.X, rc.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ICO with classic 32-bit DIB entries (readable by .NET's Icon class) and PNG for 256 px.
    static void WriteIco(string path, int[] sizes, List<Bitmap> images)
    {
        var blobs = new List<byte[]>();
        for (int i = 0; i < sizes.Length; i++)
        {
            int s = sizes[i];
            var ms = new MemoryStream();
            if (s >= 256) images[i].Save(ms, ImageFormat.Png);
            else
            {
                var w = new BinaryWriter(ms);
                w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(s * s * 4);
                w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = s - 1; y >= 0; y--)
                    for (int x = 0; x < s; x++) { Color c = images[i].GetPixel(x, y); w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A); }
                w.Write(new byte[((s + 31) / 32) * 4 * s]);   // AND mask, unused with alpha
                w.Flush();
            }
            blobs.Add(ms.ToArray());
        }
        using (var w = new BinaryWriter(File.Create(path)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte d = (byte)(sizes[i] >= 256 ? 0 : sizes[i]);
                w.Write(d); w.Write(d); w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
                w.Write(blobs[i].Length); w.Write(offset);
                offset += blobs[i].Length;
            }
            foreach (byte[] b in blobs) w.Write(b);
        }
    }
}
