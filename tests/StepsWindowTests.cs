using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipRail
{
    static class StepsWindowTests
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }

        static Button Tile(DependencyObject parent, string name)
        {
            var button = parent as Button;
            if (button != null && AutomationProperties.GetName(button).EndsWith(name, StringComparison.Ordinal))
                return button;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var found = Tile(VisualTreeHelper.GetChild(parent, i), name);
                if (found != null) return found;
            }
            return null;
        }

        public static void Run()
        {
            using (var icon = AppIcon.Tray(1.5)) Check(icon.Width > 0, "No tray icon.");
            string root = Path.Combine(Path.GetTempPath(), "cliprail-steps-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            StepsWindow window = null;
            try
            {
                var images = new[] { "a.png", "b.png", "c.png", "d.png" }.Select((name,i) => {
                    string path = Path.Combine(root, name);
                    var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr32, null, new byte[] { (byte)(i*60), 80, 160, 0 }, 4);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bitmap));
                    using (var output = File.Create(path)) png.Save(output);
                    return new Pegged(path, Thumbnails.Load(path, 360));
                }).ToArray();
                window = new StepsWindow(images.Take(3), images[2].Id);
                window.Show();
                window.UpdateLayout();
                var first = Tile(window, "c.png");
                Check(first != null && AutomationProperties.GetName(first).StartsWith("01"), "Initial selection was not marked.");
                var a = Tile(window, "a.png");
                var b = Tile(window, "b.png");
                a.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.Include(images, Guid.Empty);
                Check(window.OrderedPaths.SequenceEqual(new[] { images[2].Path, images[0].Path, images[1].Path }), "New image changed the selection.");
                a.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(AutomationProperties.GetName(b).StartsWith("02"), "Deselect did not close the numbering gap.");
                var copies = StepExport.Export(root, window.OrderedPaths);
                Check(copies.Length == 2 && File.ReadAllBytes(copies[0]).SequenceEqual(File.ReadAllBytes(images[2].Path))
                    && File.ReadAllBytes(copies[1]).SequenceEqual(File.ReadAllBytes(images[1].Path)), "Rendered selection and exported bytes differ.");
                Console.WriteLine("PASS: WPF gallery, click order, renumbering, tray icon, file export.");
            }
            finally
            {
                if (window != null) window.Close();
                Directory.Delete(root, true);
            }
        }
    }
}
