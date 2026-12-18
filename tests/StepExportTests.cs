using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ClipRail
{
    internal static class StepExportTests
    {
        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "cliprail-steps-" + Guid.NewGuid().ToString("N"));
            string output = Path.Combine(root, "output");
            string other = Path.Combine(root, "other");
            Directory.CreateDirectory(output);
            Directory.CreateDirectory(other);
            try
            {
                // Deliberately unsorted, including two files with the same basename.
                var paths = new[] { "z.png", "a.JPG", "other/z.png", "b.jpeg", "c.bmp", "d.gif", "e.TIF", "f.tiff" };
                var bytes = new byte[][]
                {
                    new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1 },
                    new byte[] { 255, 216, 255, 2 },
                    new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 3 },
                    new byte[] { 255, 216, 255, 4 },
                    new byte[] { 66, 77, 5 },
                    new byte[] { 71, 73, 70, 56, 57, 97, 6 },
                    new byte[] { 73, 73, 42, 0, 7 },
                    new byte[] { 77, 77, 0, 42, 8 }
                };
                for (int i = 0; i < paths.Length; i++)
                {
                    paths[i] = Path.GetFullPath(Path.Combine(root, paths[i]));
                    File.WriteAllBytes(paths[i], bytes[i]);
                }
                CheckFailures(output, paths[0], root);
                var writes = paths.Select(File.GetLastWriteTimeUtc).ToArray();
                writes[2] = writes[2].AddMinutes(-1);
                try
                {
                    StepExport.Export(output, paths, writes);
                    throw new Exception("Exported an image that changed after preview.");
                }
                catch (StepExport.ImageChangedException) { }
                Check(!Directory.EnumerateFileSystemEntries(output).Any(), "Changed image left a partial export.");
                CheckConcurrent(output, paths[0], bytes[0]);

                string[] result = StepExport.Export(output, paths, paths.Select(File.GetLastWriteTimeUtc).ToArray());
                string folder = Path.GetDirectoryName(result[0]);
                Check(Path.GetDirectoryName(folder) == output && Path.GetFileName(folder).StartsWith("ClipRail-"),
                    "Steps must be inside their own folder.");
                string[] names = { "01.png", "02.JPG", "03.png", "04.jpeg", "05.bmp", "06.gif", "07.TIF", "08.tiff" };
                Check(result.SequenceEqual(names.Select(name => Path.Combine(folder, name))), "Wrong step names or order.");
                for (int i = 0; i < paths.Length; i++)
                {
                    Check(File.ReadAllBytes(result[i]).SequenceEqual(bytes[i]), "Step bytes changed or reordered.");
                    Check(File.ReadAllBytes(paths[i]).SequenceEqual(bytes[i]), "Original file changed.");
                }
                Console.WriteLine("PASS: step order, original bytes, changed image detection, validation, cleanup and concurrent exports.");
            }
            finally
            {
                // The fixture has a known depth. Never recursively remove an arbitrary directory.
                foreach (string folder in Directory.GetDirectories(output)) RemoveFixtureFolder(folder);
                RemoveFixtureFolder(output);
                RemoveFixtureFolder(other);
                RemoveFixtureFolder(root);
            }
        }

        static void CheckFailures(string output, string png, string root)
        {
            string bad = Path.Combine(root, "fake.png");
            string unsupported = Path.Combine(root, "screenshot.txt");
            File.WriteAllText(bad, "not an image");
            File.Copy(png, unsupported);
            Reject<ArgumentException>(" ", new[] { png });
            Reject<ArgumentNullException>(output, null);
            Reject<ArgumentException>(output, new string[0]);
            Reject<ArgumentOutOfRangeException>(output, new string[100]);
            Reject<ArgumentException>(output, new[] { png, " " });
            Reject<ArgumentException>(output, new[] { png, Path.Combine(root, ".", "z.png") });
            Reject<ArgumentException>(output, new[] { png, png.ToUpperInvariant() });
            Reject<FileNotFoundException>(output, new[] { png, Path.Combine(root, "missing.jpg") });
            Reject<DirectoryNotFoundException>(Path.Combine(root, "missing"), new[] { png });
            Reject<InvalidDataException>(output, new[] { png, unsupported });
            Reject<InvalidDataException>(output, new[] { png, bad });
            File.WriteAllBytes(bad, new byte[0]);
            Reject<InvalidDataException>(output, new[] { png, bad });
            byte[] mismatched = { 255, 216, 255, 0 };
            File.WriteAllBytes(bad, mismatched);
            Reject<InvalidDataException>(output, new[] { png, bad });
            using (File.Open(bad, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Reject<IOException>(output, new[] { png, bad });
            Check(!Directory.EnumerateFileSystemEntries(output).Any(), "Failed export left a file or folder.");
            Check(File.ReadAllBytes(bad).SequenceEqual(mismatched) && File.Exists(png), "Failure damaged a source file.");
        }

        static void CheckConcurrent(string output, string source, byte[] original)
        {
            string name = "ClipRail-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string reserved = Path.Combine(output, name);
            Directory.CreateDirectory(reserved);
            string sentinel = Path.Combine(reserved, "01.png");
            File.WriteAllText(sentinel, "keep me");
            var files = new string[8];
            Parallel.For(0, files.Length, i => { files[i] = StepExport.Export(output, new[] { source })[0]; });
            Check(files.Distinct(StringComparer.OrdinalIgnoreCase).Count() == files.Length, "Concurrent exports collided.");
            Check(files.All(file => File.ReadAllBytes(file).SequenceEqual(original)), "Concurrent export lost data.");
            Check(File.ReadAllText(sentinel) == "keep me", "Existing destination overwritten.");
            Check(File.ReadAllBytes(source).SequenceEqual(original), "Concurrent export changed an original.");
            Check(!Directory.EnumerateDirectories(output, ".ClipRail-*").Any(), "Staging directory leaked.");
        }

        static void Reject<T>(string parent, IList<string> paths) where T : Exception
        {
            try { StepExport.Export(parent, paths); }
            catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name + " for invalid export.");
        }

        static void RemoveFixtureFolder(string folder)
        {
            foreach (string file in Directory.GetFiles(folder)) File.Delete(file);
            Directory.Delete(folder, false);
        }

        static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }
    }
}
