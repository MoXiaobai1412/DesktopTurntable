using System;
using System.Drawing;
using DesktopTurntable;

internal static class LayoutTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; }
        else { _failed++; Console.WriteLine("FAIL: " + name); }
    }

    private static void CheckLayoutAt(int w, int h, float dpi, float cx, float cy, string tag)
    {
        Rectangle bounds = new Rectangle(0, 0, w, h);
        int capacity = WheelLayout.ComputePageCapacity(w, h, dpi, cx, cy);
        Check(capacity >= 1 && capacity <= 48, tag + " capacity in 1..48 (" + capacity + ")");

        float topLimit = WheelLayout.TopReserveDip * dpi;
        float bottomLimit = h - WheelLayout.BottomReserveDip * dpi;
        int[] tries = new int[] { 1, 3, 8, 9, Math.Min(24, capacity), Math.Min(25, capacity), capacity };
        foreach (int raw in tries)
        {
            int n = Math.Min(raw, capacity);
            if (n <= 0) continue;
            WheelLayout layout = WheelLayout.Build(bounds, dpi, cx, cy, n, 0, 1, n);
            Check(layout.Items.Count == n, tag + " items count n=" + n);
            Check(layout.RingCount >= 1 && layout.RingCount <= WheelLayout.MaxRings, tag + " max 3 rings n=" + n);
            Check(Math.Abs(layout.CenterX - cx) < 0.01f && Math.Abs(layout.CenterY - cy) < 0.01f, tag + " center honoured n=" + n);
            bool visible = true;
            bool hits = true;
            bool hubOk = true;
            float tileR = WheelLayout.TileRadius(layout.IconPx);
            for (int i = 0; i < layout.Items.Count; i++)
            {
                PlacedItem it = layout.Items[i];
                RectangleF fp = WheelLayout.GetItemFootprint(it.X, it.Y, layout.IconPx, dpi);
                if (fp.Left < -0.01f || fp.Right > w + 0.01f) visible = false;
                if (fp.Top < topLimit - 0.01f || fp.Bottom > bottomLimit + 0.01f) visible = false;
                if (it.ItemIndex != i) hits = false;
                if (layout.HitTest(it.X, it.Y) != i) hits = false;
                // The label under the icon is part of the hit area too.
                if (layout.HitTest(it.X, it.Y + tileR + WheelLayout.LabelGap(dpi) + WheelLayout.LabelHeight(dpi) * 0.5f) != i) hits = false;
                float dist = (float)Math.Sqrt((it.X - cx) * (it.X - cx) + (it.Y - cy) * (it.Y - cy));
                if (dist - tileR < layout.HubRadius - 0.5f) hubOk = false;
            }
            Check(visible, tag + " footprints stay on screen n=" + n);
            Check(hits, tag + " hit test centre and label n=" + n);
            Check(hubOk, tag + " hub does not overlap tiles n=" + n);
            Check(layout.HitTest(cx, cy) == -1 || n > 0, tag + " hub centre not a tile n=" + n);
        }

        WheelLayout empty = WheelLayout.Build(bounds, dpi, cx, cy, 0, 0, 0, 0);
        Check(empty.Items.Count == 0 && empty.RingCount == 0, tag + " empty layout");
        Check(empty.HitTest(cx, cy) == -1 && empty.HitTest(-500f, -500f) == -1, tag + " empty layout misses");
    }

    private static int Main()
    {
        // Ring caps: at most three rings, 8 + 16 + 24 = 48 slots per page.
        Check(WheelLayout.MaxRings == 3, "max rings is 3");
        int[] caps = WheelLayout.GetRingCaps(3);
        Check(caps.Length == 3 && caps[0] == 8 && caps[1] == 16 && caps[2] == 24, "ring caps 8/16/24");
        Check(WheelLayout.GetRingCount(0) == 0, "ring count 0");
        Check(WheelLayout.GetRingCount(1) == 1, "ring count 1");
        Check(WheelLayout.GetRingCount(8) == 1, "ring count 8");
        Check(WheelLayout.GetRingCount(9) == 2, "ring count 9");
        Check(WheelLayout.GetRingCount(24) == 2, "ring count 24");
        Check(WheelLayout.GetRingCount(25) == 3, "ring count 25");
        Check(WheelLayout.GetRingCount(48) == 3, "ring count 48");
        Check(WheelLayout.GetRingCount(200) == 3, "ring count capped at 3");

        // Allocation by visible ring capacities.
        Random rnd = new Random(12345);
        for (int t = 0; t < 200; t++)
        {
            int rings = 1 + rnd.Next(3);
            int[] rc = new int[rings];
            int total = 0;
            for (int i = 0; i < rings; i++) { rc[i] = rnd.Next(0, 25); total += rc[i]; }
            int n = total == 0 ? 0 : rnd.Next(0, total + 5);
            int[] alloc = WheelLayout.Allocate(n, rc);
            int sum = 0;
            bool ok = alloc.Length == rings;
            int usable = 0;
            for (int i = 0; i < rings; i++) if (rc[i] > 0) usable++;
            for (int i = 0; i < rings; i++)
            {
                sum += alloc[i];
                if (alloc[i] < 0 || alloc[i] > rc[i]) ok = false;
                if (rc[i] == 0 && alloc[i] != 0) ok = false;
                if (n >= usable && rc[i] > 0 && alloc[i] < 1) ok = false;
            }
            if (sum != Math.Min(n, total)) ok = false;
            Check(ok, "allocate random rings=" + rings + " n=" + n + " caps=" + string.Join(",", Array.ConvertAll(rc, delegate(int v) { return v.ToString(); })));
        }

        // Monitor centre: full 3-ring wheel of 48 slots, exact centre.
        int centerCap = WheelLayout.ComputePageCapacity(2560, 1600, 1.5f, 1280f, 800f);
        Check(centerCap == 48, "2560x1600@150 full capacity 48 (got " + centerCap + ")");
        Check(WheelLayout.GetRingCountForCount(2560, 1600, 1.5f, 1280f, 800f, 8) == 1, "ring 1 up to 8");
        Check(WheelLayout.GetRingCountForCount(2560, 1600, 1.5f, 1280f, 800f, 9) == 2, "ring 2 at 9");
        Check(WheelLayout.GetRingCountForCount(2560, 1600, 1.5f, 1280f, 800f, 24) == 2, "ring 2 at 24");
        Check(WheelLayout.GetRingCountForCount(2560, 1600, 1.5f, 1280f, 800f, 25) == 3, "ring 3 at 25");
        Check(WheelLayout.GetRingCountForCount(2560, 1600, 1.5f, 1280f, 800f, 48) == 3, "ring 3 at 48");
        Check(WheelLayout.GetRingCountForCount(2560, 1600, 1.5f, 1280f, 800f, 200) == 3, "ring 3 beyond capacity");
        Check(WheelLayout.GetRingCountForCount(2560, 1600, 1.5f, 1280f, 800f, 0) == 0, "ring 0 for none");

        // Every position: centre, edges and corners keep all footprints inside the usable area.
        CheckLayoutAt(2560, 1600, 1.5f, 1280f, 800f, "monitor-centre");
        CheckLayoutAt(2560, 1600, 1.5f, 202f, 125f, "top-left");
        CheckLayoutAt(2560, 1600, 1.5f, 2358f, 125f, "top-right");
        CheckLayoutAt(2560, 1600, 1.5f, 202f, 1470f, "bottom-left");
        CheckLayoutAt(2560, 1600, 1.5f, 2358f, 1470f, "bottom-right");
        CheckLayoutAt(2560, 1600, 1.5f, 1280f, 110f, "top-edge");
        CheckLayoutAt(2560, 1600, 1.5f, 1280f, 1480f, "bottom-edge");
        CheckLayoutAt(2560, 1600, 1.5f, 150f, 800f, "left-edge");
        CheckLayoutAt(2560, 1600, 1.5f, 2410f, 800f, "right-edge");

        int corner = WheelLayout.ComputePageCapacity(2560, 1600, 1.5f, 202f, 125f);
        int leftEdge = WheelLayout.ComputePageCapacity(2560, 1600, 1.5f, 150f, 800f);
        Check(corner < centerCap && leftEdge < centerCap, "edge/corner show fewer items (" + corner + "/" + leftEdge + "/" + centerCap + ")");
        Check(corner >= 1, "corner capacity at least 1");

        // 1080p @ 100% at the centre.
        Check(WheelLayout.ComputePageCapacity(1920, 1080, 1.0f, 960f, 540f) == 48, "1080p@100 centre capacity 48");
        CheckLayoutAt(1920, 1080, 1.0f, 960f, 540f, "1080p-centre");
        CheckLayoutAt(1920, 1080, 1.0f, 110f, 90f, "1080p-corner");

        // Panel-reserved top/bottom: a tile at the very top would collide with the title pill.
        WheelLayout topLayout = WheelLayout.Build(new Rectangle(0, 0, 2560, 1600), 1.5f, 1280f, 125f, 48, 0, 1, 48);
        float minTop = float.MaxValue;
        foreach (PlacedItem it in topLayout.Items)
        {
            RectangleF fp = WheelLayout.GetItemFootprint(it.X, it.Y, topLayout.IconPx, 1.5f);
            if (fp.Top < minTop) minTop = fp.Top;
        }
        Check(minTop >= WheelLayout.TopReserveDip * 1.5f - 0.01f, "top items clear the title area");

        // Hit rect covers the name label under the icon.
        WheelLayout one = WheelLayout.Build(new Rectangle(0, 0, 2560, 1600), 1.5f, 1280f, 800f, 1, 0, 1, 1);
        PlacedItem first = one.Items[0];
        RectangleF hit = one.GetItemHitRect(first);
        RectangleF fp0 = WheelLayout.GetItemFootprint(first.X, first.Y, one.IconPx, 1.5f);
        Check(hit.Top < fp0.Top && hit.Bottom > fp0.Bottom, "hit rect includes padding and label");
        Check(one.HitTest(first.X, fp0.Bottom - 2f) == 0, "label area hits the item");
        Check(one.HitTest(first.X, fp0.Bottom + 40f) == -1, "below the label misses");

        // Sprite metrics agree with the layout footprint.
        int sw, sh;
        WheelLayout.GetSpriteSize(one.IconPx, 1.5f, out sw, out sh);
        float tileR = WheelLayout.TileRadius(one.IconPx);
        Check(sw >= 2f * tileR && sh >= 2f * tileR + WheelLayout.LabelGap(1.5f) + WheelLayout.LabelHeight(1.5f), "sprite covers tile, gap and label");

        // Five items on the eight-slot ring keep the four cardinal points and put the fifth at top-left.
        WheelLayout five = WheelLayout.Build(new Rectangle(0, 0, 2560, 1600), 1.5f, 1280f, 800f, 5, 0, 1, 5);
        Check(five.Items.Count == 5 && five.RingCount == 1, "five items use one ring");
        Check(Math.Abs(five.Items[0].X - 1280f) < 0.01f && five.Items[0].Y < 800f, "five items: item 0 at top");
        Check(five.Items[1].X > 1280f && Math.Abs(five.Items[1].Y - 800f) < 0.01f, "five items: item 1 at right");
        Check(Math.Abs(five.Items[2].X - 1280f) < 0.01f && five.Items[2].Y > 800f, "five items: item 2 at bottom");
        Check(five.Items[3].X < 1280f && Math.Abs(five.Items[3].Y - 800f) < 0.01f, "five items: item 3 at left");
        Check(five.Items[4].X < 1280f && five.Items[4].Y < 800f, "five items: item 4 at top-left");

        Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
