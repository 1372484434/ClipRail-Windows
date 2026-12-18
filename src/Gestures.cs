using System;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClipRail
{
    /// Click copies, double click opens, press and hold edits. The cross
    /// unpins a card and a drag offers a copy, even on the same drive.
    static class Gestures
    {
        public static bool IsDragging;
        public static bool MenuOpen;
        /// Dismiss passive previews before any click, menu or drag starts.
        public static event Action Interacting;

        /// For controls outside a card's frame, such as its buttons.
        public static void NotifyInteracting()
        {
            if (Interacting != null) Interacting();
        }

        /// How long you hold before the editor opens. Long enough not to fire
        /// on a slow click, short enough to feel deliberate.
        const double HoldSeconds = 0.45;

        public static void Attach(FrameworkElement target, CardView card, Line line)
        {
            Point? down = null;
            bool startedDrag = false, didLongPress = false;
            var hold = new DispatcherTimer { Interval = TimeSpan.FromSeconds(HoldSeconds) };
            Guid id = card.Item.Id;

            target.PreviewMouseDown += delegate
            {
                if (Interacting != null) Interacting();
            };

            Action endPress = delegate
            {
                hold.Stop();
                if (line.PressedId == id) line.PressedId = Guid.Empty;
            };

            hold.Tick += delegate
            {
                hold.Stop();
                if (down == null || startedDrag) return;
                didLongPress = true;
                endPress();
                line.Markup(id);
            };

            target.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                if (card.InCross(e.GetPosition(target)))
                {
                    down = null;
                    line.Drop(id);
                    return;
                }
                if (e.ClickCount == 2)
                {
                    down = null;
                    endPress();
                    line.Open(id);
                    return;
                }
                down = e.GetPosition(target);
                startedDrag = false;
                didLongPress = false;
                line.PressedId = id;
                hold.Start();
                target.CaptureMouse();
            };

            target.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (down == null || startedDrag || didLongPress || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(target);
                if (Math.Abs(p.X - down.Value.X) + Math.Abs(p.Y - down.Value.Y) <= 4) return;
                startedDrag = true;
                endPress();
                target.ReleaseMouseCapture();
                Drag(target, card, line);
                down = null;
            };

            target.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                endPress();
                target.ReleaseMouseCapture();
                if (down != null && !startedDrag && !didLongPress) line.Copy(id);
                down = null;
                didLongPress = false;
            };

            target.LostMouseCapture += delegate { if (!startedDrag) endPress(); };

            target.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                e.Handled = true;
                ShowMenu(target, line, id);
            };
        }

        static void Drag(FrameworkElement source, CardView card, Line line)
        {
            Guid id = card.Item.Id;
            string path = card.Item.Path;
            if (!card.Item.CanUse) { line.Prune(); return; }

            var data = new DataObject();
            data.SetFileDropList(new StringCollection { path });

            // Windows draws no preview for a plain file drag, so a ghost of
            // the photo follows the pointer. It ignores the mouse, so drop
            // targets underneath still see the drag.
            var ghost = new DragGhost(card.Item.Thumb);
            ghost.MoveToCursor();
            ghost.Show();
            GiveFeedbackEventHandler feedback = delegate { ghost.MoveToCursor(); };
            // Feedback only arrives while the pointer is over a drop target;
            // a timer keeps the ghost with the pointer everywhere else.
            var follow = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
            follow.Tick += delegate { ghost.MoveToCursor(); };
            follow.Start();
            Trace.Write("drag start");
            source.GiveFeedback += feedback;

            IsDragging = true;
            line.DraggingId = id;
            DragDropEffects result = DragDropEffects.None;
            try
            {
                result = DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
            }
            catch (Exception) { }
            finally
            {
                source.GiveFeedback -= feedback;
                follow.Stop();
                ghost.Close();
                IsDragging = false;
                line.DraggingId = Guid.Empty;
            }

            Trace.Write("drag end " + result);
            line.Prune();
        }

        static void ShowMenu(FrameworkElement target, Line line, Guid id)
        {
            var card = line.Find(id);
            if (card == null || card.Falling) return;
            var menu = new ContextMenu();
            Action<string, Action> add = (title, action) =>
            {
                var item = new MenuItem { Header = title };
                item.Click += delegate { action(); };
                menu.Items.Add(item);
            };
            bool owned = false;
            if (card.CanUse)
            {
                owned = line.IsOwn(id);
                if (!card.IsDocument)
                    add(card.IsNote ? Loc.L("Copy text", "Copiar texto", "复制全文") : Loc.L("Copy", "Copiar", "复制"), () => line.Copy(id));
                if (card.IsLinked)
                    add(Loc.L("Copy file", "Copiar archivo", "复制文件"), () => line.Copy(id, true));
                if (card.IsImage)
                    add(Loc.L("Share in steps…", "Compartir por pasos…", "按步骤分享…"), () => StepsWindow.Open(line, id));
                if (card.IsNote)
                {
                    if (card.IsLink)
                        add(Loc.L("Open link", "Abrir enlace", "打开链接"), () => line.Open(id));
                    else if (!card.IsLinked)
                        add(Loc.L("Open", "Abrir", "打开"), () => line.Open(id));
                    add(card.IsLinked
                        ? Loc.L("Edit original in Notepad", "Editar original en el Bloc de notas", "用记事本编辑原文件")
                        : Loc.L("Edit in Notepad", "Editar en el Bloc de notas", "用记事本编辑"), () => line.Markup(id));
                }
                else
                {
                    add(Loc.L("Open", "Abrir", "打开"), () => line.Open(id));
                    if (card.IsImage)
                        add(owned ? Loc.L("Edit", "Editar", "编辑") : Loc.L("Edit a copy…", "Editar una copia…", "编辑副本…"),
                            () => line.Markup(id));
                }
                add(Loc.L("Show in Explorer", "Mostrar en el Explorador", "在资源管理器中显示"), () => line.Reveal(id));
                add(Loc.L("Copy to Desktop", "Copiar al Escritorio", "另存副本到桌面"), () => line.SaveToDesktop(id));
                menu.Items.Add(new Separator());
            }
            // A missing or temporarily locked file can still be taken down.
            add(Loc.L("Take down", "Descolgar", "取下"), () => line.Drop(id));
            if (owned)
                add(Loc.L("Move to Recycle Bin", "Mover a la Papelera", "移到回收站"), () => line.Trash(id));

            // The line never takes focus; the menu needs it to close when you
            // click elsewhere.
            var src = PresentationSource.FromVisual(target) as HwndSource;
            if (src != null) Native.SetForegroundWindow(src.Handle);
            MenuOpen = true;
            menu.Closed += delegate { MenuOpen = false; };
            menu.PlacementTarget = target;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        }
    }

    /// The drag preview: the photo in its glass frame, slightly see-through.
    class DragGhost : ScreenWindow
    {
        readonly Size size;

        public DragGhost(System.Windows.Media.Imaging.BitmapSource thumb)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            var card = Frame.CardSize(thumb.PixelWidth, thumb.PixelHeight);
            size = new Size(card.Width * 0.9, card.Height * 0.9);
            var border = new Border
            {
                CornerRadius = new CornerRadius(Frame.Radius), Background = Frame.Glass(), Padding = new Thickness(Frame.Inset),
                BorderBrush = Frame.Edge(), BorderThickness = new Thickness(0.75), Opacity = 0.85,
                Child = new Image { Source = thumb, Stretch = Stretch.Uniform }
            };
            Content = border;
            SourceInitialized += delegate
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                Native.SetExStyle(hwnd, Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE, true);
            };
        }

        public void MoveToCursor()
        {
            var p = Screens.Cursor();
            // Sized for the screen under the pointer, so it changes size as it
            // crosses to a screen with another scale, the way windows do.
            double s = Screens.ScaleAt(new System.Drawing.Point(p.X, p.Y));
            int w = (int)Math.Ceiling(size.Width * s), h = (int)Math.Ceiling(size.Height * s);
            Place(new System.Drawing.Rectangle(p.X - w / 2, p.Y + (int)Math.Round(12 * s), w, h));
        }
    }
}
