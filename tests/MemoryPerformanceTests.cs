using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DesktopTurntable;

internal static class MemoryPerformanceTests
{
    private static int _passed;
    private static int _failed;
    private static readonly BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("  PASS " + name); }
        else { _failed++; Console.WriteLine("  FAIL " + name); }
    }

    private static object Field(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, Flags);
        if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
        return field.GetValue(target);
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, Flags);
        if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
        field.SetValue(target, value);
    }

    private static object Invoke(object target, string name, params object[] args)
    {
        MethodInfo method = target.GetType().GetMethod(name, Flags);
        if (method == null) throw new MissingMethodException(target.GetType().FullName, name);
        return method.Invoke(target, args);
    }

    private static byte[] ReadLayer(WheelForm form, int length)
    {
        byte[] data = new byte[length];
        Marshal.Copy((IntPtr)Field(form, "_layerBits"), data, 0, length);
        return data;
    }

    private static byte[] MakePattern(int w, int h)
    {
        byte[] data = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int o = (y * w + x) * 4;
                data[o] = (byte)((x * 11 + y * 3) % 256);
                data[o + 1] = (byte)((x * 5 + y * 17 + 32) % 256);
                data[o + 2] = (byte)((x * 7 + y * 29 + 90) % 256);
                data[o + 3] = 255;
            }
        }
        return data;
    }

    /// <summary>Straightforward two-stage box blur used as the oracle for the fast in-place one.</summary>
    private static byte[] ReferenceBoxBlur(byte[] source, int w, int h, int radius)
    {
        byte[] horizontal = new byte[source.Length];
        byte[] result = new byte[source.Length];
        int window = radius * 2 + 1;
        int half = window / 2;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int b = 0, g = 0, r = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int sx = x + k;
                    int xx = sx < 0 ? 0 : (sx >= w ? w - 1 : sx);
                    int i = (y * w + xx) * 4;
                    b += source[i]; g += source[i + 1]; r += source[i + 2];
                }
                int o = (y * w + x) * 4;
                horizontal[o] = (byte)((b + half) / window);
                horizontal[o + 1] = (byte)((g + half) / window);
                horizontal[o + 2] = (byte)((r + half) / window);
                horizontal[o + 3] = 255;
            }
        }
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int b = 0, g = 0, r = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int sy = y + k;
                    int yy = sy < 0 ? 0 : (sy >= h ? h - 1 : sy);
                    int i = (yy * w + x) * 4;
                    b += horizontal[i]; g += horizontal[i + 1]; r += horizontal[i + 2];
                }
                int o = (y * w + x) * 4;
                result[o] = (byte)((b + half) / window);
                result[o + 1] = (byte)((g + half) / window);
                result[o + 2] = (byte)((r + half) / window);
                result[o + 3] = 255;
            }
        }
        return result;
    }

    private static bool Same(byte[] a, byte[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    private static string FirstDifference(byte[] a, byte[] b)
    {
        for (int i = 0; i < a.Length; i++)
            if (a[i] != b[i]) return "byte " + i + ": " + a[i] + " vs " + b[i];
        return "none";
    }

    private sealed class SolidAnimatedEffect : BackdropEffect
    {
        public override string Id { get { return "test-memory-animated"; } }
        public override string DisplayName { get { return "Animated memory test"; } }
        public override bool Animated { get { return true; } }
        public override void PaintStatic(Graphics g, Rectangle bounds, float dpiScale)
        {
            g.Clear(Color.FromArgb(255, 100, 200, 40));
        }
        public override void PaintFrame(Graphics g, Rectangle bounds, float dpiScale, double seconds)
        {
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                g.FillEllipse(b, bounds.Width / 2 - 18, bounds.Height / 2 - 12, 36, 24);
        }
    }

    private static void TestDisposedWorkspace()
    {
        Console.WriteLine("Layer and blur workspace release");
        bool oldSuppress = WheelForm.SuppressWindow;
        WheelForm.SuppressWindow = true;
        try
        {
            using (WheelForm form = new WheelForm())
            {
                IntPtr ignored = form.Handle;
                Invoke(form, "EnsureLayerSurface", 1024, 512);
                long before = GC.GetTotalMemory(true);
                SetField(form, "_backdropBlur", 8);
                SetField(form, "_dpi", 1f);
                SetField(form, "_targetOpacity", 0.8f);
                Invoke(form, "ApplyBackdropFinish", 1024, 512);
                long during = GC.GetTotalMemory(true);
                long growth = during - before;
                Check(growth < 1024 * 1024, "visible blur retains no full-frame managed copies (growth " + (growth / 1024) + " KB)");
                Check((byte[])Field(form, "_rowInput") == null || ((byte[])Field(form, "_rowInput")).Length == 1024 * 4, "horizontal scratch is one scanline");
                Check((byte[])Field(form, "_blurRing") == null || ((byte[])Field(form, "_blurRing")).Length == 9 * 1024 * 4, "vertical scratch is a small radius-sized ring");
                Invoke(form, "HideOverlayNow");
                Check(Field(form, "_layerBitmap") == null, "hide releases layered Bitmap");
                Check(((IntPtr)Field(form, "_layerDib")) == IntPtr.Zero, "hide releases native DIB section");
                Check(((IntPtr)Field(form, "_layerBits")) == IntPtr.Zero, "hide detaches DIB bits");
                Check(Field(form, "_rowInput") == null && Field(form, "_rowPixels") == null, "hide releases row buffers");
                Check(Field(form, "_blurRing") == null && Field(form, "_blurDiv") == null && Field(form, "_blurSumB") == null, "hide releases ring, sums and lookup table");
                long after = GC.GetTotalMemory(true);
                Check(after - before < 1024 * 1024, "managed heap returns after hide (retained " + ((after - before) / 1024) + " KB)");
                Invoke(form, "HideOverlayNow");
                Check(Field(form, "_layerBitmap") == null, "repeated hide is harmless");
            }
        }
        finally { WheelForm.SuppressWindow = oldSuppress; }
    }

    private static void TestBlurMatchesReference()
    {
        Console.WriteLine("Row-major blur and combined veil");
        bool oldSuppress = WheelForm.SuppressWindow;
        WheelForm.SuppressWindow = true;
        try
        {
            int w = 64, h = 48, radius = 3;
            byte[] input = MakePattern(w, h);
            byte[] expectedBlur = ReferenceBoxBlur(input, w, h, radius);
            int opacityByte = (int)Math.Round(0.8f * 255f);
            byte[] expectedCombined = new byte[input.Length];
            for (int i = 0; i < input.Length; i += 4)
            {
                expectedCombined[i] = (byte)((expectedBlur[i] * opacityByte + 127) / 255);
                expectedCombined[i + 1] = (byte)((expectedBlur[i + 1] * opacityByte + 127) / 255);
                expectedCombined[i + 2] = (byte)((expectedBlur[i + 2] * opacityByte + 127) / 255);
                expectedCombined[i + 3] = (byte)opacityByte;
            }
            using (WheelForm form = new WheelForm())
            {
                IntPtr ignored = form.Handle;
                Invoke(form, "EnsureLayerSurface", w, h);
                SetField(form, "_backdropBlur", radius);
                SetField(form, "_dpi", 1f);
                SetField(form, "_targetOpacity", 0.8f);
                Marshal.Copy(input, 0, (IntPtr)Field(form, "_layerBits"), input.Length);
                Invoke(form, "ApplyBackdropBlur", w, h);
                byte[] actualBlur = ReadLayer(form, input.Length);
                Check(Same(actualBlur, expectedBlur), "fast box blur matches separable reference exactly (" + FirstDifference(actualBlur, expectedBlur) + ")");
                Check((int)Field(form, "_blurDivWindow") == radius * 2 + 1, "division lookup follows blur radius");
                Marshal.Copy(input, 0, (IntPtr)Field(form, "_layerBits"), input.Length);
                Invoke(form, "ApplyBackdropFinish", w, h);
                byte[] actualCombined = ReadLayer(form, input.Length);
                Check(Same(actualCombined, expectedCombined), "blur + folded veil alpha matches the previous two-pass result (" + FirstDifference(actualCombined, expectedCombined) + ")");
                Check(actualCombined[3] == opacityByte, "combined pass writes the requested veil alpha");
                Check(actualCombined[4] > 0 && actualCombined[7] == opacityByte, "blurred colour is premultiplied before drawing the foreground");
                // A second radius exercises rebuilding the ring/lookup without leaking prior state.
                SetField(form, "_backdropBlur", 5);
                byte[] radius5 = ReferenceBoxBlur(input, w, h, 5);
                Marshal.Copy(input, 0, (IntPtr)Field(form, "_layerBits"), input.Length);
                Invoke(form, "ApplyBackdropBlur", w, h);
                byte[] actual5 = ReadLayer(form, input.Length);
                Check(Same(actual5, radius5), "changing blur radius rebuilds lookup and ring correctly (" + FirstDifference(actual5, radius5) + ")");
            }
        }
        finally { WheelForm.SuppressWindow = oldSuppress; }
    }

    private static void TestBrightnessRows()
    {
        Console.WriteLine("Row brightness and no extra animated bitmap");
        bool oldSuppress = WheelForm.SuppressWindow;
        WheelForm.SuppressWindow = true;
        try
        {
            using (WheelForm form = new WheelForm())
            {
                IntPtr ignored = form.Handle;
                int w = 8, h = 4;
                byte[] input = new byte[w * h * 4];
                for (int i = 0; i < input.Length; i += 4)
                {
                    input[i] = 40; input[i + 1] = 200; input[i + 2] = 100; input[i + 3] = 255;
                }
                Invoke(form, "EnsureLayerSurface", w, h);
                Marshal.Copy(input, 0, (IntPtr)Field(form, "_layerBits"), input.Length);
                SetField(form, "_backdropBrightness", 0.75f);
                Invoke(form, "ApplyBackdropBrightness", w, h);
                byte[] actual = ReadLayer(form, input.Length);
                Check(actual[0] == 30 && actual[1] == 150 && actual[2] == 75 && actual[3] == 255, "brightness row pass scales BGR and keeps opaque backdrop");
                Marshal.Copy(input, 0, (IntPtr)Field(form, "_layerBits"), input.Length);
                SetField(form, "_backdropBrightness", 1.5f);
                Invoke(form, "ApplyBackdropBrightness", w, h);
                actual = ReadLayer(form, input.Length);
                Check(actual[0] == 60 && actual[1] == 255 && actual[2] == 150, "brightness above one clamps channels at 255");
            }
        }
        finally { WheelForm.SuppressWindow = oldSuppress; }

        WheelForm.SuppressWindow = false;
        try
        {
            using (WheelForm form = new WheelForm())
            {
                int w = 160, h = 96;
                form.Bounds = new Rectangle(0, 0, w, h);
                IntPtr handle = form.Handle;
                SolidAnimatedEffect fx = new SolidAnimatedEffect();
                SetField(form, "_effect", fx);
                SetField(form, "_effectId", fx.Id);
                SetField(form, "_dpi", 1f);
                SetField(form, "_backdropBlur", 4);
                SetField(form, "_backdropBrightness", 0.75f);
                SetField(form, "_targetOpacity", 0.8f);
                SetField(form, "_effectSeconds", 1.25);
                Invoke(form, "RenderLayered", w, h);
                Check(Field(form, "_backdropStatic") != null, "layered animated backdrop creates cached static layer");
                Check(Field(form, "_backdropScratch") == null, "animated brightness renders without a second full-screen bitmap");
                Check(Field(form, "_layerBitmap") != null, "layered surface exists after render");
                byte[] raw = ReadLayer(form, w * h * 4);
                int p = (2 * w + 2) * 4;
                Check(raw[p] == 24 && raw[p + 1] == 120 && raw[p + 2] == 60 && raw[p + 3] == 204,
                    "animated path folds brightness, blur and veil into the DIB pixels (" + raw[p] + "," + raw[p + 1] + "," + raw[p + 2] + "," + raw[p + 3] + ")");
                Invoke(form, "HideOverlayNow");
                Check(Field(form, "_layerBitmap") == null && Field(form, "_backdropStatic") == null && Field(form, "_rowInput") == null, "closing animated overlay releases every layer");
            }
        }
        finally { WheelForm.SuppressWindow = oldSuppress; }
    }

    private static int Main()
    {
        Console.WriteLine("MemoryPerformanceTests");
        try
        {
            TestDisposedWorkspace();
            TestBlurMatchesReference();
            TestBrightnessRows();
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine("  ERROR " + ex);
        }
        Console.WriteLine();
        Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
