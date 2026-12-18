using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using FilePath = System.IO.Path;

namespace ClipRail
{
    // A stable selection is independent of gallery order and of new captures.
    internal sealed class StepsWindow : Window
    {
        static StepsWindow active;
        static readonly Brush Ink = Paint(22, 39, 63);
        static readonly Brush Muted = Paint(69, 88, 111);
        static readonly Brush Blue = Paint(17, 86, 193);
        static readonly Brush Mist = Paint(240, 245, 251);
        static readonly Brush Stroke = Paint(206, 217, 232);
        readonly WrapPanel gallery = new WrapPanel();
        readonly List<Pegged> order = new List<Pegged>();
        readonly List<Tile> tiles = new List<Tile>();
        readonly TextBlock status = Label("", 13, Muted);
        readonly TextBlock empty = Label(Loc.L("Add local images to start a sequence.", "Añade imágenes locales para empezar.", "从电脑添加几张图片，开始编排步骤。"), 16, Muted);
        readonly Button save, clear, add, copy, browse;
        string[] exported;
        bool busy;

        sealed class Tile
        {
            public Pegged Item;
            public Border Frame;
            public TextBlock Number;
            public DateTime DisplayedWrite;
            public Button Button;
        }

        public static void Open(Line line, Guid first)
        {
            if (active == null)
            {
                active = new StepsWindow(line.Items, first);
                active.Closed += delegate { active = null; };
                active.Show();
            }
            else if (!active.busy)
            {
                active.Include(line.Items, first);
            }
            if (active.WindowState == WindowState.Minimized) active.WindowState = WindowState.Normal;
            active.Activate();
        }

        internal StepsWindow(IEnumerable<Pegged> items, Guid first)
        {
            Title = "ClipRail  /  " + Loc.L("Share in steps", "Compartir por pasos", "按步骤分享");
            Width = 826;
            Height = 562;
            MinWidth = 560;
            MinHeight = 396;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            Background = Brushes.White;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            var root = new DockPanel();
            Content = root;

            var head = new DockPanel { Margin = new Thickness(24, 18, 24, 18) };
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);
            add = ActionButton(Loc.L("+  Add images", "+  Añadir imágenes", "＋  添加图片"), false);
            add.Click += async delegate { await Import(); };
            DockPanel.SetDock(add, Dock.Right);
            head.Children.Add(add);
            var intro = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            var title = Label(Loc.L("Share in steps", "Compartir por pasos", "按步骤分享"), 23, Ink);
            title.FontWeight = FontWeights.Bold;
            intro.Children.Add(title);
            var subtitle = Label(Loc.L("Select images in order. Click again to remove a step.",
                "Elige las imágenes en orden. Vuelve a pulsar para quitar un paso.",
                "按讲解顺序点选图片。再点一次取消，后续编号会自动补齐。"), 14, Muted);
            subtitle.Margin = new Thickness(0, 5, 0, 0);
            intro.Children.Add(subtitle);
            head.Children.Add(intro);

            var foot = new WrapPanel { Margin = new Thickness(18, 0, 20, 17), HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(foot, Dock.Bottom);
            root.Children.Add(foot);
            clear = ActionButton(Loc.L("Clear selection", "Desmarcar", "清空选择"), false);
            clear.Click += delegate { order.Clear(); Refresh(); };
            copy = ActionButton(Loc.L("Copy files", "Copiar archivos", "复制文件"), false);
            copy.Click += delegate {
                try
                {
                    var files = new System.Collections.Specialized.StringCollection();
                    files.AddRange(exported);
                    Clipboard.SetFileDropList(files);
                    status.Text = Loc.L("Files copied. Paste them into another app.", "Archivos copiados. Pégalos en otra aplicación.", "文件已复制，可粘贴到支持文件的应用。");
                }
                catch (Exception) { status.Text = Loc.L("Clipboard busy. Try again.", "Portapapeles ocupado. Inténtalo de nuevo.", "剪贴板正忙，请重试。"); }
            };
            browse = ActionButton(Loc.L("Open folder", "Abrir carpeta", "打开文件夹"), false);
            browse.Click += delegate {
                try { Process.Start("explorer.exe", "\"" + FilePath.GetDirectoryName(exported[0]) + "\""); }
                catch (Exception) { System.Media.SystemSounds.Beep.Play(); }
            };
            save = ActionButton("", true);
            save.Click += async delegate { await Export(); };
            foreach (var button in new[] { clear, browse, copy, save }) foot.Children.Add(button);
            DockPanel.SetDock(status, Dock.Bottom);
            status.Margin = new Thickness(24, 12, 24, 10);
            root.Children.Add(status);

            var stage = new Grid { Background = Mist };
            root.Children.Add(stage);
            gallery.Margin = new Thickness(16, 14, 8, 12);
            stage.Children.Add(new ScrollViewer { Content = gallery, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                                                 HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            empty.VerticalAlignment = VerticalAlignment.Center;
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            stage.Children.Add(empty);
            KeyDown += (s, e) => { if (e.Key == Key.Escape && !busy) Close(); };
            Closing += (s, e) => { e.Cancel = busy; };
            Include(items, first);
        }

        static Brush Paint(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        static TextBlock Label(string text, double size, Brush ink)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = ink, TextWrapping = TextWrapping.Wrap };
        }

        static Button ActionButton(string text, bool primary)
        {
            var button = new Button { Content = text, Padding = new Thickness(14, 7, 14, 7), FontSize = 14,
                Cursor = Cursors.Hand, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 3, 0, 3), BorderBrush = primary ? Blue : Stroke,
                Foreground = Ink, Background = primary ? Paint(184, 221, 255) : Brushes.White };
            return button;
        }

        internal void Include(IEnumerable<Pegged> items, Guid first)
        {
            foreach (var item in items)
            {
                if (item.Falling || !item.IsImage || item.Thumb == null) continue;
                var tile = tiles.FirstOrDefault(t => String.Equals(t.Item.Path, item.Path, StringComparison.OrdinalIgnoreCase));
                if (tile == null)
                {
                    tile = MakeTile(item);
                    tiles.Add(tile);
                    gallery.Children.Add(tile.Button);
                }
                else if (tile.DisplayedWrite != item.LastWrite)
                {
                    // Re-adding a revised file requires a fresh selection.
                    order.Remove(tile.Item);
                    int index = tiles.IndexOf(tile);
                    gallery.Children.RemoveAt(index);
                    tile = MakeTile(item);
                    tiles[index] = tile;
                    gallery.Children.Insert(index, tile.Button);
                }
                if (item.Id == first && order.Count < 99 && !order.Contains(tile.Item)) order.Add(tile.Item);
            }
            Refresh();
        }

        Tile MakeTile(Pegged item)
        {
            string name = FilePath.GetFileName(item.Path);
            var content = new Grid { Width = 164, Height = 128 };
            var pic = new Image { Source = item.Thumb, Stretch = Stretch.Uniform, Margin = new Thickness(3, 3, 3, 27) };
            RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            content.Children.Add(pic);
            var caption = Label(name, 12, Ink);
            caption.TextWrapping = TextWrapping.NoWrap;
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            caption.Margin = new Thickness(7, 0, 7, 5);
            caption.VerticalAlignment = VerticalAlignment.Bottom;
            content.Children.Add(caption);
            var number = Label("", 14, Brushes.White);
            number.FontWeight = FontWeights.Bold;
            number.HorizontalAlignment = HorizontalAlignment.Left;
            number.VerticalAlignment = VerticalAlignment.Top;
            number.Background = Blue;
            number.Padding = new Thickness(7, 3, 7, 3);
            content.Children.Add(number);
            var frame = new Border { BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(5),
                                     Child = content, Background = Brushes.White };
            var button = new Button { Content = frame, Cursor = Cursors.Hand, Padding = new Thickness(2),
                                      BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                                      Margin = new Thickness(6), ToolTip = name };
            button.Click += delegate { Toggle(item); };
            return new Tile { Item = item, Number = number, Frame = frame, Button = button, DisplayedWrite = item.LastWrite };
        }

        internal string[] OrderedPaths { get { return order.Select(p => p.Path).ToArray(); } }

        internal void Toggle(Pegged item)
        {
            if (busy || !tiles.Any(t => t.Item == item)) return;
            if (!order.Remove(item))
            {
                if (order.Count == 99)
                {
                    status.Text = Loc.L("Up to 99 steps.", "Máximo 99 pasos.", "一组最多 99 步。");
                    return;
                }
                order.Add(item);
            }
            Refresh();
        }

        void Refresh()
        {
            exported = null;
            browse.Visibility = copy.Visibility = Visibility.Collapsed;
            save.IsEnabled = clear.IsEnabled = order.Count > 0;
            save.Content = String.Format(Loc.L("Export {0}…", "Exportar {0}…", "导出 {0} 张…"), order.Count);
            status.Text = Loc.L("Numbered copies in a new folder. Originals stay in place. Metadata is retained.",
                "Copias numeradas en otra carpeta. Se conservan originales y metadatos.",
                "新建文件夹并按 01、02… 导出副本，保留图片元数据，原文件不变。");
            empty.Visibility = tiles.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var tile in tiles)
            {
                int step = order.IndexOf(tile.Item) + 1;
                tile.Frame.BorderBrush = step > 0 ? Blue : Stroke;
                tile.Number.Visibility = step > 0 ? Visibility.Visible : Visibility.Collapsed;
                tile.Number.Text = step.ToString("D2");
                AutomationProperties.SetName(tile.Button, (step > 0 ? tile.Number.Text + "  " : "") + FilePath.GetFileName(tile.Item.Path));
            }
        }

        void SetBusy(bool value)
        {
            busy = value;
            IsEnabled = !busy;
        }

        async Task Import()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog {
                Multiselect = true, Filter = "PNG, JPEG, BMP, GIF, TIFF|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
            if (dialog.ShowDialog(this) != true) return;
            var paths = dialog.FileNames;
            SetBusy(true);
            try
            {
                var images = await Task.Run(() => {
                    var list = new List<Tuple<string, BitmapSource, DateTime>>();
                    foreach (string path in paths)
                    {
                        if (!Line.CanUseFile(path)) continue;
                        DateTime stamp = Pegged.SafeWriteTime(path);
                        var thumb = Thumbnails.Load(path, 360);
                        if (thumb != null && stamp == Pegged.SafeWriteTime(path)) list.Add(Tuple.Create(path, thumb, stamp));
                    }
                    return list;
                });
                Include(images.Select(p => new Pegged(p.Item1, p.Item2) { LastWrite = p.Item3 }), Guid.Empty);
                if (images.Count < paths.Length)
                    status.Text = Loc.L("Some images could not be read.", "No se pudieron leer algunas imágenes.", "已跳过无法读取的图片。");
            }
            finally { SetBusy(false); }
        }

        async Task Export()
        {
            if (order.Count == 0 || busy) return;
            string parent;
            using (var dialog = new Forms.FolderBrowserDialog())
            {
                dialog.Description = Loc.L("Choose where to save the new folder", "Elige dónde guardar la carpeta", "选择新文件夹的保存位置");
                if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
                parent = dialog.SelectedPath;
            }
            var paths = OrderedPaths;
            var writes = order.Select(item => tiles.First(t => t.Item == item).DisplayedWrite).ToArray();
            SetBusy(true);
            exported = null;
            browse.Visibility = copy.Visibility = Visibility.Collapsed;
            status.Text = Loc.L("Saving copies…", "Guardando copias…", "正在保存副本…");
            try
            {
                exported = await Task.Run(() => {
                    if (!paths.All(Line.CanUseFile)) throw new IOException();
                    return StepExport.Export(parent, paths, writes);
                });
                status.Text = String.Format(Loc.L("{0} files saved in {1}", "{0} archivos guardados en {1}", "已保存 {0} 张图片到 {1}"), paths.Length, FilePath.GetDirectoryName(exported[0]));
                browse.Visibility = copy.Visibility = Visibility.Visible;
            }
            catch (StepExport.ImageChangedException)
            {
                status.Text = Loc.L("An image changed. Add it again and review the order.",
                    "Una imagen cambió. Añádela de nuevo y comprueba el orden.", "有图片在预览后被改动。请重新添加该图片并确认顺序。");
            }
            catch (Exception)
            {
                exported = null;
                browse.Visibility = copy.Visibility = Visibility.Collapsed;
                status.Text = Loc.L("Export failed. Check the images and folder permissions.", "Comprueba las imágenes y los permisos de la carpeta.", "导出失败，请检查原图是否还在、目标文件夹能否写入。");
            }
            finally { SetBusy(false); }
        }
    }
}
