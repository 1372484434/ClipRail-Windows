using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipRail
{
    internal static class OriginalTests
    {
        public static void Run()
        {
            string folder = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "cliprail-original-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(folder);
            string original = Path.Combine(folder, "截图 2026-01-02 030405.png");
            string collision = Path.Combine(folder, "截图 2026-01-02 030405 2.png");
            string directory = Path.Combine(folder, "截图 2026-01-02 030405 3.png");
            string copy = Path.Combine(folder, "截图 2026-01-02 030405 4.png");
            string edited = Path.Combine(folder, "edited.png");
            string executable = original + ".exe";
            string fake = Path.Combine(folder, "fake.png");
            string text = Path.Combine(folder, "Note 2026-01-02 030405.txt");
            try
            {
                byte[] png = Convert.FromBase64String(
                    "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
                File.WriteAllBytes(original, png);
                File.WriteAllBytes(executable, png);
                File.WriteAllText(fake, "MZ");
                File.WriteAllText(text, "Private text");
                var line = new Line(false);
                foreach (string unsafePath in new[] { null, "", executable, fake, text, original + ":file.png",
                    @"\\server\share\photo.png", @"\\?\C:\photo.png", @".\photo.png", @"C:photo.png" })
                {
                    Check(!Line.CanUseFile(unsafePath), "Unsafe history entry accepted.");
                    Check(line.Hang(unsafePath, true) == Guid.Empty, "Unsafe entry added to the line.");
                }

                Guid id = line.Hang(original, true);
                Check(id != Guid.Empty && !line.IsOwn(id), "External image was rejected or marked as owned.");
                line.Repoint(original, executable);
                Check(line.Find(id).Path == original, "Repoint accepted an executable.");
                line.Trash(id);
                Check(line.LiveCount == 1 && File.Exists(original), "External file was recycled.");
                line.Drop(id, true);
                Check(line.LiveCount == 0 && File.ReadAllBytes(original).SequenceEqual(png), "Taking down changed the original.");

                File.WriteAllText(collision, "keep");
                Directory.CreateDirectory(directory);
                Check(Line.CopyToFolder(original, folder) == copy, "Copy failed to skip filename collisions.");
                Check(File.ReadAllText(collision) == "keep" && File.ReadAllBytes(copy).SequenceEqual(png)
                    && File.ReadAllBytes(original).SequenceEqual(png), "Copy changed an existing file.");

                try
                {
                    ImageEditor.SavePng(EditedImage(), original, original);
                    throw new Exception("Editor overwrote an external original.");
                }
                catch (UnauthorizedAccessException) { }
                try
                {
                    ImageEditor.SavePng(EditedImage(), original, collision);
                    throw new Exception("Editor overwrote an unrelated file.");
                }
                catch (IOException) { }
                ImageEditor.SavePng(EditedImage(), original, edited);
                Check(Thumbnails.PixelSizeOf(edited).Width == 2 && File.ReadAllText(collision) == "keep"
                    && File.ReadAllBytes(original).SequenceEqual(png), "Editing a copy failed to preserve the source.");
                Check(Directory.GetFiles(folder, "*.tmp").Length == 0, "Editor left temporary files behind.");
                Console.WriteLine("Original protection and history validation passed.");
            }
            finally
            {
                foreach (string path in new[] { original, executable, text, fake, collision, copy, edited }) File.Delete(path);
                if (Directory.Exists(directory)) Directory.Delete(directory);
                Directory.Delete(folder);
            }
        }

        static PngBitmapEncoder EditedImage()
        {
            var bitmap = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null,
                new byte[] { 0, 0, 255, 255, 0, 255, 0, 255 }, 8);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            return encoder;
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
