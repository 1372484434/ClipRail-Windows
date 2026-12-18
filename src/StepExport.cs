using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace ClipRail
{
    internal static class StepExport
    {
        // Keep two-digit filenames so sorting by name always reproduces click order.
        const int MaxSteps = 99;

        internal sealed class ImageChangedException : IOException { }

        public static string[] Export(string parentDirectory, IList<string> orderedPaths, DateTime[] displayedWrites = null)
        {
            if (String.IsNullOrWhiteSpace(parentDirectory))
                throw new ArgumentException("Choose an export folder.", "parentDirectory");
            if (orderedPaths == null) throw new ArgumentNullException("orderedPaths");
            int count = orderedPaths.Count;
            if (count < 1 || count > MaxSteps)
                throw new ArgumentOutOfRangeException("orderedPaths", "Select between 1 and 99 screenshots.");

            if (displayedWrites != null && displayedWrites.Length != count)
                throw new ArgumentException("Each step needs its displayed timestamp.", "displayedWrites");
            string parent = Path.GetFullPath(parentDirectory);
            if (!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
            var sources = new string[count];
            var names = new string[count];
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                string path = orderedPaths[i];
                if (String.IsNullOrWhiteSpace(path))
                    throw new ArgumentException("A screenshot path is empty.", "orderedPaths");
                string source = Path.GetFullPath(path);
                if (!seen.Add(source))
                    throw new ArgumentException("The same screenshot was selected twice.", "orderedPaths");
                if (!File.Exists(source)) throw new FileNotFoundException("Screenshot not found.", source);
                sources[i] = source;
                names[i] = (i + 1).ToString("D2", CultureInfo.InvariantCulture) + Path.GetExtension(source);
            }

            // Build beside the destination. A failed copy never exposes a partial final folder.
            string staging = Path.Combine(parent, ".ClipRail-" + Guid.NewGuid().ToString("N"));
            var created = new List<string>(count);
            Directory.CreateDirectory(staging);
            try
            {
                for (int i = 0; i < count; i++)
                {
                    string target = Path.Combine(staging, names[i]);
                    using (var input = File.Open(sources[i], FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        // Validate and copy through the same handle, without decoding or re-encoding.
                        // Check while the file is open without write or delete sharing.
                        if (displayedWrites != null && File.GetLastWriteTimeUtc(sources[i]) != displayedWrites[i])
                            throw new ImageChangedException();
                        CheckSignature(input, Path.GetExtension(sources[i]));
                        input.Position = 0;
                        using (var output = File.Open(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            created.Add(target);
                            input.CopyTo(output);
                        }
                    }
                }
                return Publish(parent, staging, names);
            }
            catch
            {
                // Only remove files for which CreateNew succeeded. Never delete a directory tree.
                foreach (string file in created)
                {
                    try { File.Delete(file); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                try { Directory.Delete(staging, false); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                throw;
            }
        }

        static string[] Publish(string parent, string staging, string[] names)
        {
            string prefix = "ClipRail-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            for (int n = 1; n <= 1000; n++)
            {
                string suffix = n == 1 ? "" : "-" + n.ToString(CultureInfo.InvariantCulture);
                string folder = Path.Combine(parent, prefix + suffix);
                if (Directory.Exists(folder) || File.Exists(folder)) continue;
                string[] paths = Array.ConvertAll(names, name => Path.Combine(folder, name));
                try
                {
                    // On Windows the rename itself refuses an existing destination, including
                    // a folder another concurrent export just claimed after the checks above.
                    Directory.Move(staging, folder);
                    return paths;
                }
                catch (IOException)
                {
                    if (!Directory.Exists(folder) && !File.Exists(folder)) throw;
                }
            }
            throw new IOException("No free step folder name.");
        }

        internal static void CheckSignature(Stream input, string extension)
        {
            bool valid;
            switch (extension.ToLowerInvariant())
            {
                case ".png": valid = StartsWith(input, 137, 80, 78, 71, 13, 10, 26, 10); break;
                case ".jpg":
                case ".jpeg": valid = StartsWith(input, 0xff, 0xd8, 0xff); break;
                case ".bmp": valid = StartsWith(input, 0x42, 0x4d); break;
                case ".gif": valid = StartsWith(input, 71, 73, 70, 56, 55, 97) ||
                                     StartsWith(input, 71, 73, 70, 56, 57, 97); break;
                case ".tif":
                case ".tiff": valid = StartsWith(input, 0x49, 0x49, 42, 0) ||
                                      StartsWith(input, 0x4d, 0x4d, 0, 42); break;
                default: throw new InvalidDataException("Unsupported screenshot extension.");
            }
            if (!valid) throw new InvalidDataException("Screenshot header does not match its extension.");
        }

        static bool StartsWith(Stream input, params byte[] signature)
        {
            input.Position = 0;
            foreach (byte b in signature) if (input.ReadByte() != b) return false;
            return true;
        }
    }
}
