using System;
using System.Drawing;
using System.Drawing.Drawing2D;

// Example DesktopTurntable backdrop effect plugin.
// Build (from the repository root):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:library /reference:dist\DesktopTurntable.exe /out:MyEffect.dll examples\MyBackdropEffect.cs
// Then copy MyEffect.dll to %LOCALAPPDATA%\DesktopTurntable\effects and use the tray menu
// Control Panel -> "外观与灰幕" -> "重新加载特效" (or restart the app).
namespace DesktopTurntable
{
    public sealed class MyBackdropEffect : BackdropEffect
    {
        public override string Id { get { return "my-effect"; } }
        public override string DisplayName { get { return "我的特效"; } }
        public override bool Animated { get { return true; } }

        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            using (LinearGradientBrush br = new LinearGradientBrush(
                new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height + 1),
                Color.FromArgb(255, 24, 16, 34), Color.FromArgb(255, 8, 8, 14), LinearGradientMode.Vertical))
            {
                g.FillRectangle(br, bounds);
            }
        }

        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            // A slowly orbiting soft dot (nearly anything drawn with GDI+ works).
            float w = bounds.Width, h = bounds.Height;
            float cx = w * 0.5f + (float)Math.Cos(seconds * 0.8) * w * 0.25f;
            float cy = h * 0.5f + (float)Math.Sin(seconds * 0.8) * h * 0.20f;
            float r = 60f * (dpiScale <= 0f ? 1f : dpiScale);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 255, 150, 220)))
            {
                g.FillEllipse(b, cx - r, cy - r, r * 2f, r * 2f);
            }
        }
    }
}
