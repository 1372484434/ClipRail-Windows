using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClipRail
{
    // The two controls share one drop target. A drop always creates a reference.
    sealed class RailActions : Border
    {
        public const double Right = 17, Top = 30, Span = 44, Tall = 84;
        public RailActions(Line line)
        {
            Width = Span;
            Height = Tall;
            CornerRadius = new CornerRadius(17);
            Background = Frame.Glass();
            BorderBrush = Frame.Edge();
            BorderThickness = new Thickness(1);
            AllowDrop = true;
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(Action("\uE710", Loc.L("New note", "Nueva nota", "新建便签"), () => NoteComposer.Open(line)));
            stack.Children.Add(Action("\uE723", Loc.L("Link originals or drop files here", "Vincula o suelta archivos aquí", "挂载原文件，也可将文件拖到这里"), () => LinkedFiles.Pick(line, false)));
            Child = stack;

            DragOver += (s, e) => {
                e.Effects = DragDropEffects.None;
                if (!Gestures.IsDragging && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    if ((e.AllowedEffects & DragDropEffects.Link) != 0) e.Effects = DragDropEffects.Link;
                    else if ((e.AllowedEffects & DragDropEffects.Copy) != 0) e.Effects = DragDropEffects.Copy;
                }
                BorderBrush = e.Effects != DragDropEffects.None ? Brushes.DodgerBlue : Frame.Edge();
                e.Handled = true;
            };
            DragLeave += delegate { BorderBrush = Frame.Edge(); };
            Drop += (s, e) => {
                BorderBrush = Frame.Edge();
                e.Handled = true;
                e.Effects = DragDropEffects.None;
                if (Gestures.IsDragging) return;
                var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                var allowed = e.AllowedEffects & (DragDropEffects.Link | DragDropEffects.Copy);
                if (files == null || allowed == DragDropEffects.None) return;
                if (LinkedFiles.Add(line, files) > 0)
                    e.Effects = (allowed & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
            };
        }

        static Button Action(string glyph, string title, Action perform)
        {
            var button = new Button { Content = glyph, ToolTip = title, Cursor = Cursors.Hand,
                FontFamily = new FontFamily("Segoe MDL2 Assets"), Foreground = new SolidColorBrush(Color.FromRgb(17, 59, 103)),
                FontSize = 17, Width = 36, Height = 37, BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            AutomationProperties.SetName(button, title);
            button.Click += delegate { perform(); };
            return button;
        }
    }

    // Search only the items on the rail. No saved index or background text scan.
    sealed class RailSearch : Window
    {
        static RailSearch current;
        readonly Line line;
        readonly TextBox query = new TextBox { FontSize = 17, Padding = new Thickness(9), MaxLength = 256 };
        readonly ListBox list = new ListBox { BorderThickness = new Thickness(0), Margin = new Thickness(0, 8, 0, 0) };

        public static void Open(Line line)
        {
            if (current == null)
            {
                current = new RailSearch(line);
                current.Show();
            }
            current.Activate();
            current.query.Focus();
            current.query.SelectAll();
        }

        internal RailSearch(Line line)
        {
            this.line = line;
            Title = Loc.L("Find on ClipRail", "Buscar en ClipRail", "搜索 ClipRail");
            Width = 522; Height = 390; MinWidth = 340; MinHeight = 240;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var root = new DockPanel { Margin = new Thickness(18) };
            var caption = new TextBlock { Text = Loc.L("Notes, links and file names  ·  Enter to copy", "Notas, enlaces y archivos  ·  Intro para copiar", "搜索便签、链接和文件名，按回车复制"), Margin = new Thickness(0,0,0,8) };
            AutomationProperties.SetName(query, caption.Text);
            DockPanel.SetDock(caption, Dock.Top); DockPanel.SetDock(query, Dock.Top);
            root.Children.Add(caption); root.Children.Add(query); root.Children.Add(list);
            Content = root;
            query.TextChanged += delegate { Filter(); };
            list.MouseDoubleClick += delegate { CopySelected(); };
            PreviewKeyDown += (s,e) => {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Enter) CopySelected();
                else if ((e.Key == Key.Down || e.Key == Key.Up) && list.Items.Count > 0)
                {
                    list.SelectedIndex = Math.Min(list.Items.Count-1, Math.Max(0, list.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                    list.ScrollIntoView(list.SelectedItem);
                }
                else return;
                e.Handled = true;
            };
            line.Changed += Filter;
            Closed += delegate { line.Changed -= Filter; if (current == this) current = null; };
            Filter();
        }

        internal static bool Matches(string text, string query)
        {
            return query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                .All(word => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        void Filter()
        {
            list.Items.Clear();
            foreach (var item in line.Items.Where(p => !p.Falling).Reverse())
            {
                if (!item.CanUse) continue;
                string name = System.IO.Path.GetFileName(item.Path);
                string content = item.IsNote ? Notes.Read(item.Path) ?? "" : "";
                if (!Matches(name + "\n" + content, query.Text)) continue;
                string label = content.Length == 0 ? name : content.Replace('\r',' ').Replace('\n',' ').Trim();
                var cell = new TextBlock { Text = label.Length > 156 ? label.Substring(0,156) + "…" : label,
                    TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 15, Padding = new Thickness(6,10,6,10) };
                list.Items.Add(new ListBoxItem { Content = cell, Tag = item.Id, ToolTip = name });
            }
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            else list.Items.Add(new ListBoxItem { Content = Loc.L("No results", "Sin resultados", "暂无匹配的卡片"), IsEnabled = false });
        }

        void CopySelected()
        {
            var match = list.SelectedItem as ListBoxItem;
            if (match == null || !(match.Tag is Guid)) return;
            var id = (Guid)match.Tag;
            Close();
            line.Copy(id);
        }
    }
}
