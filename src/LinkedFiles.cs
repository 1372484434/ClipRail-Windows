using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ClipRail
{
    /// Explicit references to user files. A normal path in the old screenshot
    /// history is never sufficient to opt a text file or document into the line.
    internal static class LinkedFiles
    {
        const string NoteFilter = "*.txt;*.md;*.markdown";
        const string AllFilter = NoteFilter + ";*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff;*.pdf;*.docx;*.xlsx;*.pptx";
        const string Prefix = "cliprail-link-v1:";
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ClipRail.Windows.LinkedFile.v1");

        public static int Pick(Line line, bool notesOnly)
        {
            string patterns = notesOnly ? NoteFilter : AllFilter;
            var picker = new OpenFileDialog
            {
                Title = notesOnly ? Loc.L("Link a text file to Notepad", "Vincular al Bloc de notas", "关联记事本")
                                  : Loc.L("Link original files", "Vincular archivos originales", "挂载原文件"),
                Filter = patterns + "|" + patterns,
                Multiselect = true, CheckFileExists = true, DereferenceLinks = false, RestoreDirectory = true
            };
            if (picker.ShowDialog() != true) return 0;
            int count = Add(line, picker.FileNames, notesOnly);
            if (count < picker.FileNames.Length)
            {
                string reason = Loc.L(
                    "Added {0} of {1}. Files already on the line, unavailable files and unsupported formats are skipped. The line fits {2} cards.",
                    "Se añadieron {0} de {1}. Se omiten los archivos duplicados, no disponibles o no compatibles. Caben {2} tarjetas.",
                    "已挂上 {0}/{1} 个文件。重复、无法访问或格式不支持的文件会被跳过。当前最多可挂 {2} 张卡片。");
                MessageBox.Show(String.Format(reason, count, picker.FileNames.Length, line.MaxItems), "ClipRail",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            return count;
        }

        public static int Add(Line line, IEnumerable<string> paths, bool notesOnly = false)
        {
            int count = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                if (count >= line.MaxItems) break;
                if (!Accepts(path) || (notesOnly && !IsText(path)) || !seen.Add(path)) continue;
                if (line.Link(path, count > 0) != Guid.Empty) count++;
            }
            return count;
        }

        public static bool IsText(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".txt" || ext == ".md" || ext == ".markdown";
        }

        public static bool IsDocument(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".pdf" || ext == ".docx" || ext == ".xlsx" || ext == ".pptx";
        }

        // Cheap enough for DragOver. Recheck the actual file on drop and use.
        public static bool Accepts(string path)
        {
            try
            {
                return !String.IsNullOrWhiteSpace(path) && (IsText(path) || IsDocument(path) || Line.IsImagePath(path));
            }
            catch (ArgumentException) { return false; }
        }

        internal static bool CanLink(string path)
        {
            if (!Accepts(path)) return false;
            if (Line.IsImagePath(path)) return Line.CanUseFile(path);
            if (!Line.IsRegularLocalFile(path)) return false;
            if (IsText(path)) return Notes.Read(path) != null;
            try
            {
                using (var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        byte[] header = new byte[5];
                        return file.Read(header, 0, header.Length) == header.Length && Encoding.ASCII.GetString(header) == "%PDF-";
                    }
                    return IsOfficeFile(file, Path.GetExtension(path).ToLowerInvariant());
                }
            }
            catch (Exception) { return false; }
        }

        // Only the standard, non-macro Office package formats. No file is
        // extracted or handed to an application while making the thumbnail.
        static bool IsOfficeFile(Stream stream, string extension)
        {
            if (stream.ReadByte() != 'P' || stream.ReadByte() != 'K') return false;
            stream.Position = 0;
            string part = extension == ".docx" ? "/word/document.xml" :
                          extension == ".xlsx" ? "/xl/workbook.xml" : "/ppt/presentation.xml";
            string kind = extension == ".docx" ? "wordprocessingml.document" :
                          extension == ".xlsx" ? "spreadsheetml.sheet" : "presentationml.presentation";
            using (var package = Package.Open(stream, FileMode.Open, FileAccess.Read))
            {
                var uri = new Uri(part, UriKind.Relative);
                if (!package.PartExists(uri) || package.GetPart(uri).ContentType !=
                    "application/vnd.openxmlformats-officedocument." + kind + ".main+xml") return false;
                return !package.GetParts().Any(p =>
                    p.Uri.OriginalString.EndsWith("/vbaProject.bin", StringComparison.OrdinalIgnoreCase)
                    || p.ContentType.IndexOf("vbaProject", StringComparison.OrdinalIgnoreCase) >= 0);
            }
        }

        // Store only an authenticated reference, never the linked file's data.
        // DPAPI is scoped to this Windows user. Revalidate both path and format
        // when restoring in case the file at that path has changed.
        internal static string Protect(string path)
        {
            var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(path), Entropy, DataProtectionScope.CurrentUser);
            return Prefix + Convert.ToBase64String(data);
        }

        internal static bool IsReference(string entry)
        {
            return entry != null && entry.StartsWith(Prefix, StringComparison.Ordinal);
        }

        internal static string Resolve(string entry)
        {
            if (!IsReference(entry) || entry.Length > 16384) return null;
            try
            {
                byte[] data = Convert.FromBase64String(entry.Substring(Prefix.Length));
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception) { return null; }
        }

        internal static BitmapSource DocumentThumb(string path)
        {
            string type = Path.GetExtension(path).Substring(1).ToUpperInvariant();
            var accent = new SolidColorBrush(type == "PDF" ? Color.FromRgb(178, 53, 54) :
                type == "XLSX" ? Color.FromRgb(21, 121, 80) :
                type == "PPTX" ? Color.FromRgb(193, 78, 30) : Color.FromRgb(28, 91, 171));
            var panel = new StackPanel { Width = 136, Height = 88, Background = Brushes.White };
            panel.Children.Add(new TextBlock
            {
                Text = type, FontWeight = FontWeights.Bold, FontSize = 11, Foreground = Brushes.White,
                Background = accent, Padding = new Thickness(8, 4, 9, 4), TextAlignment = TextAlignment.Right
            });
            panel.Children.Add(new TextBlock
            {
                Text = Path.GetFileName(path), FontSize = 12, FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(26, 44, 66)), TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(9, 5, 9, 4), MaxHeight = 51
            });
            panel.Measure(new Size(136, 88));
            panel.Arrange(new Rect(0, 0, 136, 88));
            var bitmap = new RenderTargetBitmap(408, 264, 288, 288, PixelFormats.Pbgra32);
            bitmap.Render(panel);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
