param(
    [string]$Source = (Join-Path $PSScriptRoot '..\Assets\biohazard-source.png'),
    [string]$OutDir = (Join-Path $PSScriptRoot '..\Assets')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$code = @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class ContaminationIconGen
{
    private static readonly Color Lime = Color.FromArgb(0xA8, 0xE6, 0x2E);
    private static readonly Color Badge = Color.FromArgb(0x0F, 0x1A, 0x10);

    public static void Generate(string sourcePath, string outDir)
    {
        Directory.CreateDirectory(outDir);

        using (Bitmap source = new Bitmap(sourcePath))
        {
            Rectangle bounds = FindBounds(source, 8);
            using (Bitmap cropped = source.Clone(bounds, PixelFormat.Format32bppArgb))
            {
                using (Bitmap header = Recolor(cropped, 1024))
                {
                    header.Save(Path.Combine(outDir, "biohazard-lime.png"), ImageFormat.Png);
                }

                int[] sizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
                List<byte[]> frames = new List<byte[]>();

                foreach (int size in sizes)
                {
                    using (Bitmap badge = MakeBadge(cropped, size))
                    {
                        frames.Add(size == 256 ? EncodePng(badge) : EncodeDib(badge));
                    }
                }

                WriteIco(Path.Combine(outDir, "app.ico"), sizes, frames);
            }
        }
    }

    private static Rectangle FindBounds(Bitmap bitmap, byte threshold)
    {
        int minX = bitmap.Width;
        int minY = bitmap.Height;
        int maxX = -1;
        int maxY = -1;

        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);

        try
        {
            byte[] row = new byte[data.Stride];

            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, data.Stride);

                for (int x = 0; x < bitmap.Width; x++)
                {
                    if (row[x * 4 + 3] <= threshold)
                    {
                        continue;
                    }

                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        if (maxX < minX || maxY < minY)
        {
            return new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        }

        return Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }

    private static Bitmap Recolor(Bitmap cropped, int size)
    {
        Bitmap result = new Bitmap(size, size, PixelFormat.Format32bppArgb);

        using (Graphics graphics = Graphics.FromImage(result))
        {
            graphics.Clear(Color.Transparent);
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float scale = Math.Min((float)size / cropped.Width, (float)size / cropped.Height);
            int width = Math.Max(1, (int)Math.Round(cropped.Width * scale));
            int height = Math.Max(1, (int)Math.Round(cropped.Height * scale));

            using (Bitmap scaled = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                using (Graphics scaledGraphics = Graphics.FromImage(scaled))
                {
                    scaledGraphics.Clear(Color.Transparent);
                    scaledGraphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    scaledGraphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    scaledGraphics.DrawImage(cropped, new Rectangle(0, 0, width, height));
                }

                RecolorInPlace(scaled, Lime);
                graphics.DrawImage(scaled, (size - width) / 2, (size - height) / 2);
            }
        }

        return result;
    }

    private static Bitmap MakeBadge(Bitmap cropped, int size)
    {
        Bitmap badge = new Bitmap(size, size, PixelFormat.Format32bppArgb);

        using (Graphics graphics = Graphics.FromImage(badge))
        {
            graphics.Clear(Color.Transparent);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            float margin = Math.Max(0.5f, size * 0.035f);
            float ring = Math.Max(1f, size * 0.055f);
            RectangleF outer = new RectangleF(margin, margin, size - margin * 2, size - margin * 2);

            using (SolidBrush fill = new SolidBrush(Badge))
            {
                graphics.FillEllipse(fill, outer);
            }

            using (Pen pen = new Pen(Lime, ring))
            {
                graphics.DrawEllipse(pen, outer);
            }

            int glyphSize = Math.Max(8, (int)Math.Round(size * 0.66f));
            using (Bitmap glyph = Recolor(cropped, glyphSize))
            {
                graphics.DrawImage(glyph, (size - glyphSize) / 2, (size - glyphSize) / 2);
            }
        }

        return badge;
    }

    private static void RecolorInPlace(Bitmap bitmap, Color color)
    {
        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, bitmap.Width, bitmap.Height),
            ImageLockMode.ReadWrite,
            PixelFormat.Format32bppArgb);

        try
        {
            byte[] row = new byte[data.Stride];

            for (int y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, data.Stride);

                for (int x = 0; x < bitmap.Width; x++)
                {
                    int offset = x * 4;
                    if (row[offset + 3] == 0)
                    {
                        continue;
                    }

                    row[offset] = color.B;
                    row[offset + 1] = color.G;
                    row[offset + 2] = color.R;
                }

                Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), data.Stride);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    private static byte[] EncodePng(Bitmap bitmap)
    {
        using (MemoryStream stream = new MemoryStream())
        {
            bitmap.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
    }

    private static byte[] EncodeDib(Bitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        int xorSize = width * height * 4;
        int maskStride = ((width + 31) / 32) * 4;
        int maskSize = maskStride * height;

        BitmapData data = bitmap.LockBits(
            new Rectangle(0, 0, width, height),
            ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);

        byte[] pixels;
        try
        {
            pixels = new byte[data.Stride * height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter writer = new BinaryWriter(stream))
        {
            writer.Write(40);
            writer.Write(width);
            writer.Write(height * 2);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(0);
            writer.Write(xorSize + maskSize);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);

            for (int y = height - 1; y >= 0; y--)
            {
                writer.Write(pixels, y * width * 4, width * 4);
            }

            byte[] mask = new byte[maskSize];
            for (int y = 0; y < height; y++)
            {
                int sourceRow = (height - 1 - y) * width * 4;
                int maskRow = y * maskStride;

                for (int x = 0; x < width; x++)
                {
                    if (pixels[sourceRow + x * 4 + 3] < 8)
                    {
                        mask[maskRow + (x / 8)] |= (byte)(0x80 >> (x % 8));
                    }
                }
            }

            writer.Write(mask);
            writer.Flush();
            return stream.ToArray();
        }
    }

    private static void WriteIco(string path, int[] sizes, List<byte[]> frames)
    {
        using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (BinaryWriter writer = new BinaryWriter(stream))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);

            int offset = 6 + sizes.Length * 16;

            for (int index = 0; index < sizes.Length; index++)
            {
                int size = sizes[index];
                byte[] frame = frames[index];

                writer.Write((byte)(size >= 256 ? 0 : size));
                writer.Write((byte)(size >= 256 ? 0 : size));
                writer.Write((byte)0);
                writer.Write((byte)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(frame.Length);
                writer.Write(offset);

                offset += frame.Length;
            }

            foreach (byte[] frame in frames)
            {
                writer.Write(frame);
            }

            writer.Flush();
        }
    }
}
'@

Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing | Out-Null

[ContaminationIconGen]::Generate($Source, $OutDir)

Get-ChildItem -LiteralPath $OutDir | Select-Object Name, Length
