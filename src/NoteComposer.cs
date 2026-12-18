using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ClipRail
{
    internal sealed class NoteComposer : Window
    {
        static NoteComposer active;
        readonly Func<string, int, bool> commit;
        readonly TextBox editor;
        readonly Button save;
        readonly TextBlock error;
        int color;

        public static bool Open(Line line)
        {
            if (active != null)
            {
                if (active.WindowState == WindowState.Minimized) active.WindowState = WindowState.Normal;
                active.Activate();
                active.editor.Focus();
                return false;
            }
            active = new NoteComposer(delegate(string text, int paper)
            {
                string path = Notes.Create(text);
                if (paper != 0) Notes.SetColor(path, paper);
                return line.Hang(path) != Guid.Empty;
            });
            try { return active.ShowDialog() == true; }
            finally { active = null; }
        }

        internal NoteComposer(Func<string, int, bool> commit)
        {
            this.commit = commit;
            string heading = Loc.L("New note", "Nueva nota", "新建便签");
            Title = "ClipRail  /  " + heading;
            Width = 458; Height = 326;
            MinWidth = 420; MinHeight = 260;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            Background = Brushes.White;
            UseLayoutRounding = true;
            var ink = new SolidColorBrush(Color.FromRgb(22, 39, 63));
            var root = new DockPanel { Margin = new Thickness(18, 14, 18, 16) };
            Content = root;

            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);
            var choices = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(choices, Dock.Right);
            head.Children.Add(choices);
            head.Children.Add(new TextBlock { Text = heading, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = ink });

            var foot = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);
            save = new Button
            {
                Content = Loc.L("Hang note", "Colgar nota", "挂上便签"), IsEnabled = false,
                Padding = new Thickness(16, 6, 16, 6), Foreground = ink,
                Background = new SolidColorBrush(Color.FromRgb(184, 221, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(130, 184, 241)), FontWeight = FontWeights.SemiBold
            };
            DockPanel.SetDock(save, Dock.Right);
            foot.Children.Add(save);
            var cancel = new Button
            {
                Content = Loc.L("Cancel", "Cancelar", "取消"), IsCancel = true, Background = Brushes.White,
                Foreground = ink, Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 9, 0),
                BorderBrush = new SolidColorBrush(Color.FromRgb(206, 217, 232))
            };
            DockPanel.SetDock(cancel, Dock.Right);
            foot.Children.Add(cancel);
            foot.Children.Add(new TextBlock { Text = "Ctrl + Enter", Foreground = Brushes.SlateGray, VerticalAlignment = VerticalAlignment.Center });

            error = new TextBlock { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
            DockPanel.SetDock(error, Dock.Bottom);
            root.Children.Add(error);
            var paperArea = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(13) };
            root.Children.Add(paperArea);
            var sheet = new Grid();
            paperArea.Child = sheet;
            editor = new TextBox
            {
                FontSize = 16, Foreground = ink, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            AutomationProperties.SetName(editor, heading);
            sheet.Children.Add(editor);
            var placeholder = new TextBlock
            {
                Text = Loc.L("Write a thought, task or web address…", "Escribe una idea, tarea o enlace…", "写下想法、待办或网址…"),
                FontSize = 16, Margin = new Thickness(2, 1, 2, 1), Foreground = Brushes.DimGray, IsHitTestVisible = false
            };
            sheet.Children.Add(placeholder);

            string[] labels = { Loc.L("Yellow", "Amarillo", "黄色"), Loc.L("Blue", "Azul", "蓝色"),
                Loc.L("Pink", "Rosa", "粉色"), Loc.L("Grey", "Gris", "灰色") };
            for (int i = 0; i < Notes.ColorCount; i++)
            {
                int index = i;
                var choice = new RadioButton
                {
                    GroupName = "paper", ToolTip = labels[i], Margin = new Thickness(6, 0, 0, 0),
                    Content = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8),
                        Background = new SolidColorBrush(Notes.Swatch(index)) }
                };
                AutomationProperties.SetName(choice, labels[i]);
                choice.Checked += delegate
                {
                    color = index;
                    paperArea.Background = new SolidColorBrush(Notes.Paper(index));
                };
                choices.Children.Add(choice);
                choice.IsChecked = index == 0;
            }

            editor.TextChanged += delegate
            {
                save.IsEnabled = !String.IsNullOrWhiteSpace(editor.Text);
                placeholder.Visibility = editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                error.Visibility = Visibility.Collapsed;
            };
            save.Click += delegate { Submit(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control) return;
                e.Handled = true;
                if (!e.IsRepeat) Submit();
            };
            Loaded += delegate { editor.Focus(); };
        }

        internal bool TryCommit(string text)
        {
            return !String.IsNullOrWhiteSpace(text) && text.IndexOf('\0') < 0 && commit(text, color);
        }

        void Submit()
        {
            if (!save.IsEnabled) { editor.Focus(); return; }
            try
            {
                if (TryCommit(editor.Text)) { DialogResult = true; return; }
            }
            catch (Exception) { }
            error.Text = Loc.L("Could not save the note. Your text is still here.",
                "No se pudo guardar la nota. Se ha conservado el texto.", "便签保存失败，输入的文字已保留。");
            error.Visibility = Visibility.Visible;
            editor.Focus();
        }
    }
}
