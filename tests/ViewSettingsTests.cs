using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Windows.Forms;
using DesktopTurntable;

internal static class ViewSettingsTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("  PASS " + name); }
        else { _failed++; Console.WriteLine("  FAIL " + name); }
    }

    private static bool Near(double a, double b)
    {
        return Math.Abs(a - b) < 0.001;
    }

    private static object Field(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
        return field.GetValue(target);
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (field == null) throw new MissingFieldException(target.GetType().FullName, name);
        field.SetValue(target, value);
    }

    private static void Invoke(object target, string name, params object[] args)
    {
        Type type = target.GetType();
        while (type != null)
        {
            MethodInfo method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
            if (method != null) { method.Invoke(target, args); return; }
            type = type.BaseType;
        }
        throw new MissingMethodException(target.GetType().FullName, name);
    }

    private static void SetSliderValue(SliderRow slider, int value)
    {
        Invoke(slider, "ChangeValue", value, true);
    }

    private static void ClickChoice(ChoiceCard card, int optionValue)
    {
        PillButton[] buttons = (PillButton[])Field(card, "_buttons");
        for (int i = 0; i < card.OptionValues.Length; i++)
        {
            if (card.OptionValues[i] != optionValue) continue;
            Invoke(buttons[i], "OnClick", EventArgs.Empty);
            return;
        }
        throw new InvalidOperationException("Choice option not found: " + optionValue);
    }

    private static int CountLabelPixels(Bitmap sprite, int iconPx, float dpi)
    {
        float tileR = WheelLayout.TileRadius(iconPx);
        float labelTop = WheelLayout.SpriteTileOffsetY(iconPx, dpi) + tileR + WheelLayout.LabelGap(dpi);
        int y0 = (int)Math.Ceiling(labelTop);
        int y1 = (int)Math.Ceiling(labelTop + WheelLayout.LabelHeight(dpi));
        if (y0 < 0) y0 = 0;
        if (y1 > sprite.Height) y1 = sprite.Height;
        int count = 0;
        for (int y = y0; y < y1; y++)
            for (int x = 0; x < sprite.Width; x++)
                if (sprite.GetPixel(x, y).A != 0) count++;
        return count;
    }

    private static bool CornerIsFilled(Bitmap sprite, int iconPx, float dpi)
    {
        float tileR = WheelLayout.TileRadius(iconPx);
        float cx = sprite.Width * 0.5f;
        float cy = WheelLayout.SpriteTileOffsetY(iconPx, dpi);
        int x = (int)Math.Ceiling(cx - tileR) + 2;
        int y = (int)Math.Ceiling(cy - tileR) + 2;
        return sprite.GetPixel(x, y).A != 0;
    }

    private static int Main()
    {
        Console.WriteLine("ViewSettingsTests");

        bool oldBlurEnabled = AppSettings.IsBackdropBlurEnabled();
        int oldBlur = AppSettings.GetBackdropBlur();
        int oldShape = AppSettings.GetWheelIconShape();
        int oldLabelMode = AppSettings.GetWheelLabelMode();
        int oldSize = AppSettings.GetWheelSizePercent();
        int oldRingSpacing = AppSettings.GetWheelRingSpacingPercent();
        int oldInnerSpacing = AppSettings.GetWheelInnerSpacingPercent();

        try
        {
            // ---- persistence, bounds and defaults ----
            AppSettings.SetWheelIconShape(3);
            Check(AppSettings.GetWheelIconShape() == 3, "diamond is persisted as icon shape 3");
            AppSettings.SetWheelIconShape(99);
            Check(AppSettings.GetWheelIconShape() == 0, "unsupported icon shape falls back to the circular default");
            AppSettings.SetWheelLabelMode(1);
            Check(AppSettings.GetWheelLabelMode() == 1 && AppSettings.IsWheelLabelVisible(), "hover-only label mode persists and keeps the legacy visible flag true");
            AppSettings.SetWheelLabelMode(2);
            Check(AppSettings.GetWheelLabelMode() == 2 && !AppSettings.IsWheelLabelVisible(), "icons-only mode persists and is reflected by the legacy visible flag");
            AppSettings.SetWheelLabelVisible(true);
            Check(AppSettings.GetWheelLabelMode() == 0, "legacy show-labels=true restores always-show mode");
            AppSettings.SetWheelLabelVisible(false);
            Check(AppSettings.GetWheelLabelMode() == 2, "legacy show-labels=false maps to icons-only mode");
            AppSettings.SetWheelLabelMode(17);
            Check(AppSettings.GetWheelLabelMode() == 0, "unsupported label mode falls back to always-show");

            AppSettings.SetBackdropBlurEnabled(true);
            Check(AppSettings.IsBackdropBlurEnabled(), "background blur switch persists");
            AppSettings.SetBackdropBlur(18);
            Check(AppSettings.GetBackdropBlur() == 18, "blur strength persists");
            AppSettings.SetBackdropBlur(0);
            Check(AppSettings.GetBackdropBlur() == 1, "blur strength clamps low to 1px");
            AppSettings.SetBackdropBlur(999);
            Check(AppSettings.GetBackdropBlur() == 24, "blur strength clamps high to 24px");
            AppSettings.SetBackdropBlurEnabled(false);
            Check(!AppSettings.IsBackdropBlurEnabled(), "background blur can be switched off independently of its strength");

            AppSettings.SetWheelSizePercent(84);
            Check(AppSettings.GetWheelSizePercent() == 84, "icon size percent persists");
            AppSettings.SetWheelSizePercent(1);
            Check(AppSettings.GetWheelSizePercent() == 70, "icon size clamps low to 70%");
            AppSettings.SetWheelSizePercent(999);
            Check(AppSettings.GetWheelSizePercent() == 130, "icon size clamps high to 130%");
            AppSettings.SetWheelRingSpacingPercent(117);
            Check(AppSettings.GetWheelRingSpacingPercent() == 117, "ring spacing percent persists");
            AppSettings.SetWheelRingSpacingPercent(1);
            Check(AppSettings.GetWheelRingSpacingPercent() == 70, "ring spacing clamps low to 70%");
            AppSettings.SetWheelRingSpacingPercent(999);
            Check(AppSettings.GetWheelRingSpacingPercent() == 130, "ring spacing clamps high to 130%");
            AppSettings.SetWheelInnerSpacingPercent(143);
            Check(AppSettings.GetWheelInnerSpacingPercent() == 143, "inner radius percent persists");
            AppSettings.SetWheelInnerSpacingPercent(1);
            Check(AppSettings.GetWheelInnerSpacingPercent() == 60, "inner radius clamps low to 60%");
            AppSettings.SetWheelInnerSpacingPercent(999);
            Check(AppSettings.GetWheelInnerSpacingPercent() == 180, "inner radius clamps high to 180%");

            // ---- layout snapshot and geometry actually follow the settings ----
            AppSettings.SetWheelIconShape(3);
            AppSettings.SetWheelLabelMode(1);
            AppSettings.SetWheelSizePercent(80);
            AppSettings.SetWheelRingSpacingPercent(110);
            AppSettings.SetWheelInnerSpacingPercent(120);
            WheelLayout.ReloadVisualSettings();
            Check(WheelLayout.IconShape == 3, "layout reload picks up the diamond tile shape");
            Check(WheelLayout.LabelMode == 1 && !WheelLayout.ShowLabels, "layout reload distinguishes hover-only labels from baked always-visible labels");
            Check(Near(WheelLayout.WheelSizeFactor, 0.80) && Near(WheelLayout.RingSpacingFactor, 1.10) && Near(WheelLayout.InnerSpacingFactor, 1.20),
                "layout reload picks up all three geometry factors");
            Check(WheelLayout.GetIconPx(1, 1f) == (int)Math.Round(56.0 * 0.80), "icon strength percentage scales the ring-1 icon diameter");
            double[] fractions = WheelLayout.GetRadiiFractions(2);
            Check(fractions.Length == 2 && Near(fractions[0], 0.32 * 1.20),
                "inner radius percentage scales the innermost ring radius");
            Check(Near(fractions[1], 0.32 * 1.20 + (0.70 - 0.32) * 1.10),
                "ring spacing percentage scales only the distance between rings");

            AppSettings.SetWheelSizePercent(100);
            AppSettings.SetWheelRingSpacingPercent(100);
            AppSettings.SetWheelInnerSpacingPercent(100);
            WheelLayout.ReloadVisualSettings();
            WheelLayout baseline = WheelLayout.Build(new Rectangle(0, 0, 1920, 1080), 1f, 960f, 540f, 16, 0, 1, 16);
            float baselineInner = baseline.RingRadius(0);
            float baselineOuter = baseline.RingRadius(1);
            AppSettings.SetWheelRingSpacingPercent(110);
            AppSettings.SetWheelInnerSpacingPercent(120);
            WheelLayout.ReloadVisualSettings();
            WheelLayout tuned = WheelLayout.Build(new Rectangle(0, 0, 1920, 1080), 1f, 960f, 540f, 16, 0, 1, 16);
            Check(baseline.RingCount == 2 && tuned.RingCount == 2, "16 items occupy two rings before and after tuning");
            Check(tuned.RingRadius(0) > baselineInner && tuned.RingRadius(1) > baselineOuter,
                "tuned geometry moves the inner and outer rings outward");
            Check(Near(tuned.RingRadius(0), tuned.Rmax * 0.32 * 1.20) && Near(tuned.RingRadius(1), tuned.Rmax * (0.32 * 1.20 + (0.70 - 0.32) * 1.10)),
                "computed wheel ring radii match the tuned fractions");

            // ---- each outline is a different shape, with circle as the default ----
            RectangleF tile = new RectangleF(10f, 10f, 56f, 56f);
            AppSettings.SetWheelIconShape(0);
            WheelLayout.ReloadVisualSettings();
            using (GraphicsPath circle = WheelLayout.CreateTilePath(tile))
            {
                Check(circle.IsVisible(38f, 38f) && !circle.IsVisible(11f, 11f) && !circle.IsVisible(11f, 20f), "default outline is a true ellipse/circle");
            }
            AppSettings.SetWheelIconShape(1);
            WheelLayout.ReloadVisualSettings();
            using (GraphicsPath rounded = WheelLayout.CreateTilePath(tile))
            {
                Check(rounded.IsVisible(38f, 38f) && rounded.IsVisible(11f, 20f) && !rounded.IsVisible(11f, 11f), "rounded-square outline rounds its corners");
            }
            AppSettings.SetWheelIconShape(2);
            WheelLayout.ReloadVisualSettings();
            using (GraphicsPath square = WheelLayout.CreateTilePath(tile))
            {
                Check(square.IsVisible(38f, 38f) && square.IsVisible(11f, 11f) && square.IsVisible(11f, 20f), "square outline fills its corners");
            }
            AppSettings.SetWheelIconShape(3);
            WheelLayout.ReloadVisualSettings();
            using (GraphicsPath diamond = WheelLayout.CreateTilePath(tile))
            {
                Check(diamond.IsVisible(38f, 38f) && diamond.IsVisible(38f, 12f) && !diamond.IsVisible(11f, 20f) && !diamond.IsVisible(50f, 20f), "diamond outline narrows to four points");
            }

            // ---- baked sprites respect label mode and rebuild in place ----
            List<WheelItem> items = new List<WheelItem>();
            FolderEntry firstEntry = new FolderEntry();
            firstEntry.Name = "FirstItem";
            firstEntry.DisplayName = "FirstItem";
            firstEntry.FullPath = "first-item";
            items.Add(new WheelItem(firstEntry, null));
            AppSettings.SetWheelLabelMode(2);
            AppSettings.SetWheelIconShape(0);
            AppSettings.SetWheelSizePercent(100);
            WheelLayout.ReloadVisualSettings();
            int iconPx = WheelLayout.GetIconPx(2, 1f);
            using (LoadedPage page = IconExtractor.BuildPageFromItems(items, iconPx, 2, 1f))
            {
                Check(page.Sprites != null && page.Sprites.Length == 1 && page.Sprites[0] != null, "sprite page builds from ready-made items");
                Bitmap first = page.Sprites[0];
                Check(CountLabelPixels(first, iconPx, 1f) == 0, "icons-only mode leaves no baked label below the tile");
                Check(!CornerIsFilled(first, iconPx, 1f), "circle sprite leaves the tile corners transparent");

                AppSettings.SetWheelLabelMode(0);
                AppSettings.SetWheelIconShape(2);
                AppSettings.SetWheelSizePercent(90);
                WheelLayout.ReloadVisualSettings();
                IconExtractor.RebuildPageSprites(page, 1f);
                first = page.Sprites[0];
                int rebuiltPx = WheelLayout.GetIconPx(2, 1f);
                Check(page.IconPx == rebuiltPx && first.Width != 0, "rebuilding refreshes the page icon size for the new percentage");
                Check(CountLabelPixels(first, rebuiltPx, 1f) > 0, "always-show mode rebuilds sprites with a visible name");
                Check(CornerIsFilled(first, rebuiltPx, 1f), "switching to square redraws the existing sprite tile");

                AppSettings.SetWheelLabelMode(1);
                AppSettings.SetWheelIconShape(0);
                WheelLayout.ReloadVisualSettings();
                IconExtractor.RebuildPageSprites(page, 1f);
                first = page.Sprites[0];
                int hoverPx = WheelLayout.GetIconPx(2, 1f);
                Check(CountLabelPixels(first, hoverPx, 1f) == 0, "hover-only mode removes the always-visible baked name");
                Check(!CornerIsFilled(first, hoverPx, 1f), "switching back to circles restores transparent corners");
            }

            // ---- blur switch and strength drive the actual compositor ----
            using (WheelForm form = new WheelForm())
            {
                AppSettings.SetBackdropBlurEnabled(false);
                AppSettings.SetBackdropBlur(9);
                form.ReloadBackdropSettings();
                Check((int)Field(form, "_backdropBlur") == 0, "disabled blur keeps the compositor radius at zero even when a strength is saved");
                AppSettings.SetBackdropBlurEnabled(true);
                form.ReloadBackdropSettings();
                Check((int)Field(form, "_backdropBlur") == 9, "enabled blur loads the saved strength into the compositor");

                SetField(form, "_dpi", 1f);
                SetField(form, "_backdropBlur", 0);
                Invoke(form, "EnsureLayerSurface", 128, 64);
                Bitmap layer = (Bitmap)Field(form, "_layerBitmap");
                Check(layer != null && layer.Width == 128 && layer.Height == 64, "layered backdrop surface is allocated for blur checks");
                using (Graphics g = Graphics.FromImage(layer))
                {
                    g.Clear(Color.FromArgb(255, 40, 40, 220));
                    using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 220, 40, 40)))
                        g.FillRectangle(red, 0, 0, 64, 64);
                }
                Invoke(form, "ApplyBackdropBlur", 128, 64);
                Color offBoundary = layer.GetPixel(64, 32);
                Check(offBoundary.R == 40 && offBoundary.B == 220, "blur at radius zero leaves a hard colour boundary untouched");

                SetField(form, "_backdropBlur", 3);
                using (Graphics g = Graphics.FromImage(layer))
                {
                    g.Clear(Color.FromArgb(255, 40, 40, 220));
                    using (SolidBrush red = new SolidBrush(Color.FromArgb(255, 220, 40, 40)))
                        g.FillRectangle(red, 0, 0, 64, 64);
                }
                Invoke(form, "ApplyBackdropBlur", 128, 64);
                Color onBoundary = layer.GetPixel(64, 32);
                Color farLeft = layer.GetPixel(12, 32);
                Check(onBoundary.R > 80 && onBoundary.R < 180 && onBoundary.B > 80 && onBoundary.B < 180,
                    "enabled blur mixes opposite sides of a hard edge into intermediate colours");
                Check(farLeft.R > 200 && farLeft.B < 60, "blur leaves pixels far from the edge clear (no full-surface wash)");
                Check(onBoundary.A == 255, "blur runs before translucency so the softened backdrop stays opaque");
            }

            // ---- the real View-settings controls persist edits and notify ----
            AppSettings.SetWheelIconShape(0);
            AppSettings.SetWheelLabelMode(0);
            AppSettings.SetWheelSizePercent(100);
            AppSettings.SetWheelRingSpacingPercent(100);
            AppSettings.SetWheelInnerSpacingPercent(100);
            AppSettings.SetBackdropBlurEnabled(false);
            AppSettings.SetBackdropBlur(10);
            List<string> messages = new List<string>();
            Action<string, bool> notify = delegate(string message, bool error) { messages.Add(message); };
            using (AppearanceSettingsPage page = new AppearanceSettingsPage(null, notify, null, null))
            {
                page.RefreshState();
                ChoiceCard shapeCard = (ChoiceCard)Field(page, "_shapeCard");
                ChoiceCard labelCard = (ChoiceCard)Field(page, "_labelsCard");
                SettingCard blurCard = (SettingCard)Field(page, "_blurCard");
                WheelGeometryCard geometryCard = (WheelGeometryCard)Field(page, "_geometryCard");
                BackdropSettingsCard tuningCard = (BackdropSettingsCard)Field(page, "_tuningCard");

                Check(shapeCard.Title == "图标边框形状" && shapeCard.OptionValues.Length == 4 && shapeCard.SelectedValue == 0,
                    "View settings exposes four outline choices with circular selected");
                Check(labelCard.Title == "图标名称显示" && labelCard.OptionValues.Length == 3 && labelCard.SelectedValue == 0,
                    "View settings exposes three name visibility choices with always-show selected");
                Check(blurCard.Title == "背景模糊" && !blurCard.Toggle.Checked, "blur card starts switched off and mirrors the saved switch");
                Check(geometryCard.SizeSlider.Label == "图标大小" && geometryCard.RingSpacingSlider.Label == "环形间距" && geometryCard.InnerSpacingSlider.Label == "层间半径",
                    "geometry sliders use user-facing icon size, ring spacing and inter-ring radius labels");
                Check(tuningCard.BlurSlider.Value == 10 && tuningCard.BlurSlider.MinValue == 1 && tuningCard.BlurSlider.MaxValue == 24,
                    "blur strength is adjustable from 1 to 24px");

                ClickChoice(shapeCard, 3);
                Check(AppSettings.GetWheelIconShape() == 3 && shapeCard.SelectedValue == 3 && messages.Count == 1 && messages[0].Contains("菱形"),
                    "choosing diamond persists immediately, updates the selection and reports the change");
                int beforeDuplicate = messages.Count;
                ClickChoice(shapeCard, 3);
                Check(messages.Count == beforeDuplicate, "re-clicking the selected outline does not raise a duplicate change");

                ClickChoice(labelCard, 1);
                Check(AppSettings.GetWheelLabelMode() == 1 && messages[messages.Count - 1].Contains("仅悬停"), "choosing hover-only persists the label mode");
                ClickChoice(labelCard, 2);
                Check(AppSettings.GetWheelLabelMode() == 2 && messages[messages.Count - 1].Contains("仅显示图标"), "choosing icons-only persists the label mode");

                Invoke(blurCard.Toggle, "OnClick", EventArgs.Empty);
                Check(AppSettings.IsBackdropBlurEnabled() && blurCard.Toggle.Checked && messages[messages.Count - 1].Contains("毛玻璃"),
                    "clicking the blur switch saves it and announces the frosted-glass behaviour");
                Invoke(blurCard.Toggle, "OnClick", EventArgs.Empty);
                Check(!AppSettings.IsBackdropBlurEnabled() && !blurCard.Toggle.Checked, "clicking the blur switch again turns blur off");

                SetSliderValue(geometryCard.SizeSlider, 86);
                Check(AppSettings.GetWheelSizePercent() == 86 && geometryCard.SizeSlider.Value == 86 && messages[messages.Count - 1].Contains("图标大小已调整为 86%"),
                    "dragging the icon-size slider persists 86 percent and reports it");
                SetSliderValue(geometryCard.RingSpacingSlider, 118);
                Check(AppSettings.GetWheelRingSpacingPercent() == 118 && messages[messages.Count - 1].Contains("环形间距已调整为 118%"),
                    "dragging the ring-spacing slider persists its own setting");
                SetSliderValue(geometryCard.InnerSpacingSlider, 147);
                Check(AppSettings.GetWheelInnerSpacingPercent() == 147 && messages[messages.Count - 1].Contains("层间半径已调整为 147%"),
                    "dragging the inter-ring-radius slider persists its own setting");

                SetSliderValue(tuningCard.BlurSlider, 17);
                Check(AppSettings.GetBackdropBlur() == 17 && messages[messages.Count - 1].Contains("预设"), "while blur is off its slider stores a strength for later without claiming it is active");
                Invoke(blurCard.Toggle, "OnClick", EventArgs.Empty);
                SetSliderValue(tuningCard.BlurSlider, 21);
                Check(AppSettings.GetBackdropBlur() == 21 && messages[messages.Count - 1].Contains("21 像素"), "while blur is on its slider changes the effective strength");

                AppSettings.SetWheelIconShape(1);
                AppSettings.SetWheelLabelMode(2);
                AppSettings.SetWheelSizePercent(75);
                page.RefreshState();
                Check(shapeCard.SelectedValue == 1 && labelCard.SelectedValue == 2 && geometryCard.SizeSlider.Value == 75 && blurCard.Toggle.Checked,
                    "RefreshState reloads every choice and control from the persisted values");
            }
        }
        catch (Exception ex)
        {
            Check(false, "unexpected exception: " + ex);
        }
        finally
        {
            AppSettings.SetBackdropBlurEnabled(oldBlurEnabled);
            AppSettings.SetBackdropBlur(oldBlur);
            AppSettings.SetWheelIconShape(oldShape);
            AppSettings.SetWheelLabelMode(oldLabelMode);
            AppSettings.SetWheelSizePercent(oldSize);
            AppSettings.SetWheelRingSpacingPercent(oldRingSpacing);
            AppSettings.SetWheelInnerSpacingPercent(oldInnerSpacing);
            WheelLayout.ReloadVisualSettings();
        }

        Console.WriteLine();
        Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
