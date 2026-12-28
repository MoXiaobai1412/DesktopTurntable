using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace DesktopTurntable
{
    /// <summary>
    /// 自助清理常驻插件：整理转盘空间里的快捷固定项。
    /// 常驻插件本身、六个常用项、普通文件夹和运行中的窗口不会成为清理对象。
    /// </summary>
    public sealed class QuickCleanupResidentPlugin : WheelResidentPlugin
    {
        private sealed class OldestChoice
        {
            public int Total;
            public int Count;
        }

        public override string Id { get { return "quick-cleanup"; } }
        public override string DisplayName { get { return "自助清理"; } }

        public override string IconSvg
        {
            get
            {
                return "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'>" +
                    "<rect x='3' y='3' width='58' height='58' rx='16' fill='#0D9488'/>" +
                    "<path d='M20 24 H44 L41.5 54 H22.5 Z' fill='#fff'/>" +
                    "<path d='M15 22 H49' stroke='#fff' stroke-width='5' stroke-linecap='round'/>" +
                    "<path d='M26 21 V16 H38 V21' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'/>" +
                    "<path d='M27 32 V45 M37 32 V45' stroke='#0D9488' stroke-width='3' stroke-linecap='round'/>" +
                    "<path d='M52 8 V17 M47.5 12.5 H56.5' stroke='#FDE68A' stroke-width='3' stroke-linecap='round'/>" +
                    "</svg>";
            }
        }

        public override IList<WheelExpansionItem> Expand(WheelExpansionContext context)
        {
            int total = QuickPinStore.CountClearable();
            int count = QuickCleanupPolicy.InitialCount(total);
            List<WheelExpansionItem> list = new List<WheelExpansionItem>();
            list.Add(Make("all", "全部清理", "#EF4444", TrashGlyph));
            list.Add(Make("unopened", "清理未打开项", "#64748B", EyeOffGlyph));
            list.Add(MakeOldest(total, count));
            list.Add(Make("except-locked", "仅保留锁定项", "#7C3AED", ShieldGlyph));
            list.Add(Make("select-locks", "选择锁定项…", "#0EA5E9", CheckListGlyph));
            return list;
        }

        public override bool Adjust(WheelExpansionContext context, WheelExpansionItem item, int steps)
        {
            if (item == null) return false;
            OldestChoice choice = item.Data as OldestChoice;
            if (choice == null || choice.Total <= 0) return false;
            int next = QuickCleanupPolicy.NextCount(choice.Count, steps, choice.Total);
            if (next == choice.Count) return false;
            choice.Count = next;
            item.ArcProgress = next / (float)choice.Total;
            item.ArcText = next + " 项";
            return true;
        }

        public override void Activate(WheelExpansionContext context, WheelExpansionItem item)
        {
            if (item == null) return;
            try
            {
                OldestChoice choice = item.Data as OldestChoice;
                if (choice != null)
                {
                    ReportCleanup(QuickPinStore.CleanOldest(choice.Count), "已按时间清理");
                    return;
                }
                string action = item.Data as string;
                if (action == "all") ReportCleanup(QuickPinStore.CleanAll(), "已清理全部可清理项");
                else if (action == "unopened") ReportCleanup(QuickPinStore.CleanUnopened(), "已清理未打开项");
                else if (action == "except-locked") ReportCleanup(QuickPinStore.CleanExceptLocked(), "已清理未锁定项");
                else if (action == "select-locks") ShowLockDialogOnStaThread();
            }
            catch (Exception ex)
            {
                AppLog.Error("Quick cleanup plugin action failed", ex);
                QuickActionNotice.Show("自助清理没有完成，请稍后重试。");
            }
        }

        private static void ReportCleanup(int cleared, string action)
        {
            if (cleared > 0)
                QuickActionNotice.Show("自助清理：" + action + " " + cleared + " 项快捷固定。原文件没有被删除。");
            else
                QuickActionNotice.Show("自助清理：没有可清理的快捷固定项。已锁定的项目会保留。");
        }

        private static WheelExpansionItem MakeOldest(int total, int count)
        {
            WheelExpansionItem item = Make("oldest", "按时间清理", "#F59E0B", ClockGlyph);
            OldestChoice choice = new OldestChoice();
            choice.Total = total;
            choice.Count = count;
            item.Data = choice;
            item.WheelAdjustable = true;
            item.ArcProgress = total > 0 ? count / (float)total : 0f;
            item.ArcText = count + " 项";
            return item;
        }

        private const string TrashGlyph =
            "<path d='M20 24 H44 L41.5 54 H22.5 Z' fill='#fff'/>" +
            "<path d='M15 22 H49 M26 21 V16 H38 V21' fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'/>" +
            "<path d='M27 32 V45 M37 32 V45' stroke='#EF4444' stroke-width='3' stroke-linecap='round'/>";

        private const string EyeOffGlyph =
            "<path d='M9 32 Q32 10 55 32 Q32 54 9 32 Z' fill='none' stroke='#fff' stroke-width='5' stroke-linejoin='round'/>" +
            "<circle cx='32' cy='32' r='6' fill='#fff'/>" +
            "<path d='M13 13 L51 51' stroke='#fff' stroke-width='6' stroke-linecap='round'/>";

        private const string ClockGlyph =
            "<circle cx='32' cy='32' r='22' fill='none' stroke='#fff' stroke-width='6'/>" +
            "<path d='M32 18 V33 L42 40' fill='none' stroke='#fff' stroke-width='6' stroke-linecap='round' stroke-linejoin='round'/>";

        private const string ShieldGlyph =
            "<path d='M32 9 L53 18 V31 Q53 48 32 56 Q11 48 11 31 V18 Z' fill='#fff'/>" +
            "<path d='M23 31 L29 37 L42 24' fill='none' stroke='#7C3AED' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'/>";

        private const string CheckListGlyph =
            "<rect x='11' y='9' width='42' height='46' rx='7' fill='#fff'/>" +
            "<path d='M18 22 L21 25 L27 18 M18 34 L21 37 L27 30 M32 23 H46 M32 35 H46 M18 46 H46' fill='none' stroke='#0EA5E9' stroke-width='4' stroke-linecap='round' stroke-linejoin='round'/>";

        private static WheelExpansionItem Make(string key, string title, string accent, string glyph)
        {
            WheelExpansionItem item = new WheelExpansionItem();
            item.Title = title;
            item.Data = key;
            item.IconSvg = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64'>" +
                "<rect x='3' y='3' width='58' height='58' rx='16' fill='" + accent + "'/>" + glyph + "</svg>";
            return item;
        }

        private static void ShowLockDialog()
        {
            List<QuickPinStore.Entry> entries = QuickPinStore.Load();
            if (entries.Count == 0)
            {
                QuickActionNotice.Show("自助清理：当前还没有快捷固定项。先把文件或文件夹固定到转盘外圈，再来选择要锁定的项目。");
                return;
            }
            using (Form form = new Form())
            {
                form.Text = "自助清理 · 锁定要保留的项目";
                form.Font = new Font("Microsoft YaHei UI", 10f);
                form.BackColor = Color.FromArgb(248, 250, 252);
                form.ForeColor = Color.FromArgb(15, 23, 42);
                form.StartPosition = FormStartPosition.CenterScreen;
                form.MinimizeBox = false;
                form.MaximizeBox = false;
                form.ShowInTaskbar = true;
                form.TopMost = true;
                form.ClientSize = new Size(720, 500);
                form.MinimumSize = new Size(580, 420);

                Label title = new Label();
                title.Text = "选择要锁定的快捷固定项";
                title.Font = new Font(form.Font.FontFamily, 16f, FontStyle.Bold);
                title.AutoSize = true;
                title.Location = new Point(22, 18);
                form.Controls.Add(title);

                Label hint = new Label();
                hint.Text = "勾选后点击「保存锁定」。被锁定的项目不会被任何清理操作移除。";
                hint.ForeColor = Color.FromArgb(71, 85, 105);
                hint.AutoSize = true;
                hint.Location = new Point(24, 61);
                form.Controls.Add(hint);

                CheckedListBox list = new CheckedListBox();
                list.CheckOnClick = true;
                list.IntegralHeight = false;
                list.BorderStyle = BorderStyle.FixedSingle;
                list.BackColor = Color.White;
                list.ForeColor = Color.FromArgb(30, 41, 59);
                list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
                list.Location = new Point(24, 96);
                list.Size = new Size(672, 324);
                for (int i = 0; i < entries.Count; i++)
                {
                    QuickPinStore.Entry entry = entries[i];
                    string name = Path.GetFileName(entry.Path.TrimEnd('\\', '/'));
                    if (string.IsNullOrEmpty(name)) name = entry.Path;
                    list.Items.Add(name + "    " + entry.Path, entry.Locked);
                }
                form.Controls.Add(list);

                Button selectAll = MakeButton("全选", 24, 442, 88);
                selectAll.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                selectAll.Click += delegate
                {
                    for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true);
                };
                Button clearAll = MakeButton("清空", 120, 442, 88);
                clearAll.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
                clearAll.Click += delegate
                {
                    for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, false);
                };
                Button save = MakeButton("保存锁定", 562, 442, 134);
                save.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                save.BackColor = Color.FromArgb(13, 148, 136);
                save.ForeColor = Color.White;
                save.FlatAppearance.BorderColor = Color.FromArgb(13, 148, 136);
                save.DialogResult = DialogResult.OK;
                Button cancel = MakeButton("取消", 460, 442, 92);
                cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                cancel.DialogResult = DialogResult.Cancel;
                form.Controls.AddRange(new Control[] { selectAll, clearAll, save, cancel });
                form.AcceptButton = save;
                form.CancelButton = cancel;

                if (form.ShowDialog() == DialogResult.OK)
                {
                    List<string> paths = new List<string>();
                    List<bool> states = new List<bool>();
                    List<string> lockedPaths = new List<string>();
                    for (int i = 0; i < entries.Count; i++)
                    {
                        bool locked = list.GetItemChecked(i);
                        paths.Add(entries[i].Path);
                        states.Add(locked);
                        if (locked) lockedPaths.Add(entries[i].Path);
                    }
                    QuickPinStore.SaveLocks(paths, states);
                    QuickActionNotice.Show("自助清理：已保存锁定设置，共锁定 " + lockedPaths.Count + " 项。");
                }
            }
        }

        /// <summary>
        /// Activate runs on the host's worker pool, but WinForms dialogs must be created
        /// and pumped on an STA thread. Keep the dialog there so the wheel UI never joins
        /// or blocks the worker while the user is choosing items to lock.
        /// </summary>
        private static void ShowLockDialogOnStaThread()
        {
            Thread thread = new Thread(delegate()
            {
                try { ShowLockDialog(); }
                catch (Exception ex)
                {
                    AppLog.Error("Quick cleanup lock dialog failed", ex);
                    QuickActionNotice.Show("无法打开锁定列表，请稍后重试。");
                }
            });
            thread.IsBackground = true;
            thread.Name = "Quick cleanup lock dialog";
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private static Button MakeButton(string text, int x, int y, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(width, 38);
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = Color.White;
            b.ForeColor = Color.FromArgb(51, 65, 85);
            b.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            b.UseVisualStyleBackColor = false;
            return b;
        }
    }
}
