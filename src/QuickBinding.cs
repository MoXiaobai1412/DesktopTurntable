using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>A mouse button or a keyboard shortcut. Unlike the legacy grab-only
    /// setting, modifier keys participate in both mouse and keyboard bindings.</summary>
    public struct QuickBinding : IEquatable<QuickBinding>
    {
        public bool IsMouse;
        public int Code;
        public bool Ctrl, Alt, Shift, Win;

        public static QuickBinding Mouse(int button)
        {
            QuickBinding b = new QuickBinding();
            b.IsMouse = true;
            b.Code = button < 1 ? 1 : (button > 4 ? 4 : button);
            return b;
        }

        public static QuickBinding Key(Keys key, bool ctrl, bool alt, bool shift, bool win)
        {
            QuickBinding b = new QuickBinding();
            b.IsMouse = false;
            b.Code = (int)(key & Keys.KeyCode);
            b.Ctrl = ctrl; b.Alt = alt; b.Shift = shift; b.Win = win;
            return b;
        }

        public static QuickBinding DefaultGrab { get { return Mouse(1); } }
        public static QuickBinding DefaultPin { get { return Key(Keys.B, true, false, false, false); } }
        public bool HasModifiers { get { return Ctrl || Alt || Shift || Win; } }

        public bool IsValid
        {
            get
            {
                if (IsMouse) return Code >= 1 && Code <= 4;
                if (Code <= 0 || Code > 255) return false;
                Keys key = (Keys)(Code & 0xFF);
                if ((key & Keys.Modifiers) != 0) return false;
                return !QuickBindingCaptureState.IsModifierKeyCode(Code);
            }
        }

        public string DisplayText
        {
            get
            {
                if (!IsValid) return "";
                string primary;
                if (IsMouse)
                {
                    switch (Code)
                    {
                        case 1: primary = "鼠标右键"; break;
                        case 2: primary = "鼠标中键"; break;
                        case 3: primary = "鼠标侧键 X1"; break;
                        default: primary = "鼠标侧键 X2"; break;
                    }
                }
                else
                {
                    Keys k = (Keys)Code;
                    primary = keyNames.ContainsKey(Code) ? keyNames[Code] : new KeysConverter().ConvertToString(k);
                    if (string.IsNullOrEmpty(primary)) primary = "按键 " + Code;
                }
                List<string> parts = new List<string>();
                if (Ctrl) parts.Add("Ctrl");
                if (Alt) parts.Add("Alt");
                if (Shift) parts.Add("Shift");
                if (Win) parts.Add("Win");
                parts.Add(primary);
                return string.Join(" + ", parts.ToArray());
            }
        }

        // Stable, culture-independent representation saved in settings. KeysConverter
        // is only used for display; enum names are used for storage.
        public string ToStorageString()
        {
            if (!IsValid) return "";
            List<string> parts = new List<string>();
            if (IsMouse) parts.Add("Mouse" + Code);
            else
            {
                if (Ctrl) parts.Add("Ctrl");
                if (Alt) parts.Add("Alt");
                if (Shift) parts.Add("Shift");
                if (Win) parts.Add("Win");
                parts.Add(((Keys)Code).ToString());
            }
            return string.Join("+", parts.ToArray());
        }

        private static readonly Dictionary<int, string> keyNames = new Dictionary<int, string>
        {
            { 8, "Backspace" }, { 9, "Tab" }, { 13, "Enter" }, { 16, "Shift" }, { 17, "Ctrl" }, { 18, "Alt" },
            { 19, "Pause" }, { 20, "Caps Lock" }, { 27, "Esc" }, { 32, "Space" }, { 33, "Page Up" }, { 34, "Page Down" },
            { 35, "End" }, { 36, "Home" }, { 37, "左方向键" }, { 38, "上方向键" }, { 39, "右方向键" }, { 40, "下方向键" },
            { 44, "Print Screen" }, { 45, "Insert" }, { 46, "Delete" }, { 91, "左 Win" }, { 92, "右 Win" },
            { 144, "Num Lock" }, { 145, "Scroll Lock" },
            { 186, ";" }, { 187, "=" }, { 188, "," }, { 189, "-" }, { 190, "." }, { 191, "/" }, { 192, "`" },
            { 219, "[" }, { 220, "\\" }, { 221, "]" }, { 222, "'" },
            { 96, "小键盘 0" }, { 97, "小键盘 1" }, { 98, "小键盘 2" }, { 99, "小键盘 3" }, { 100, "小键盘 4" },
            { 101, "小键盘 5" }, { 102, "小键盘 6" }, { 103, "小键盘 7" }, { 104, "小键盘 8" }, { 105, "小键盘 9" },
            { 106, "小键盘 *" }, { 107, "小键盘 +" }, { 109, "小键盘 -" }, { 110, "小键盘 ." }, { 111, "小键盘 /" }
        };

        public static bool TryParse(string text, out QuickBinding binding)
        {
            binding = new QuickBinding();
            if (string.IsNullOrWhiteSpace(text)) return false;
            string[] raw = text.Trim().Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
            bool ctrl = false, alt = false, shift = false, win = false;
            int primaryType = 0; // 1 mouse, 2 key
            int primary = 0;
            foreach (string rawPart in raw)
            {
                string part = rawPart.Trim().ToLowerInvariant();
                if (part == "ctrl" || part == "control") { ctrl = true; continue; }
                if (part == "alt" || part == "menu") { alt = true; continue; }
                if (part == "shift") { shift = true; continue; }
                if (part == "win" || part == "windows" || part == "lwin") { win = true; continue; }
                int mouse = 0;
                if (part == "mouse1" || part == "mouseright" || part == "right") mouse = 1;
                else if (part == "mouse2" || part == "mousemiddle" || part == "middle") mouse = 2;
                else if (part == "mouse3" || part == "mousex1" || part == "x1") mouse = 3;
                else if (part == "mouse4" || part == "mousex2" || part == "x2") mouse = 4;
                if (mouse != 0)
                {
                    if (primaryType != 0) return false;
                    primaryType = 1; primary = mouse; continue;
                }
                Keys key;
                if (part == "return") key = Keys.Enter;
                else if (part == "escape") key = Keys.Escape;
                else if (part == "spacebar") key = Keys.Space;
                else if (!Enum.TryParse<Keys>(rawPart.Trim(), true, out key)) return false;
                key &= Keys.KeyCode;
                if (key == Keys.None || QuickBindingCaptureState.IsModifierKeyCode((int)key)) return false;
                if (primaryType != 0) return false;
                primaryType = 2; primary = (int)key;
            }
            if (primaryType == 0) return false;
            if (primaryType == 1 && (ctrl || alt || shift || win)) return false;
            if (primaryType == 1) binding = Mouse(primary);
            else binding = Key((Keys)primary, ctrl, alt, shift, win);
            return binding.IsValid;
        }

        public bool Equals(QuickBinding other)
        {
            return IsMouse == other.IsMouse && Code == other.Code && Ctrl == other.Ctrl &&
                   Alt == other.Alt && Shift == other.Shift && Win == other.Win;
        }
        public override bool Equals(object obj) { return obj is QuickBinding && Equals((QuickBinding)obj); }
        public override int GetHashCode()
        {
            int h = Code * 397 ^ (IsMouse ? 1 : 0);
            h = h * 31 + (Ctrl ? 1 : 0) + (Alt ? 2 : 0) + (Shift ? 4 : 0) + (Win ? 8 : 0);
            return h;
        }
    }

    /// <summary>Single, process-wide low-level key capture for the settings boxes.
    /// While active it consumes the complete chord, including its modifiers, so the
    /// chord can never trigger a normal hotkey or wheel action.</summary>
    internal static class QuickBindingCaptureState
    {
        private static int _active;
        private static Native.HookProc _proc;
        private static IntPtr _hook;
        private static Native.HookProc _mouseProc;
        private static IntPtr _mouseHook;
        private static bool _allowMouse;
        private static readonly bool[] HeldKeys = new bool[256];
        private static readonly bool[] SwallowKeyUp = new bool[256];
        private static readonly bool[] SwallowMouseUp = new bool[5];
        internal static event Action<QuickBinding> Captured;
        internal static event Action Cancelled;

        public static bool IsCapturing { get { return Interlocked.CompareExchange(ref _active, 0, 0) != 0; } }

#if TESTHOOKS
        /// <summary>Exercises the wheel's capture guard without installing global hooks.</summary>
        internal static void TestSetCapturing(bool active)
        {
            Interlocked.Exchange(ref _active, active ? 1 : 0);
        }
#endif

        public static bool IsModifierKeyCode(int vk)
        {
            return vk == 16 || vk == 17 || vk == 18 || vk == 91 || vk == 92 ||
                   (vk >= 160 && vk <= 165);
        }

        public static bool Begin(Action<QuickBinding> captured, Action cancelled, bool allowMouse)
        {
            if (Interlocked.CompareExchange(ref _active, 1, 0) != 0) return false;
            try
            {
                Captured = captured; Cancelled = cancelled;
                _allowMouse = allowMouse;
                for (int i = 0; i < HeldKeys.Length; i++) HeldKeys[i] = down(i);
                for (int i = 0; i < SwallowKeyUp.Length; i++) SwallowKeyUp[i] = false;
                for (int i = 0; i < SwallowMouseUp.Length; i++) SwallowMouseUp[i] = false;
                _proc = KeyboardProc;
                _hook = Native.SetWindowsHookEx(13, _proc, Native.GetModuleHandle(null), 0);
                if (allowMouse && _hook != IntPtr.Zero)
                {
                    _mouseProc = MouseProc;
                    _mouseHook = Native.SetWindowsHookEx(14, _mouseProc, Native.GetModuleHandle(null), 0);
                }
                if (_hook == IntPtr.Zero || (allowMouse && _mouseHook == IntPtr.Zero))
                {
                    if (_hook != IntPtr.Zero) Native.UnhookWindowsHookEx(_hook);
                    if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
                    _hook = IntPtr.Zero; _mouseHook = IntPtr.Zero;
                    _active = 0;
                    return false;
                }
                return true;
            }
            catch { _allowMouse = false; _active = 0; return false; }
        }

        internal static void End()
        {
            IntPtr hook = _hook;
            _hook = IntPtr.Zero;
            IntPtr mouseHook = _mouseHook;
            _mouseHook = IntPtr.Zero;
            if (hook != IntPtr.Zero)
            {
                try { Native.UnhookWindowsHookEx(hook); } catch { }
            }
            if (mouseHook != IntPtr.Zero)
            {
                try { Native.UnhookWindowsHookEx(mouseHook); } catch { }
            }
            if (Interlocked.Exchange(ref _active, 0) != 0) { }
            _proc = null; _mouseProc = null;
            _allowMouse = false;
            Captured = null; Cancelled = null;
        }

        internal static void Cancel() { if (IsCapturing) CancelEvents(); }
        private static void CancelEvents()
        {
            Action c = Cancelled;
            End();
            if (c != null) c();
        }

        private static IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                int vk = Marshal.ReadInt32(lParam);
                bool keyDown = msg == 0x0100 || msg == 0x0104;
                bool keyUp = msg == 0x0101 || msg == 0x0105;
                if (!IsCapturing)
                {
                    if (keyUp && vk >= 0 && vk < 256 && SwallowKeyUp[vk])
                    {
                        SwallowKeyUp[vk] = false;
                        return (IntPtr)1;
                    }
                    return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                }
                if (keyDown)
                {
                    if (vk >= 0 && vk < 256) HeldKeys[vk] = true;
                    if (vk >= 0 && vk < 256) SwallowKeyUp[vk] = true;
                    if (vk == 27) { SwallowKeyUp[27] = true; CancelEvents(); }
                    else if (IsModifierKeyCode(vk)) { }
                    else
                    {
                        bool bad = vk == 255 || vk == 0 || vk == 1 || vk == 2 || vk == 4 || vk == 5 || vk == 6 || vk == 7;
                        bool ctrl = heldAny(17, 162, 163);
                        bool alt = heldAny(18, 164, 165);
                        bool shift = heldAny(16, 160, 161);
                        bool win = heldAny(91, 92);
                        QuickBinding result = QuickBinding.Key((Keys)vk, ctrl, alt, shift, win);
                        if (!bad) Complete(result);
                        else End();
                    }
                    return (IntPtr)1;
                }
                if (keyUp)
                {
                    if (vk >= 0 && vk < 256) HeldKeys[vk] = false;
                    return (IntPtr)1;
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private static IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _allowMouse)
            {
                int msg = wParam.ToInt32();
                if (!IsCapturing)
                {
                    int released = 0;
                    if (msg == 0x0205) released = 1;
                    else if (msg == 0x0208) released = 2;
                    else if (msg == 0x020C)
                        released = ((Marshal.ReadInt32(lParam, 8) >> 16) & 0xFFFF) == 2 ? 4 : 3;
                    if (released != 0 && SwallowMouseUp[released])
                    {
                        SwallowMouseUp[released] = false;
                        return (IntPtr)1;
                    }
                    return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
                }
                int button = 0;
                if (msg == Native.WM_RBUTTONDOWN) button = 1;
                else if (msg == 0x0207) button = 2;
                else if (msg == Native.WM_XBUTTONDOWN)
                    button = ((Marshal.ReadInt32(lParam, 8) >> 16) & 0xFFFF) == 2 ? 4 : 3;
                // Mouse buttons are captured without modifiers; the left button stays free
                // for the settings UI and therefore cancels recording instead of binding.
                if (button != 0)
                {
                    SwallowMouseUp[button] = true;
                    Complete(QuickBinding.Mouse(button));
                    return new IntPtr(1);
                }
                int upButton = 0;
                if (msg == 0x0205) upButton = 1;
                else if (msg == 0x0208) upButton = 2;
                else if (msg == 0x020C)
                    upButton = ((Marshal.ReadInt32(lParam, 8) >> 16) & 0xFFFF) == 2 ? 4 : 3;
                if (upButton != 0 && SwallowMouseUp[upButton])
                {
                    SwallowMouseUp[upButton] = false;
                    return new IntPtr(1);
                }
                if (msg == Native.WM_LBUTTONDOWN) { CancelEvents(); return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam); }
            }
            return Native.CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
        }

        private static void Complete(QuickBinding result)
        {
            Action<QuickBinding> cb = Captured;
            End();
            if (cb != null) cb(result);
        }

        private static bool down(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }
        private static bool heldAny(params int[] keys)
        {
            for (int i = 0; i < keys.Length; i++) if (HeldKeys[keys[i]]) return true;
            return false;
        }
    }

    /// <summary>Game-style key bind recorder. Click the box, then press the desired
    /// chord. Modifier-only presses are held; Esc cancels; clicking away commits.</summary>
public sealed class QuickBindingBox : Control
    {
        private QuickBinding _value;
        private bool _capturing;
        private bool _hover;
        private bool _allowMouse = true;
        public event Action<QuickBinding> ValueCommitted;

        public QuickBindingBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true; Cursor = Cursors.Hand; Font = PanelTheme.GetFont(12.5f);
            AccessibleRole = AccessibleRole.PushButton;
            Size = new Size(PanelTheme.P(196), PanelTheme.P(32));
            BackColor = PanelTheme.PageBg;
        }

        public QuickBinding Value
        {
            get { return _value; }
            set { _value = value; Invalidate(); }
        }

        public bool Capturing { get { return _capturing; } }
        public bool AllowMouse { get { return _allowMouse; } set { _allowMouse = value; Invalidate(); } }

        public void BeginCapture()
        {
            if (_capturing) return;
            if (!QuickBindingCaptureState.Begin(OnCaptured, OnCancelled, _allowMouse))
            {
                MessageBox.Show("暂时无法开始录制按键，请关闭其他录制框后重试。", "快捷按键设置", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            _capturing = true;
            Focus();
            Invalidate();
        }

        public void CancelCapture()
        {
            if (_capturing) QuickBindingCaptureState.End();
            _capturing = false;
            Invalidate();
        }

        private void OnCaptured(QuickBinding value)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action<QuickBinding>(ApplyCaptured), value); return; }
            ApplyCaptured(value);
        }

        private void ApplyCaptured(QuickBinding value)
        {
            _capturing = false;
            Value = value;
            Action<QuickBinding> cb = ValueCommitted;
            if (cb != null) cb(value);
        }

        private void OnCancelled()
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(ApplyCancelled)); return; }
            ApplyCancelled();
        }

        private void ApplyCancelled()
        {
            _capturing = false;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!_capturing) BeginCapture();
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (_capturing) CancelCapture();
        }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled && _capturing) CancelCapture(); base.OnEnabledChanged(e); }
        protected override void OnHandleDestroyed(EventArgs e) { if (_capturing && !RecreatingHandle) CancelCapture(); base.OnHandleDestroyed(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            PanelTheme.SetQuality(g);
            g.Clear(BackColor);
            float s = PanelTheme.UiScale;
            float w = Width / s, h = Height / s;
            RectangleF r = new RectangleF(0.5f, 0.5f, w - 1f, h - 1f);
            Color fill = _capturing ? PanelTheme.AccentSoft : (_hover && Enabled ? Color.FromArgb(241, 245, 249) : Color.White);
            Color border = _capturing ? PanelTheme.Accent : (_hover && Enabled ? PanelTheme.BorderStrong : PanelTheme.Border);
            PanelTheme.FillRound(g, r, 5f, Enabled ? fill : Color.FromArgb(241, 245, 249));
            PanelTheme.DrawRound(g, r, 5f, border, _capturing ? 1.6f : 1f);
            string text = _capturing ? "请按键…（Esc 取消）" : (_value.IsValid ? _value.DisplayText : "点击设置");
            Color color = !Enabled ? PanelTheme.TextMuted : (_capturing ? PanelTheme.Accent : PanelTheme.TextPrimary);
            PanelTheme.DrawText(g, text, Font, color, 10f, 0f, w - 20f, h, StringAlignment.Center, StringAlignment.Center);
        }
    }
}
