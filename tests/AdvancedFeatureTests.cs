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

        // ---- resident Settings plugin (capability-aware) ----
        SettingsResidentPlugin settings = new SettingsResidentPlugin();
        WheelExpansionContext ctx = new WheelExpansionContext();
        bool beforeAdvanced = AppSettings.IsAdvancedSpaceEnabled();
        bool beforeGame = AppSettings.IsGameModeOn();
        try
        {
            AppSettings.SetAdvancedSpaceEnabled(true);
            IList<WheelExpansionItem> items = settings.Expand(ctx);
            Dictionary<string, WheelExpansionItem> map = new Dictionary<string, WheelExpansionItem>();
            bool unique = true;
            for (int i = 0; i < items.Count; i++)
            {
                string key = items[i].Data as string;
                if (key == null || map.ContainsKey(key)) unique = false; else map[key] = items[i];
            }
            Check(items.Count >= 2 && unique, "settings expansion exposes unique available controls");
            RadioSnapshot radios = SystemRadio.Cached();
            Check(map.ContainsKey("wifi") == (radios.HasWifi && radios.WifiOn || radios.HasWifi), "WLAN appears only when a Wi-Fi radio exists");
            Check(!map.ContainsKey("wifi") || map["wifi"].Title.StartsWith("WLAN"), "WLAN item title is stable");
            Check(!map.ContainsKey("airplane") || map["airplane"].Title.StartsWith("飞行模式"), "airplane item title is stable");
            Check(map.ContainsKey("energy") == SystemEnergySaver.IsSupported, "energy saver visibility follows capability");
            Check(map.ContainsKey("night") == SystemNightLight.IsSupported, "night light visibility follows capability");
            int bPercent;
            bool hasBrightness = SystemBrightness.TryGet(out bPercent);
            Check(map.ContainsKey("brightness") == hasBrightness, "brightness arc only appears when display supports it");
            int vPercent;
            bool hasVolume = SystemVolume.TryGet(out vPercent);
            Check(map.ContainsKey("volume") == hasVolume, "volume arc only appears when audio endpoint exists");
            if (hasBrightness) Check(map["brightness"].WheelAdjustable && map["brightness"].ArcProgress >= 0f && map["brightness"].ArcProgress <= 1f, "brightness carries an adjustable 0..1 arc");
            if (hasVolume) Check(map["volume"].WheelAdjustable && map["volume"].ArcProgress >= 0f && map["volume"].ArcProgress <= 1f, "volume carries an adjustable 0..1 arc");
            Check(map.ContainsKey("game"), "advanced mode exposes the game-mode switch");
            if (map.ContainsKey("game"))
            {
                AppSettings.SetGameModeOn(false);
                IList<WheelExpansionItem> items2 = settings.Expand(ctx);
                WheelExpansionItem game = null;
                for (int i = 0; i < items2.Count; i++) if (object.Equals(items2[i].Data, "game")) game = items2[i];
                Check(game != null && game.Title.EndsWith("关"), "game mode switch reports off");
                if (game != null)
                {
                    settings.Activate(ctx, game);
                    Check(AppSettings.IsGameModeOn(), "activating the game-mode item turns it on");
                    items2 = settings.Expand(ctx);
                    game = null;
                    for (int i = 0; i < items2.Count; i++) if (object.Equals(items2[i].Data, "game")) game = items2[i];
                    Check(game != null && game.Title.EndsWith("开"), "game mode switch reports on after activation");
                    if (game != null) settings.Activate(ctx, game);
                    Check(!AppSettings.IsGameModeOn(), "activating the game-mode item again turns it off");
                }
            }
            AppSettings.SetAdvancedSpaceEnabled(false);
            IList<WheelExpansionItem> basic = settings.Expand(ctx);
            bool hidden = true;
            for (int i = 0; i < basic.Count; i++) if (object.Equals(basic[i].Data, "game")) hidden = false;
            Check(hidden, "ordinary mode hides the game-mode switch");
            Check(!settings.Adjust(ctx, new WheelExpansionItem { Data = "not-a-control" }, 1), "unknown settings item ignores wheel adjustment");
            Check(SystemBrightness.NextPercent(100, -1) == 95, "brightness wheel down steps by 5%");
            Check(SystemBrightness.NextPercent(50, 1) == 55, "brightness wheel up steps by 5%");
            Check(SystemBrightness.NextPercent(0, -1) == 0, "brightness wheel clamps at 0%");
            Check(SystemBrightness.NextPercent(100, 1) == 100, "brightness wheel clamps at 100%");
        }
        finally
        {
            AppSettings.SetAdvancedSpaceEnabled(beforeAdvanced);
            AppSettings.SetGameModeOn(beforeGame);
        }
        Console.WriteLine();
        Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
