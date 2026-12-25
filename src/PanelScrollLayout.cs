using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// WinForms remembers an AutoScroll panel's offset separately from its child bounds. Moving
    /// children while that offset is non-zero either applies it twice or leaves the scrollbar
    /// pointing at content that has jumped back to the top. These controls are also hidden while
    /// pages change, so the same stale offset can surface as a large blank area later.
    /// Always arrange at offset zero, then restore the clamped scroll position for visible pages.
    /// Nested arrangements for the same panel share the outermost saved position.
    /// </summary>
    internal static class PanelScrollLayout
    {
        private sealed class State
        {
            public int SavedY;
            public int Depth;
        }

        private sealed class Scope : IDisposable
        {
            private readonly ScrollableControl _panel;
            private bool _closed;

            public Scope(ScrollableControl panel) { _panel = panel; }

            public void Dispose()
            {
                if (_closed) return;
                _closed = true;
                PanelScrollLayout.End(_panel);
            }
        }

        private sealed class EmptyScope : IDisposable
        {
            public void Dispose() { }
        }

        [ThreadStatic]
        private static Dictionary<ScrollableControl, State> _states;

        public static IDisposable Begin(ScrollableControl panel)
        {
            if (panel == null || !panel.AutoScroll) return new EmptyScope();
            if (_states == null) _states = new Dictionary<ScrollableControl, State>();
            State state;
            if (_states.TryGetValue(panel, out state))
            {
                state.Depth++;
                return new Scope(panel);
            }
            int savedY = 0;
            try { savedY = Math.Max(0, -panel.AutoScrollPosition.Y); }
            catch { savedY = 0; }
            if (savedY > 0) ResetToTop(panel);
            state = new State { SavedY = savedY, Depth = 1 };
            _states[panel] = state;
            return new Scope(panel);
        }

        private static void End(ScrollableControl panel)
        {
            if (_states == null) return;
            State state;
            if (!_states.TryGetValue(panel, out state)) return;
            state.Depth--;
            if (state.Depth > 0) return;
            _states.Remove(panel);
            if (state.SavedY <= 0 || panel.IsDisposed || !panel.Visible || !panel.IsHandleCreated) return;
            try
            {
                int max = Math.Max(0, panel.DisplayRectangle.Height - panel.ClientSize.Height);
                int target = Math.Min(state.SavedY, max);
                if (target > 0)
                {
                    panel.AutoScrollPosition = new Point(0, target);
                    panel.PerformLayout();
                    panel.Invalidate();
                }
            }
            catch { }
        }

        /// <summary>Return a visible, scrolled panel to the top without changing its layout.</summary>
        public static void ResetToTop(ScrollableControl panel)
        {
            if (panel == null || panel.IsDisposed) return;
            try
            {
                if (panel.AutoScrollPosition.Y != 0)
                {
                    panel.AutoScrollPosition = Point.Empty;
                    panel.PerformLayout();
                }
            }
            catch { }
        }
    }
}
