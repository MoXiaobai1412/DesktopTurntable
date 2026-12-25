using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace DesktopTurntable
{
    /// <summary>Immutable description of the monitor area the wheel is drawn into (monitor-local pixels).</summary>
    public sealed class WheelGeometry
    {
        public readonly int Width;
        public readonly int Height;
        public readonly float DpiScale;
        public readonly float CenterX;
        public readonly float CenterY;

        public WheelGeometry(int width, int height, float dpiScale, float centerX, float centerY)
        {
            Width = width;
            Height = height;
            DpiScale = dpiScale;
            CenterX = centerX;
            CenterY = centerY;
        }

        /// <summary>Number of item slots that can be shown at once at this center (3 rings max).</summary>
        public int PageCapacity
        {
            get
            {
                int n = WheelLayout.ComputePageCapacity(Width, Height, DpiScale, CenterX, CenterY);
                return n < 1 ? 1 : n;
            }
        }
    }

    public sealed class PlacedItem
    {
        public float X;
        public float Y;
        public int Ring;
        public int RingIndex;
        public int ItemIndex;
    }

    /// <summary>
    /// Pure geometry for the desktop wheel. The wheel center is the desktop folder icon position,
    /// so slots that would fall outside the monitor (or under the title/hint bars) are dropped and
    /// the remaining slots form the page capacity. At most 3 rings are used.
    /// </summary>
    public sealed class WheelLayout
    {
        public const int MaxRings = 3;
        public const float TileRadiusFactor = 0.59f;
        public const float HoverTileRadiusFactor = 0.66f;
        public const float HoverIconScale = 1.06f;
        /// <summary>Side of the icon bitmap drawn inside a tile, relative to IconPx. Chosen so even a square
        /// icon with opaque corners stays inside the round tile (2 * TileRadiusFactor / sqrt(2) = 0.834).</summary>
        public const float IconTileScale = 0.76f;
        public const float LabelFontDip = 10.5f;
        public const float LabelGapDip = 2f;
        public const float LabelHeightDip = 17f;
        public const float SpritePaddingDip = 2f;
        public const float TopReserveDip = 58f;
        public const float BottomReserveDip = 90f;
        public const float HitPaddingDip = 4f;

        public const int SpacePinCap = 6;
        public const int SpaceWindowCap = 18;
        private static readonly int[] RingCaps = { 8, 16, 24 };
        private static readonly double[][] RadiiFractions =
        {
            new double[] { 0.40 },
            new double[] { 0.32, 0.70 },
            new double[] { 0.28, 0.53, 0.78 }
        };
        // Smaller than the first version: the wheel should feel like a compact cluster of items
        // spreading out from the desktop icon, not a handful of oversized logos.
        private static readonly int[] IconDip = { 56, 47, 40 };

        // Snapshot of the view settings, refreshed by WheelForm when the user changes them. Keeping
        // this in memory avoids opening the registry for every item on every paint frame.
        public static int IconShape;
        public static int LabelMode;
        /// <summary>True only when names should be baked under every icon (mode: always show).</summary>
        public static bool ShowLabels;
        public static float WheelSizeFactor;
        public static float RingSpacingFactor;
        public static float InnerSpacingFactor;

        static WheelLayout() { ReloadVisualSettings(); }

        public static void ReloadVisualSettings()
        {
            IconShape = AppSettings.GetWheelIconShape();
            LabelMode = AppSettings.GetWheelLabelMode();
            ShowLabels = LabelMode == 0;
            WheelSizeFactor = AppSettings.GetWheelSizePercent() / 100f;
            RingSpacingFactor = AppSettings.GetWheelRingSpacingPercent() / 100f;
            InnerSpacingFactor = AppSettings.GetWheelInnerSpacingPercent() / 100f;
        }

        private struct Slot
        {
            public float X;
            public float Y;
            public int Ring;
            public int SlotIndex;
        }

        public Rectangle Bounds;
        public float DpiScale;
        public float CenterX;
        public float CenterY;
        public float Rmax;
        public int IconPx;
        public int RingCount;
        public float HubRadius;
        public int PageIndex;
        public int PageCount;
        public int TotalCount;
        public bool IsSpace;
        public readonly List<PlacedItem> Items = new List<PlacedItem>();

        public static int GetRingCount(int itemCount)
        {
            if (itemCount <= 0) return 0;
            for (int k = 1; k <= MaxRings; k++)
            {
                int sum = 0;
                for (int r = 0; r < k; r++) sum += RingCaps[r];
                if (itemCount <= sum) return k;
            }
            return MaxRings;
        }

        public static int[] GetRingCaps(int ringCount)
        {
            if (ringCount < 0) ringCount = 0;
            if (ringCount > MaxRings) ringCount = MaxRings;
            int[] caps = new int[ringCount];
            for (int i = 0; i < ringCount; i++) caps[i] = RingCaps[i];
            return caps;
        }

        public static int GetIconPx(int ringCount, float dpiScale)
        {
            if (ringCount <= 0) return 0;
            if (ringCount > MaxRings) ringCount = MaxRings;
            int px = (int)Math.Round(IconDip[ringCount - 1] * dpiScale * WheelSizeFactor);
            return px < 20 ? 20 : px;
        }

        public static double[] GetRadiiFractions(int ringCount)
        {
            if (ringCount < 1) ringCount = 1;
            if (ringCount > MaxRings) ringCount = MaxRings;
            double[] source = RadiiFractions[ringCount - 1];
            double[] result = new double[source.Length];
            double inner = source[0] * InnerSpacingFactor;
            result[0] = inner;
            for (int i = 1; i < source.Length; i++)
                result[i] = inner + (source[i] - source[0]) * RingSpacingFactor;
            return result;
        }

        /// <summary>Tile outline selected in View settings. Caller disposes it.</summary>
        public static GraphicsPath CreateTilePath(RectangleF rect)
        {
            GraphicsPath path = new GraphicsPath();
            if (IconShape == 2)
            {
                path.AddRectangle(rect);
                return path;
            }
            if (IconShape == 3)
            {
                path.AddPolygon(new PointF[]
                {
                    new PointF(rect.Left + rect.Width * 0.5f, rect.Top),
                    new PointF(rect.Right, rect.Top + rect.Height * 0.5f),
                    new PointF(rect.Left + rect.Width * 0.5f, rect.Bottom),
                    new PointF(rect.Left, rect.Top + rect.Height * 0.5f)
                });
                path.CloseFigure();
                return path;
            }
            if (IconShape == 0)
            {
                path.AddEllipse(rect);
                return path;
            }
            // Rounded square, with a radius proportional to the tile so it scales at every DPI.
            float radius = Math.Min(rect.Width, rect.Height) * 0.24f;
            float d = radius * 2f;
            float x = rect.Left, y = rect.Top, r = rect.Right, b = rect.Bottom;
            path.AddArc(x, y, d, d, 180f, 90f);
            path.AddArc(r - d, y, d, d, 270f, 90f);
            path.AddArc(r - d, b - d, d, d, 0f, 90f);
            path.AddArc(x, b - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        // ----- shared item footprint metrics (used by layout, icon sprites and hover painting) -----

        public static float TileRadius(int iconPx)
        {
            return iconPx * TileRadiusFactor;
        }

        public static float LabelFontPx(float dpiScale)
        {
            float px = LabelFontDip * dpiScale;
            return px < 9f ? 9f : px;
        }

        public static float LabelGap(float dpiScale)
        {
            return LabelGapDip * dpiScale;
        }

        public static float LabelHeight(float dpiScale)
        {
            return LabelHeightDip * dpiScale;
        }

        public static float LabelMaxWidth(int iconPx, float dpiScale)
        {
            float w = iconPx * 2.0f;
            float min = 72f * dpiScale;
            return w < min ? min : w;
        }

        public static float SpritePadding(float dpiScale)
        {
            return SpritePaddingDip * dpiScale;
        }

        public static void GetSpriteSize(int iconPx, float dpiScale, out int width, out int height)
        {
            float tileR = TileRadius(iconPx);
            float pad = SpritePadding(dpiScale);
            float w = Math.Max(tileR * 2f, LabelMaxWidth(iconPx, dpiScale)) + pad * 2f;
            float h = tileR * 2f + LabelGap(dpiScale) + LabelHeight(dpiScale) + pad * 2f;
            width = Math.Max(1, (int)Math.Ceiling(w));
            height = Math.Max(1, (int)Math.Ceiling(h));
        }

        /// <summary>Distance from the sprite's top edge to the tile center.</summary>
        public static float SpriteTileOffsetY(int iconPx, float dpiScale)
        {
            return SpritePadding(dpiScale) + TileRadius(iconPx);
        }

        public const float CloseBadgeRadiusDip = 10f;

        /// <summary>
        /// Small round "x" close badge at the top-left of a wheel-space window icon. Its centre sits
        /// at about 0.78 tile radii towards the top-left, which stays inside the item's hit rect.
        /// </summary>
        public static RectangleF GetCloseBadgeRect(float itemX, float itemY, int iconPx, float dpiScale)
        {
            float tileR = TileRadius(iconPx);
            float scale = dpiScale <= 0f ? 1f : dpiScale;
            float r = CloseBadgeRadiusDip * scale;
            float cx = itemX - tileR * 0.78f;
            float cy = itemY - tileR * 0.78f;
            return new RectangleF(cx - r, cy - r, r * 2f, r * 2f);
        }

        public static RectangleF GetItemFootprint(float x, float y, int iconPx, float dpiScale)
        {
            float tileR = TileRadius(iconPx);
            float halfW = Math.Max(tileR, LabelMaxWidth(iconPx, dpiScale) * 0.5f);
            float top = y - tileR;
            float bottom = y + tileR + LabelGap(dpiScale) + LabelHeight(dpiScale);
            return new RectangleF(x - halfW, top, halfW * 2f, bottom - top);
        }

        // ----- visible slot computation -----

        private static float ComputeRmax(int width, int height)
        {
            int minDim = Math.Min(width, height);
            if (minDim < 2) minDim = 2;
            return minDim * 0.44f;
        }

        private static List<Slot>[] BuildVisibleSlots(float width, float height, float dpiScale, float centerX, float centerY, int ringCount, int iconPx)
        {
            if (ringCount < 1) ringCount = 1;
            if (ringCount > MaxRings) ringCount = MaxRings;
            float rmax = ComputeRmax((int)Math.Floor(width), (int)Math.Floor(height));
            double[] fracs = GetRadiiFractions(ringCount);
            float top = TopReserveDip * dpiScale;
            float bottom = height - BottomReserveDip * dpiScale;
            List<Slot>[] result = new List<Slot>[ringCount];
            for (int r = 0; r < ringCount; r++)
            {
                List<Slot> visible = new List<Slot>();
                int cap = RingCaps[r];
                double radius = rmax * fracs[r];
                for (int i = 0; i < cap; i++)
                {
                    double angle = (-90.0 + 360.0 * i / cap) * Math.PI / 180.0;
                    float x = centerX + (float)(Math.Cos(angle) * radius);
                    float y = centerY + (float)(Math.Sin(angle) * radius);
                    RectangleF fp = GetItemFootprint(x, y, iconPx, dpiScale);
                    if (fp.Left < 0f || fp.Right > width) continue;
                    if (fp.Top < top || fp.Bottom > bottom) continue;
                    Slot s = new Slot();
                    s.X = x;
                    s.Y = y;
                    s.Ring = r;
                    s.SlotIndex = i;
                    visible.Add(s);
                }
                result[r] = visible;
            }
            return result;
        }

        public static int GetVisibleCapacity(int width, int height, float dpiScale, float centerX, float centerY, int ringCount)
        {
            if (width <= 0 || height <= 0 || ringCount <= 0) return 0;
            if (ringCount > MaxRings) ringCount = MaxRings;
            int iconPx = GetIconPx(ringCount, dpiScale);
            if (iconPx <= 0) return 0;
            List<Slot>[] rings = BuildVisibleSlots(width, height, dpiScale, centerX, centerY, ringCount, iconPx);
            int sum = 0;
            for (int r = 0; r < rings.Length; r++) sum += rings[r].Count;
            return sum;
        }

        /// <summary>Items per page at the given wheel center: all visible slots of the three rings.</summary>
        public static int ComputePageCapacity(int width, int height, float dpiScale, float centerX, float centerY)
        {
            return GetVisibleCapacity(width, height, dpiScale, centerX, centerY, MaxRings);
        }

        /// <summary>Smallest ring count (1..3) whose visible slots can hold itemCount; forced to 3 if it cannot fit.</summary>
        public static int GetRingCountForCount(int width, int height, float dpiScale, float centerX, float centerY, int itemCount)
        {
            if (itemCount <= 0) return 0;
            for (int k = 1; k <= MaxRings; k++)
            {
                if (GetVisibleCapacity(width, height, dpiScale, centerX, centerY, k) >= itemCount) return k;
            }
            return MaxRings;
        }

        /// <summary>Splits itemCount across rings in proportion to each ring's visible slot count (largest remainder).</summary>
        public static int[] Allocate(int itemCount, int[] ringCaps)
        {
            int n = ringCaps == null ? 0 : ringCaps.Length;
            int[] alloc = new int[n];
            if (n == 0 || itemCount <= 0) return alloc;
            int total = 0;
            int usable = 0;
            for (int i = 0; i < n; i++)
            {
                if (ringCaps[i] < 0) ringCaps[i] = 0;
                total += ringCaps[i];
                if (ringCaps[i] > 0) usable++;
            }
            if (total <= 0) return alloc;
            if (itemCount > total) itemCount = total;

            double[] rem = new double[n];
            int assigned = 0;
            for (int i = 0; i < n; i++)
            {
                double exact = (double)itemCount * ringCaps[i] / total;
                alloc[i] = (int)Math.Floor(exact);
                rem[i] = exact - alloc[i];
                assigned += alloc[i];
            }
            while (assigned < itemCount)
            {
                int best = -1;
                for (int i = 0; i < n; i++)
                {
                    if (ringCaps[i] <= 0 || alloc[i] >= ringCaps[i]) continue;
                    if (best < 0 || rem[i] > rem[best]) best = i;
                }
                if (best < 0) break;
                alloc[best]++;
                rem[best] -= 1.0;
                assigned++;
            }
            // Every ring that has visible slots gets at least one item when there are enough items.
            if (itemCount >= usable)
            {
                for (int i = 0; i < n; i++)
                {
                    if (ringCaps[i] <= 0 || alloc[i] > 0) continue;
                    int donor = -1;
                    for (int j = 0; j < n; j++)
                    {
                        if (alloc[j] > 1 && (donor < 0 || alloc[j] > alloc[donor])) donor = j;
                    }
                    if (donor < 0) break;
                    alloc[donor]--;
                    alloc[i] = 1;
                }
            }
            return alloc;
        }

        public static WheelLayout Build(Rectangle bounds, float dpiScale, float centerX, float centerY, int itemCount, int pageIndex, int pageCount, int totalCount)
        {
            WheelLayout layout = new WheelLayout();
            layout.Bounds = bounds;
            layout.DpiScale = dpiScale;
            layout.CenterX = centerX;
            layout.CenterY = centerY;
            layout.PageIndex = pageIndex;
            layout.PageCount = pageCount;
            layout.TotalCount = totalCount;
            if (itemCount <= 0 || bounds.Width <= 0 || bounds.Height <= 0)
            {
                layout.RingCount = 0;
                layout.IconPx = 0;
                layout.Rmax = 0f;
                layout.HubRadius = 0f;
                return layout;
            }

            if (dpiScale <= 0f) dpiScale = 1f;
            int ringCount = GetRingCountForCount(bounds.Width, bounds.Height, dpiScale, centerX, centerY, itemCount);
            int iconPx = GetIconPx(ringCount, dpiScale);
            List<Slot>[] slots = BuildVisibleSlots(bounds.Width, bounds.Height, dpiScale, centerX, centerY, ringCount, iconPx);
            int[] caps = new int[ringCount];
            int capSum = 0;
            for (int r = 0; r < ringCount; r++) { caps[r] = slots[r].Count; capSum += caps[r]; }
            if (itemCount > capSum) itemCount = capSum;

            int[] alloc = Allocate(itemCount, caps);
            layout.RingCount = ringCount;
            layout.IconPx = iconPx;
            layout.Rmax = ComputeRmax(bounds.Width, bounds.Height);

            double[] fracs = GetRadiiFractions(ringCount);
            float innerR = (float)(layout.Rmax * fracs[0]);
            float tileR = TileRadius(iconPx);
            float hub = innerR - tileR - 14f * dpiScale;
            float minHub = 34f * dpiScale;
            float maxHub = 96f * dpiScale;
            if (hub < minHub) hub = minHub;
            if (hub > maxHub) hub = maxHub;
            if (hub > innerR * 0.92f) hub = innerR * 0.92f;
            // Keep the hub on screen when the folder icon sits at an edge or corner.
            float edge = Math.Min(Math.Min(centerX, bounds.Width - centerX), Math.Min(centerY, bounds.Height - centerY));
            float maxByEdge = edge - 6f * dpiScale;
            if (maxByEdge < 0f) maxByEdge = 0f;
            if (hub > maxByEdge) hub = maxByEdge;
            layout.HubRadius = hub;

            int itemIndex = 0;
            for (int r = 0; r < ringCount; r++)
            {
                List<Slot> ringSlots = slots[r];
                int c = ringSlots.Count;
                int k = alloc[r];
                if (c <= 0 || k <= 0) continue;
                for (int j = 0; j < k; j++)
                {
                    int pos = SlotPositionFor(j, k, c);
                    if (pos >= c) pos = c - 1;
                    Slot s = ringSlots[pos];
                    PlacedItem pi = new PlacedItem();
                    pi.X = s.X;
                    pi.Y = s.Y;
                    pi.Ring = r;
                    pi.RingIndex = j;
                    pi.ItemIndex = itemIndex++;
                    layout.Items.Add(pi);
                }
            }
            return layout;
        }

        /// <summary>
        /// Maps the j-th of k items on a ring with c visible slots to a slot index.
        /// The generic midpoint formula leaves the left slot of an eight-slot ring empty for
        /// five items (0/2/4/5/7). Five items instead take the four cardinal points plus the
        /// top-left slot (0/2/4/6/7), so directional items such as next/previous stay on the
        /// left/right axis and play/pause sits at the bottom.
        /// </summary>
        private static int SlotPositionFor(int j, int k, int c)
        {
            if (k >= c) return j;
            if (k == 5 && c == 8)
            {
                switch (j)
                {
                    case 0: return 0;
                    case 1: return 2;
                    case 2: return 4;
                    case 3: return 6;
                    default: return 7;
                }
            }
            return (int)Math.Floor((j + 0.5) * c / k);
        }

        /// <summary>Icon size used by the wheel space (two rings: pinned favourites inside, open windows outside).</summary>
        public static int SpaceIconPx(float dpiScale)
        {
            return GetIconPx(2, dpiScale);
        }

        /// <summary>
        /// Radius of a wheel-space ring, in pixels. The inner ring holds at most six pins, 60° apart,
        /// so the chord between neighbouring slots equals the ring radius. Sizing that radius to the
        /// widest item footprint (tile or label) makes six items just fit around it without touching.
        /// The window ring uses the same rule with its own 20° slot spacing: its chord is
        /// 2 * r * sin(10°), so r1 = r0 / (2 * sin(π / 18)) ≈ 2.88 * r0. That keeps the 18 window
        /// slots from touching each other and leaves the outer ring well clear of the inner ring.
        /// </summary>
        public static float GetSpaceRadius(int ring, float dpiScale, int iconPx)
        {
            float inner = Math.Max(TileRadius(iconPx) * 2f, LabelMaxWidth(iconPx, dpiScale)) * InnerSpacingFactor;
            if (ring <= 0) return inner;
            return inner * RingSpacingFactor / (2f * (float)Math.Sin(Math.PI / SpaceWindowCap));
        }

        /// <summary>True when the whole footprint (tile + label) is inside the screen and clear of the title/hint bars.</summary>
        private static bool IsFootprintVisible(RectangleF fp, float width, float height, float dpiScale)
        {
            if (fp.Left < 0f || fp.Right > width) return false;
            float top = TopReserveDip * dpiScale;
            float bottom = height - BottomReserveDip * dpiScale;
            if (fp.Top < top || fp.Bottom > bottom) return false;
            return true;
        }

        /// <summary>
        /// Layout for the desktop "wheel space" centred on the mouse press point.
        /// Ring 0 shows the pinned folders/apps (at most 6, not paged) that are visible around the
        /// centre; ring 1 shows open windows (at most 18 per page) placed in the visible candidate
        /// slots. Paging (pageIndex) only changes ring 1. Item indices: pins 0..pinCount-1, then
        /// windows pinCount + pageIndex * windowSlots .. in the full space page.
        /// </summary>
        public static WheelLayout BuildSpace(Rectangle bounds, float dpiScale, float centerX, float centerY, int pinCount, int windowCount, int pageIndex)
        {
            return BuildSpace(bounds, dpiScale, centerX, centerY, pinCount, windowCount, pageIndex, 0);
        }

        /// <summary>Builds a wheel-space page. Resident plugins always occupy the first outer-ring slots and never page.</summary>
        public static WheelLayout BuildSpace(Rectangle bounds, float dpiScale, float centerX, float centerY, int pinCount, int windowCount, int pageIndex, int residentCount)
        {
            WheelLayout layout = new WheelLayout();
            layout.IsSpace = true;
            layout.Bounds = bounds;
            layout.DpiScale = dpiScale <= 0f ? 1f : dpiScale;
            layout.CenterX = centerX;
            layout.CenterY = centerY;
            if (pinCount < 0) pinCount = 0;
            if (pinCount > SpacePinCap) pinCount = SpacePinCap;
            if (windowCount < 0) windowCount = 0;
            // SpaceWindowCap is the number of slots on the window ring; windows beyond it page.
            if (windowCount > 48) windowCount = 48;
            if (residentCount < 0) residentCount = 0;
            if (residentCount > SpaceWindowCap) residentCount = SpaceWindowCap;
            layout.TotalCount = pinCount + residentCount + windowCount;
            layout.PageIndex = 0;
            layout.PageCount = 1;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                layout.RingCount = 0;
                layout.IconPx = 0;
                layout.Rmax = 0f;
                layout.HubRadius = 0f;
                return layout;
            }
            float dpi = layout.DpiScale;
            float w = bounds.Width;
            float h = bounds.Height;
            float rmax = ComputeRmax(bounds.Width, bounds.Height);
            int iconPx = SpaceIconPx(dpi);
            float r0 = GetSpaceRadius(0, dpi, iconPx);
            float r1 = GetSpaceRadius(1, dpi, iconPx);
            layout.Rmax = rmax;
            layout.IconPx = iconPx;

            // Ring 0 slots (pins). When the whole pin ring fits on screen the pins are spread
            // evenly around it. Near a screen edge/corner where some of those positions fall
            // outside, fall back to the six fixed slots and only show the pins that fit there
            // (the first ones in pin order), so a corner still shows a usable partial ring.
            List<Slot> pinSlots = new List<Slot>();
            if (pinCount > 0)
            {
                List<Slot> evenSlots = new List<Slot>();
                for (int i = 0; i < pinCount; i++)
                {
                    double angle = (-90.0 + 360.0 * i / pinCount) * Math.PI / 180.0;
                    float x = centerX + (float)(Math.Cos(angle) * r0);
                    float y = centerY + (float)(Math.Sin(angle) * r0);
                    if (!IsFootprintVisible(GetItemFootprint(x, y, iconPx, dpi), w, h, dpi)) continue;
                    Slot slot = new Slot();
                    slot.X = x;
                    slot.Y = y;
                    slot.Ring = 0;
                    slot.SlotIndex = i;
                    evenSlots.Add(slot);
                }
                if (evenSlots.Count == pinCount)
                {
                    pinSlots = evenSlots;
                }
                else
                {
                    List<Slot> fixedVisible = new List<Slot>();
                    for (int i = 0; i < SpacePinCap; i++)
                    {
                        double angle = (-90.0 + 360.0 * i / SpacePinCap) * Math.PI / 180.0;
                        float x = centerX + (float)(Math.Cos(angle) * r0);
                        float y = centerY + (float)(Math.Sin(angle) * r0);
                        if (!IsFootprintVisible(GetItemFootprint(x, y, iconPx, dpi), w, h, dpi)) continue;
                        Slot slot = new Slot();
                        slot.X = x;
                        slot.Y = y;
                        slot.Ring = 0;
                        slot.SlotIndex = fixedVisible.Count;
                        fixedVisible.Add(slot);
                    }
                    int show = Math.Min(pinCount, fixedVisible.Count);
                    for (int i = 0; i < show; i++)
                    {
                        Slot slot = fixedVisible[i];
                        slot.SlotIndex = i;
                        pinSlots.Add(slot);
                    }
                }
            }

            // Ring 1 candidate slots (open windows): 18 evenly spaced slots, filtered for visibility;
            // only these visible slots take part in paging.
            List<Slot> windowSlots = new List<Slot>();
            if (windowCount > 0 || residentCount > 0)
            {
                for (int i = 0; i < SpaceWindowCap; i++)
                {
                    double angle = (-90.0 + 360.0 * i / SpaceWindowCap) * Math.PI / 180.0;
                    float x = centerX + (float)(Math.Cos(angle) * r1);
                    float y = centerY + (float)(Math.Sin(angle) * r1);
                    if (!IsFootprintVisible(GetItemFootprint(x, y, iconPx, dpi), w, h, dpi)) continue;
                    Slot slot = new Slot();
                    slot.X = x;
                    slot.Y = y;
                    slot.Ring = 1;
                    slot.SlotIndex = i;
                    windowSlots.Add(slot);
                }
            }
            int residentShown = Math.Min(residentCount, windowSlots.Count);
            int perPage = windowSlots.Count - residentShown;
            int pageCount = 1;
            if (windowCount > 0)
            {
                if (perPage <= 0) perPage = 0;
                else pageCount = (windowCount + perPage - 1) / perPage;
                if (pageCount < 1) pageCount = 1;
            }
            if (pageIndex < 0) pageIndex = 0;
            if (pageIndex >= pageCount) pageIndex = pageCount - 1;
            layout.PageIndex = pageIndex;
            layout.PageCount = pageCount;
            bool hasOuterRing = residentCount > 0 || windowCount > 0;
            layout.RingCount = hasOuterRing ? 2 : (pinCount > 0 ? 1 : 0);
            if (pinCount + residentCount + windowCount == 0)
            {
                layout.RingCount = 0;
                layout.HubRadius = 0f;
                return layout;
            }

            int idx = 0;
            for (int i = 0; i < pinSlots.Count; i++)
            {
                Slot slot = pinSlots[i];
                PlacedItem pi = new PlacedItem();
                pi.X = slot.X;
                pi.Y = slot.Y;
                pi.Ring = 0;
                pi.RingIndex = slot.SlotIndex;
                pi.ItemIndex = slot.SlotIndex >= 0 && slot.SlotIndex < pinCount ? slot.SlotIndex : idx;
                layout.Items.Add(pi);
                idx++;
            }
            for (int i = 0; i < residentShown; i++)
            {
                Slot slot = windowSlots[i];
                PlacedItem pi = new PlacedItem();
                pi.X = slot.X;
                pi.Y = slot.Y;
                pi.Ring = 1;
                pi.RingIndex = slot.SlotIndex;
                pi.ItemIndex = pinCount + i;
                layout.Items.Add(pi);
            }
            if (windowCount > 0 && perPage > 0)
            {
                int startIndex = pageIndex * perPage;
                int count = windowCount - startIndex;
                if (count > perPage) count = perPage;
                for (int i = 0; i < count && residentShown + i < windowSlots.Count; i++)
                {
                    Slot slot = windowSlots[residentShown + i];
                    PlacedItem pi = new PlacedItem();
                    pi.X = slot.X;
                    pi.Y = slot.Y;
                    pi.Ring = 1;
                    pi.RingIndex = slot.SlotIndex;
                    pi.ItemIndex = pinCount + residentCount + startIndex + i;
                    layout.Items.Add(pi);
                }
            }

            float innerR = (pinCount > 0 || residentCount > 0) ? r0 : r1;
            float tileR = TileRadius(iconPx);
            float hub = innerR - tileR - 14f * dpi;
            float minHub = 30f * dpi;
            float maxHub = 96f * dpi;
            if (hub < minHub) hub = minHub;
            if (hub > maxHub) hub = maxHub;
            if (hub > innerR * 0.92f) hub = innerR * 0.92f;
            float edge = Math.Min(Math.Min(centerX, w - centerX), Math.Min(centerY, h - centerY));
            float maxByEdge = edge - 6f * dpi;
            if (maxByEdge < 0f) maxByEdge = 0f;
            if (hub > maxByEdge) hub = maxByEdge;
            layout.HubRadius = hub;
            return layout;
        }

        public float TileRadiusPx { get { return TileRadius(IconPx); } }

        public float HitRadius
        {
            get { return TileRadius(IconPx) + 10f * DpiScale; }
        }

        public float OuterEdgeRadius
        {
            get
            {
                if (RingCount <= 0) return 0f;
                return RingRadius(RingCount - 1) + TileRadius(IconPx);
            }
        }

        /// <summary>Radius in pixels of the given ring of this layout (0 when the ring does not exist).</summary>
        public float RingRadius(int ring)
        {
            if (ring < 0 || ring >= RingCount) return 0f;
            if (IsSpace) return GetSpaceRadius(ring, DpiScale, IconPx);
            double[] fracs = GetRadiiFractions(RingCount);
            return (float)(Rmax * fracs[ring]);
        }

        public RectangleF GetItemHitRect(PlacedItem item)
        {
            RectangleF fp = GetItemFootprint(item.X, item.Y, IconPx, DpiScale);
            float pad = HitPaddingDip * DpiScale;
            return new RectangleF(fp.X - pad, fp.Y - pad, fp.Width + pad * 2f, fp.Height + pad * 2f);
        }

        /// <summary>Returns the index in Items of the slot under the point, or -1.</summary>
        public int HitTest(float x, float y)
        {
            int best = -1;
            float bestDist = float.MaxValue;
            for (int i = 0; i < Items.Count; i++)
            {
                PlacedItem it = Items[i];
                RectangleF hit = GetItemHitRect(it);
                if (x < hit.Left || x > hit.Right || y < hit.Top || y > hit.Bottom) continue;
                float dx = x - it.X;
                float dy = y - it.Y;
                float d = dx * dx + dy * dy;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best;
        }
    }
}
