using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

internal static class MeasureTest
{
    private static void Main()
    {
        using (Bitmap bmp = new Bitmap(1400, 300, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Black);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            float dpi = 1.5f;
            using (Font f = new Font("Microsoft YaHei UI", 13.5f * dpi, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                Console.WriteLine("Font Size=" + f.Size + " SizeInPoints=" + f.SizeInPoints + " Height=" + f.Height + " GetHeight=" + f.GetHeight(g) + " g.Dpi=" + g.DpiX);
                string s = "无法读取此文件夹，松开退出";
                SizeF m1 = g.MeasureString(s, f);
                using (StringFormat gtl = new StringFormat(StringFormat.GenericTypographic))
                using (StringFormat nowrap = new StringFormat())
                {
                    nowrap.FormatFlags = StringFormatFlags.NoWrap;
                    SizeF m2 = g.MeasureString(s, f, 100000, gtl);
                    SizeF m3 = g.MeasureString(s, f, 100000, nowrap);
                    Console.WriteLine("default=" + m1 + " typographic=" + m2 + " nowrap=" + m3);
                    g.DrawString(s, f, Brushes.White, 10, 10);
                    g.DrawString(s, f, Brushes.White, 10, 60, gtl);
                    g.DrawString(s, f, Brushes.White, 10, 110, nowrap);
                }
            }
            bmp.Save("tests\\out\\measure.png", ImageFormat.Png);
            int[] rows = { 10, 60, 110 };
            for (int r = 0; r < rows.Length; r++)
            {
                int minX = 99999, maxX = -1, minY = 99999, maxY = -1;
                for (int y = rows[r]; y < rows[r] + 45 && y < bmp.Height; y++)
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        Color c = bmp.GetPixel(x, y);
                        if (c.R > 40)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                Console.WriteLine("row y=" + rows[r] + " ink x=" + minX + ".." + maxX + " w=" + (maxX - minX + 1) + " y=" + minY + ".." + maxY);
            }
        }
    }
}
