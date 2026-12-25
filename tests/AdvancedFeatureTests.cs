using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using DesktopTurntable;

internal static class AdvancedFeatureTests
{
    private static int _passed;
    private static int _failed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; Console.WriteLine("  PASS " + name); }
        else { _failed++; Console.WriteLine("  FAIL " + name); }
    }

    private static bool Near(float a, float b) { return Math.Abs(a - b) < 0.011f; }

    private static int Main()
    {
        Console.WriteLine("AdvancedFeatureTests");

        int oldDelay = AppSettings.GetPressDelayMs();
        bool oldAdvanced = AppSettings.IsAdvancedSpaceEnabled();
        bool oldGame = AppSettings.IsGameModeOn();
        float oldOpacity = AppSettings.GetBackdropOpacity();
        float oldBrightness = AppSettings.GetBackdropBrightness();
        int oldFadeIn = AppSettings.GetBackdropFadeInMs();
        int oldFadeOut = AppSettings.GetBackdropFadeOutMs();
        try
        {
            // ---- press delay keeps its bounds and survives a round trip ----
            AppSettings.SetPressDelayMs(777);
            Check(AppSettings.GetPressDelayMs() == 777, "press delay round-trips");
            AppSettings.SetPressDelayMs(1);
            Check(AppSettings.GetPressDelayMs() == 150, "press delay clamps low to 150ms");
            AppSettings.SetPressDelayMs(99999);
            Check(AppSettings.GetPressDelayMs() == 2000, "press delay clamps high to 2000ms");
            Check(AppSettings.DefaultPressDelayMs == 500, "default press delay stays 500ms");

            // ---- backdrop opacity / brightness / fades ----
            AppSettings.SetBackdropOpacity(0.63f);
            Check(Near(AppSettings.GetBackdropOpacity(), 0.63f), "backdrop opacity round-trips");
            AppSettings.SetBackdropOpacity(0f);
            Check(Near(AppSettings.GetBackdropOpacity(), 0.15f), "backdrop opacity clamps low to 15%");
            AppSettings.SetBackdropOpacity(5f);
            Check(Near(AppSettings.GetBackdropOpacity(), 1f), "backdrop opacity clamps high to 100%");
            AppSettings.SetBackdropBrightness(0.75f);
            Check(Near(AppSettings.GetBackdropBrightness(), 0.75f), "backdrop brightness round-trips");
            AppSettings.SetBackdropBrightness(0f);
            Check(Near(AppSettings.GetBackdropBrightness(), 0.2f), "backdrop brightness clamps low to 20%");
            AppSettings.SetBackdropBrightness(9f);
            Check(Near(AppSettings.GetBackdropBrightness(), 1.5f), "backdrop brightness clamps high to 150%");
            AppSettings.SetBackdropFadeInMs(360);
            Check(AppSettings.GetBackdropFadeInMs() == 360, "backdrop fade-in round-trips");
            AppSettings.SetBackdropFadeInMs(-5);
            Check(AppSettings.GetBackdropFadeInMs() == 0, "backdrop fade-in clamps low to 0");
            AppSettings.SetBackdropFadeInMs(9999);
            Check(AppSettings.GetBackdropFadeInMs() == 2000, "backdrop fade-in clamps high to 2000");
            AppSettings.SetBackdropFadeOutMs(480);
            Check(AppSettings.GetBackdropFadeOutMs() == 480, "backdrop fade-out round-trips");
            AppSettings.SetBackdropFadeOutMs(9999);
            Check(AppSettings.GetBackdropFadeOutMs() == 2000, "backdrop fade-out clamps high to 2000");

            // ---- advanced-space & game mode flags ----
            AppSettings.SetAdvancedSpaceEnabled(true);
            Check(AppSettings.IsAdvancedSpaceEnabled(), "advanced space setting round-trips");
            AppSettings.SetGameModeOn(true);
            Check(AppSettings.IsGameModeOn(), "game mode setting round-trips");
            AppSettings.SetAdvancedSpaceEnabled(false);
            AppSettings.SetGameModeOn(false);
        }
        finally
        {
            AppSettings.SetPressDelayMs(oldDelay);
            AppSettings.SetAdvancedSpaceEnabled(oldAdvanced);
            AppSettings.SetGameModeOn(oldGame);
            AppSettings.SetBackdropOpacity(oldOpacity);
            AppSettings.SetBackdropBrightness(oldBrightness);
            AppSettings.SetBackdropFadeInMs(oldFadeIn);
            AppSettings.SetBackdropFadeOutMs(oldFadeOut);
        }

        // ---- resident plugin occupies the second ring (no open windows needed) ----
        WheelLayout onlyResident = WheelLayout.BuildSpace(new Rectangle(0, 0, 1920, 1080), 1f, 960f, 540f, 0, 0, 0, 1);
        Check(onlyResident.RingCount == 2, "resident plugin alone still creates the second ring");
        Check(onlyResident.TotalCount == 1, "resident plugin is counted once");
        Check(onlyResident.Items.Count == 1, "resident plugin is placed");
        Check(onlyResident.Items.Count > 0 && onlyResident.Items[0].Ring == 1, "resident plugin is placed on ring 1");
        Check(onlyResident.Items.Count > 0 && onlyResident.Items[0].ItemIndex == 0, "resident plugin keeps index 0 when there are no pins");

        WheelLayout mixed = WheelLayout.BuildSpace(new Rectangle(0, 0, 1920, 1080), 1f, 960f, 540f, 2, 1, 0, 1);
        Check(mixed.TotalCount == 4, "layout counts pins + resident + windows");
        Check(mixed.RingCount == 2, "mixed layout uses two rings");
        Check(mixed.Items.Count >= 4, "mixed layout places every item");
        PlacedItem resident = null;
        bool pinRingsOk = true;
        int ring1Index = -1;
        for (int i = 0; i < mixed.Items.Count; i++)
        {
            PlacedItem p = mixed.Items[i];
            if (i < 2 && p.Ring != 0) pinRingsOk = false;
            if (p.ItemIndex == 2) resident = p;
            if (p.Ring == 1 && p.ItemIndex == 3) ring1Index = i;
        }
        Check(pinRingsOk, "pins stay on the first ring");
        Check(resident != null && resident.Ring == 1 && resident.ItemIndex == 2, "resident plugin follows pins at index 2 on ring 1");
        Check(ring1Index >= 0, "open window follows the resident plugin on ring 1");

        WheelLayout legacy = WheelLayout.BuildSpace(new Rectangle(0, 0, 1920, 1080), 1f, 960f, 540f, 0, 0, 0);
        Check(legacy.RingCount == 0 && legacy.TotalCount == 0, "legacy overload does not inject resident plugins");

        // ---- effect origin is remembered and defaults to the centre ----
        OrreryEffect orrery = new OrreryEffect();
        Check(!orrery.HasOrigin, "orrery starts without a pressed origin");
        orrery.SetOrigin(222.5f, 333.25f);
        Check(orrery.HasOrigin && Near(orrery.OriginX, 222.5f) && Near(orrery.OriginY, 333.25f), "orrery remembers its origin");
        orrery.SetOrigin(50f, 60f);
        Check(Near(orrery.OriginX, 50f) && Near(orrery.OriginY, 60f), "orrery origin can be updated on a new press");

        RipplesBackdrop ripples = new RipplesBackdrop();
        Check(!ripples.HasOrigin, "ripples starts without a pressed origin");
        ripples.SetOrigin(111f, 222f);
        Check(ripples.HasOrigin && Near(ripples.OriginX, 111f) && Near(ripples.OriginY, 222f), "ripples remembers its origin");

        using (Bitmap bmp = new Bitmap(320, 200, PixelFormat.Format32bppPArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            try
            {
                orrery.PaintFrame(g, new Rectangle(0, 0, 320, 200), 1f, 0.5f);
                ripples.PaintFrame(g, new Rectangle(0, 0, 320, 200), 1f, 0.5f);
                Check(true, "effects render with a custom pressed origin");
            }
            catch (Exception ex)
            {
                Check(false, "effects render with a custom pressed origin (" + ex.Message + ")");
            }
        }

        // ---- resident Settings plugin ----
        SettingsExpansion settings = new SettingsExpansion();
        WheelExpansionContext ctx = new WheelExpansionContext();
        IList<WheelExpansionItem> items = settings.Expand(ctx);
        Check(items != null && items.Count == 3, "settings expansion lists three switches");
        if (items != null && items.Count == 3)
        {
            Check(items[0].Title.StartsWith("WLAN"), "settings item 0 is WLAN");
            Check(items[1].Title.StartsWith("飞行模式"), "settings item 1 is airplane mode");
            Check(items[2].Title.StartsWith("游戏模式"), "settings item 2 is game mode");
            Check(object.Equals(items[0].Data, "wifi") && object.Equals(items[1].Data, "airplane") && object.Equals(items[2].Data, "game"), "settings items carry stable action keys");

            bool before = AppSettings.IsGameModeOn();
            try
            {
                AppSettings.SetGameModeOn(false);
                items = settings.Expand(ctx);
                Check(items[2].Title.EndsWith("关"), "game mode switch reports off");
                settings.Activate(ctx, items[2]);
                Check(AppSettings.IsGameModeOn(), "activating the game-mode item turns it on");
                items = settings.Expand(ctx);
                Check(items[2].Title.EndsWith("开"), "game mode switch reports on after activation");
                settings.Activate(ctx, items[2]);
                Check(!AppSettings.IsGameModeOn(), "activating the game-mode item again turns it off");
            }
            finally { AppSettings.SetGameModeOn(before); }
        }

        Console.WriteLine();
        Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
