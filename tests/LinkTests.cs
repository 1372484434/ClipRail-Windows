using System;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Text;

namespace ClipRail
{
    internal static class LinkTests
    {
        public static void Run()
        {
            CheckComposer();
            CheckUrls();
            string dir = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "ClipRail-links-" + Guid.NewGuid().ToString("N")));
            Directory.CreateDirectory(dir);
            try
            {
                CheckNotes(dir);
                CheckFiles(dir);
                Console.WriteLine("PASS: note composer, linked files, protected history, edit refresh and URL detection.");
            }
            finally
            {
                foreach (string file in Directory.GetFiles(dir)) File.Delete(file);
                Directory.Delete(dir);
            }
        }

        static void CheckComposer()
        {
            string received = null;
            var composer = new NoteComposer((text, paper) => { received = text; return true; });
            try
            {
                Check(!composer.TryCommit("") && !composer.TryCommit("   \r\n\t") && received == null, "Blank note accepted.");
                const string sample = "  ClipRail 测试\r\n第二行  ";
                Check(composer.TryCommit(sample) && received == sample, "Composer changed the text.");
            }
            finally { composer.Close(); }
        }

        static void CheckUrls()
        {
            Check(Notes.WebUrl(" https://example.org/path?q=1 ") == "https://example.org/path?q=1", "HTTPS link missed.");
            Check(Notes.WebUrl("http://example.org/") != null, "HTTP link missed.");
            foreach (var text in new[] { null, "", "file:///C:/app.exe", "data:text/html,foo", "javascript:alert(1)",
                "ms-settings:privacy", "https://user:secret@example.org", "https://example.org/ two",
                "https://example.org/\r\nhello", @"https://example.org\file", "https://example.org/\u202E" })
                Check(Notes.WebUrl(text) == null, "Non-web text was treated as a link.");
        }

        static void CheckNotes(string dir)
        {
            var line = new Line(false);
            string path = Path.Combine(dir, "项目清单.md");
            string txt = Path.Combine(dir, "empty.txt");
            string markdown = Path.Combine(dir, "Readme.markdown");
            File.WriteAllText(path, "第一版", new UTF8Encoding(false));
            File.WriteAllText(txt, "");
            File.WriteAllText(markdown, "UTF-16", Encoding.Unicode);
            Check(line.RestoreEntry(path) == Guid.Empty, "Plain history opted an external text file into the line.");
            Check(LinkedFiles.Add(line, new[] { path, txt, path, markdown }, true) == 3, "Text linking or deduplication failed.");
            var note = line.Items.Single(i => i.Path == path);
            Check(note.IsNote && note.IsLinked && !line.IsOwn(note.Id) && !note.IsImage && !note.IsLink, "Wrong linked note type.");
            Check(Notes.Read(markdown) == "UTF-16", "Unicode file was not read correctly.");
            string entry = note.HistoryEntry;
            Check(entry != path && !entry.Contains(path), "Original path stored in plaintext.");
            var restored = new Line(false);
            Guid id = restored.RestoreEntry(entry);
            Check(id != Guid.Empty && restored.Find(id).Path == path && restored.Find(id).IsLinked, "Could not restore the link.");
            int middle = entry.Length / 2;
            string bad = entry.Substring(0, middle) + (entry[middle] == 'A' ? 'B' : 'A') + entry.Substring(middle + 1);
            Check(new Line(false).RestoreEntry(bad) == Guid.Empty, "Tampered reference accepted.");

            var previous = note.Thumb;
            const string update = "https://example.org/";
            File.WriteAllText(path, update);
            File.SetLastWriteTimeUtc(path, note.LastWrite.AddSeconds(3));
            line.ReloadEdited();
            Check(note.Thumb != previous && !note.IsLink && Notes.Read(path) == update, "External save did not refresh safely.");
            line.Trash(note.Id);
            Check(line.LiveCount == 3 && File.Exists(path), "Linked note was recycled.");
            string copy = Line.CopyToFolder(path, dir, true);
            Check(copy != path && File.ReadAllText(copy) == update, "Could not save a copy of the note.");
            line.Drop(note.Id, true);
            Check(File.ReadAllText(path) == update && line.LiveCount == 2, "Taking down changed the original.");
            File.WriteAllBytes(path, new byte[] { 77, 90, 0, 0, 1 });
            Check(!restored.Find(id).CanUse && new Line(false).RestoreEntry(entry) == Guid.Empty, "Replaced binary text was read.");
        }

        static void CheckFiles(string dir)
        {
            var line = new Line(false);
            string pdf = Path.Combine(dir, "report.pdf");
            string image = Path.Combine(dir, "image.png");
            string docx = Path.Combine(dir, "report.docx");
            string macro = Path.Combine(dir, "macro.docx");
            string executable = Path.Combine(dir, "report.pdf.exe");
            string fake = Path.Combine(dir, "fake.pdf");
            File.WriteAllText(pdf, "%PDF-1.4\n%%EOF", Encoding.ASCII);
            File.WriteAllBytes(image, Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII="));
            WriteOfficePackage(docx, false);
            WriteOfficePackage(macro, true);
            File.Copy(pdf, executable);
            File.WriteAllText(fake, "MZ");
            string[] files = { pdf, image, docx };
            Check(LinkedFiles.Add(line, files, true) == 0, "Notepad accepted a document.");
            Guid watched = line.Hang(image, true);
            Check(watched != Guid.Empty && !line.IsLinkedPath(image), "Watcher fixture was already linked.");
            Check(LinkedFiles.Add(line, files) == 3, "Document or image rejected.");
            Check(line.LiveCount == 3 && line.IsLinkedPath(image) && line.Find(watched).IsLinked,
                "Re-linking a watched image did not upgrade the original card.");
            string systemCopy = Path.Combine(dir, "system-copy.png");
            File.Copy(image, systemCopy);
            line.Repoint(image, systemCopy);
            Check(line.Find(watched).Path == image, "A linked capture was repointed.");
            Check(line.Items.Count(i => i.IsImage) == 1 && line.Items.Count(i => i.IsDocument) == 2, "Wrong document classification.");
            foreach (var file in new[] { executable, fake, macro, image + ":stream.png", @"\\server\share\sample.md",
                @"\\?\C:\file.txt", @"C:\NUL.txt", @"C:\COM1.md", "bad.lnk" })
                Check(!LinkedFiles.CanLink(file), "Unsupported reference accepted.");
            Check(new Line(false).RestoreEntry(LinkedFiles.Protect(executable)) == Guid.Empty, "Executable restored.");
            var limited = new Line(false) { MaxItems = 2 };
            Guid first = limited.Link(pdf);
            Guid ordinary = limited.Hang(image, true);
            limited.Link(docx);
            Check(!limited.Find(first).Falling && limited.Find(ordinary).Falling, "An ordinary card should leave before a linked one.");
            limited.Link(image);
            Check(limited.LiveCount == 2 && limited.Find(first).Falling && File.Exists(pdf),
                "A full line of links should release the oldest card and keep its file.");
            foreach (var card in line.Items.ToArray())
            {
                Check(card.IsLinked && !line.IsOwn(card.Id) && !card.IsNote, "Linked document considered managed.");
                line.Trash(card.Id);
                line.Drop(card.Id, true);
                Check(File.Exists(card.Path), "A linked document was removed.");
            }
        }

        static void WriteOfficePackage(string path, bool macro)
        {
            using (var package = Package.Open(path, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                var part = package.CreatePart(new Uri("/word/document.xml", UriKind.Relative),
                    "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml");
                using (var writer = new StreamWriter(part.GetStream())) writer.Write("<document />");
                if (macro)
                {
                    var project = package.CreatePart(new Uri("/word/vbaProject.bin", UriKind.Relative), "application/vnd.ms-office.vbaProject");
                    using (var stream = project.GetStream()) stream.WriteByte(0);
                }
            }
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }
    }
}
