using System;
using System.Collections.Generic;

namespace DesktopTurntable
{
    /// <summary>
    /// 设置常驻插件（v1.8.0 从宿主内置功能提取）。
    /// 常驻在转盘空间外圈，不依赖任何打开的应用窗口；悬停展开系统快捷开关，
    /// 滚轮调节亮度/音量，松开切换或确认。禁用或删除插件后入口立即消失。
    /// </summary>
    public sealed class SettingsResidentPlugin : WheelResidentPlugin
    {
        public override string Id { get { return "example-settings"; } }
        public override string DisplayName { get { return "设置"; } }

        public override string IconSvg
        {
            get
            {
                return "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='#0EA5E9'/>" +
                    "<path d='M17 22 H47 M17 32 H47 M17 42 H47' stroke='#fff' stroke-width='4' stroke-linecap='round' fill='none'/>" +
                    "<circle cx='26' cy='22' r='5' fill='#0EA5E9' stroke='#fff' stroke-width='3.5'/>" +
                    "<circle cx='40' cy='32' r='5' fill='#0EA5E9' stroke='#fff' stroke-width='3.5'/>" +
                    "<circle cx='29' cy='42' r='5' fill='#0EA5E9' stroke='#fff' stroke-width='3.5'/></svg>";
            }
        }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            RadioSnapshot radios = SystemRadio.Cached();
            bool airplane = radios.Ok && !radios.WifiOn && (!radios.HasBluetooth || !radios.BluetoothOn);
            List<WheelExpansionItem> list = new List<WheelExpansionItem>();
            if (radios.HasWifi) list.Add(Make("wifi", "WLAN " + (radios.WifiOn ? "开" : "关"), radios.WifiOn));
            if (radios.Ok && (radios.HasWifi || radios.HasBluetooth))
                list.Add(Make("airplane", "飞行模式 " + (airplane ? "开" : "关"), airplane));
            if (SystemEnergySaver.IsSupported)
            {
                bool on = SystemEnergySaver.IsOn();
                list.Add(Make("energy", "节能模式 " + (on ? "开" : "关"), on));
            }
            if (SystemNightLight.IsSupported)
            {
                bool on = SystemNightLight.IsOn();
                list.Add(Make("night", "夜间模式 " + (on ? "开" : "关"), on));
            }
            // Game mode only matters for advanced mode; hide it while advanced mode is off.
            if (AppSettings.IsAdvancedSpaceEnabled())
            {
                bool game = AppSettings.IsGameModeOn();
                list.Add(Make("game", "游戏模式 " + (game ? "开" : "关"), game));
            }
            int brightness;
            if (SystemBrightness.TryGet(out brightness)) list.Add(MakeSlider("brightness", "亮度", brightness));
            int volume;
            if (SystemVolume.TryGet(out volume)) list.Add(MakeSlider("volume", "音量", volume));
            return list;
        }

        public override bool Adjust(WheelExpansionContext context, WheelExpansionItem item, int steps)
        {
            if (item == null) return false;
            string key = item.Data as string;
            if (key == "brightness")
            {
                // The brightness value on the arc is the source of truth while
                // scrolling. Hardware writes are slow on WMI-only panels, so
                // update the percentage immediately and coalesce writes on a
                // worker instead of blocking the UI for every wheel notch.
                int current = Math.Max(0, Math.Min(100, (int)Math.Round(item.ArcProgress * 100f)));
                int next = SystemBrightness.NextPercent(current, steps);
                item.ArcProgress = next / 100f;
                SystemBrightness.RequestSet(next);
                return true;
            }
            if (key == "volume")
            {
                int current;
                if (!SystemVolume.TryGet(out current)) return false;
                int next = Math.Max(0, Math.Min(100, current + steps * 5));
                if (!SystemVolume.TrySet(next)) return false;
                item.ArcProgress = next / 100f;
                return true;
            }
            return false;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            string key = item == null ? "" : item.Data as string;
            try
            {
                if (key == "wifi")
                {
                    RadioSnapshot s = SystemRadio.Cached();
                    if (!s.HasWifi) return;
                    SystemRadio.SetWifi(!s.WifiOn);
                }
                else if (key == "airplane")
                {
                    RadioSnapshot s = SystemRadio.Cached();
                    bool allOn = (s.HasWifi && s.WifiOn) || (s.HasBluetooth && s.BluetoothOn);
                    SystemRadio.SetAllRadios(!allOn);
                }
                else if (key == "game")
                {
                    AppSettings.SetGameModeOn(!AppSettings.IsGameModeOn());
                }
                else if (key == "energy")
                {
                    SystemEnergySaver.Set(!SystemEnergySaver.IsOn());
                }
                else if (key == "night")
                {
                    SystemNightLight.Set(!SystemNightLight.IsOn());
                }
            }
            catch (Exception ex) { AppLog.Error("Settings expansion action failed: " + key, ex); }
        }

        private static WheelExpansionItem MakeSlider(string key, string title, int percent)
        {
            WheelExpansionItem it = Make(key, title, true);
            it.ArcProgress = Math.Max(0, Math.Min(100, percent)) / 100f;
            it.WheelAdjustable = true;
            return it;
        }

        private static WheelExpansionItem Make(string key, string title, bool on)
        {
            string accent = key == "wifi" ? (on ? "#2563EB" : "#8A94A6")
                : key == "airplane" ? (on ? "#F59E0B" : "#8A94A6")
                : key == "energy" ? (on ? "#16A34A" : "#8A94A6")
                : key == "night" ? (on ? "#6D28D9" : "#8A94A6")
                : key == "game" ? (on ? "#7C3AED" : "#8A94A6")
                : key == "brightness" ? "#0284C7"
                : key == "volume" ? "#0D9488"
                : (on ? "#7C3AED" : "#8A94A6");
            string glyph;
            if (key == "wifi")
            {
                glyph = "<circle cx='32' cy='45' r='4.5' fill='#fff'/>" +
                    "<path d='M18 34 Q32 20 46 34' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round'/>" +
                    "<path d='M12 27 Q32 8 52 27' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round'/>";
            }
            else if (key == "airplane")
            {
                glyph = "<path d='M32 12 L36 26 L53 34 L53 38 L36 34 L34 48 L42 53 L42 56 L32 53 L22 56 L22 53 L30 48 L28 34 L11 38 L11 34 L28 26 Z' fill='#fff'/>";
            }
            else if (key == "energy")
            {
                glyph = "<path d='M36 7 L15 35 H29 L25 57 L49 26 H34 Z' fill='#fff'/>";
            }
            else if (key == "night")
            {
                glyph = "<path d='M41 10 A23 23 0 1 0 54 42 A18 18 0 0 1 41 10 Z' fill='#fff'/>";
            }
            else if (key == "brightness")
            {
                glyph = "<circle cx='32' cy='32' r='10' fill='#fff'/>" +
                    "<path d='M32 8 V15 M32 49 V56 M8 32 H15 M49 32 H56 M15 15 L20 20 M44 44 L49 49 M49 15 L44 20 M20 44 L15 49' fill='none' stroke='#fff' stroke-width='4.5' stroke-linecap='round'/>";
            }
            else if (key == "volume")
            {
                glyph = "<path d='M10 26 H21 L35 15 V49 L21 38 H10 Z' fill='#fff'/>" +
                    "<path d='M42 24 Q50 32 42 40 M48 17 Q62 32 48 47' fill='none' stroke='#fff' stroke-width='4.5' stroke-linecap='round'/>";
            }
            else
            {
                glyph = "<rect x='11' y='22' width='42' height='24' rx='11' fill='#fff'/>" +
                    "<rect x='21' y='32.5' width='12' height='3.5' rx='1.7' fill='" + accent + "'/>" +
                    "<rect x='25.2' y='28.3' width='3.6' height='12' rx='1.7' fill='" + accent + "'/>" +
                    "<circle cx='40' cy='31' r='2.4' fill='" + accent + "'/><circle cx='44.5' cy='36.5' r='2.4' fill='" + accent + "'/>";
            }
            string svg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'><rect x='3' y='3' width='58' height='58' rx='16' fill='" + accent + "'/>" + glyph +
                (on ? "" : "<path d='M14 14 L50 50' stroke='#fff' stroke-width='5' stroke-linecap='round'/>") + "</svg>";
            WheelExpansionItem it = new WheelExpansionItem();
            it.Title = title;
            it.Data = key;
            it.IconSvg = svg;
            it.HoverActivate = false;
            return it;
        }
    }
}
