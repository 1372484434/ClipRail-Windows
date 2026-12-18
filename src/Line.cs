using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;

namespace ClipRail
{
    /// The version of a screenshot shown in the cleanup confirmation.
    internal sealed class InboxEntry
    {
        public readonly string Path;
        readonly long length;
        readonly DateTime created, modified;

        InboxEntry(FileInfo file)
        {
            Path = file.FullName;
            length = file.Length;
            created = file.CreationTimeUtc;
            modified = file.LastWriteTimeUtc;
        }

        internal static InboxEntry Capture(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists ? new InboxEntry(file) : null;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        internal bool Unchanged()
        {
            var now = Capture(Path);
            return now != null && now.length == length && now.created == created && now.modified == modified;
        }

        internal static InboxEntry[] Confirmed(IEnumerable<InboxEntry> snapshot, Func<string, bool> eligible)
        {
            return snapshot.Where(entry => eligible(entry.Path) && entry.Unchanged()).ToArray();
        }
    }

    /// One screenshot hanging on the line.
    class Pegged
    {
        static readonly Random rnd = new Random();

        public readonly Guid Id = Guid.NewGuid();
        /// Changes only when a duplicate capture is folded into its twin.
        public string Path;
        public BitmapSource Thumb;
        public DateTime LastWrite;
        /// Every photo hangs a little crooked, like on a real line.
        public readonly double Tilt = rnd.NextDouble() * 5 - 2.5;
        public bool Falling;
        /// Still flying in from where it was captured; the card waits hidden.
        public bool Flying;
        /// Seconds in a row the file has been missing, as the timer saw it.
        public int MissingTicks;

        string linkedReference;
        public bool IsLinked { get { return linkedReference != null; } }
        public string HistoryEntry { get { return linkedReference ?? Path; } }
        public bool IsNote { get { return IsLinked ? LinkedFiles.IsText(Path) : Notes.IsNote(Path); } }
        public bool IsDocument { get { return IsLinked && LinkedFiles.IsDocument(Path); } }
        public bool IsImage { get { return Line.IsImagePath(Path); } }
        public bool CanUse { get { return IsLinked ? LinkedFiles.CanLink(Path) : Line.CanUseFile(Path); } }
        public string Url { get; private set; }
        public bool IsLink { get { return Url != null; } }
        public int NoteColor;

        public Pegged(string path, BitmapSource thumb, string reference = null)
        {
            Path = path;
            Thumb = thumb;
            linkedReference = reference;
            LastWrite = SafeWriteTime(path);
            if (IsNote) RefreshNote();
        }

        internal void RefreshNote()
        {
            Url = IsLinked ? null : Notes.WebUrl(Notes.Read(Path));
            NoteColor = Notes.ColorOf(Path);
        }

        internal void LinkOriginal(string reference, BitmapSource thumb)
        {
            linkedReference = reference;
            Thumb = thumb;
            LastWrite = SafeWriteTime(Path);
            if (IsNote) RefreshNote();
        }

        public static DateTime SafeWriteTime(string path)
        {
            try { return File.GetLastWriteTimeUtc(path); }
            catch (Exception) { return DateTime.MinValue; }
        }
    }

    /// The line itself: what hangs on it and what you can do with each item.
    /// The files never move. The line is only a view onto them.
    class Line
    {
        public readonly List<Pegged> Items = new List<Pegged>();
        public Guid CopiedId, DraggingId, PressedId, HoverId;
        /// Whether the line has slid down into view.
        public bool Revealed;
        public int MaxItems = 8;

        /// Anything changed: items added, removed, landed or redrawn.
        public event Action Changed;
        /// Every so often a little wind moves the line.
        public event Action Gust;
        /// Called just before a photo starts falling, so the fall can be drawn
        /// over the whole screen.
        public Action<Pegged> OnFall;

        readonly DispatcherTimer gustTimer = new DispatcherTimer();
        readonly DispatcherTimer editTimer = new DispatcherTimer();
        readonly Random rnd = new Random();

        public static readonly string InboxFolder = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ClipRail", "Screenshots");

        // Match the filenames created by ClipboardCatcher and Notes.Create,
        // including UniquePath's optional collision suffix.
        const string Timestamp = @" [0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{6}(?: [1-9][0-9]*)?";
        static readonly Regex CaptureName = new Regex(@"\A(?:Screenshot|Captura|截图)" + Timestamp + @"\.png\z");
        static readonly Regex NoteName = new Regex(@"\A(?:Note|Nota|便签)" + Timestamp + @"\.txt\z");
        static readonly Regex DeviceName = new Regex(
            @"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|\z)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly HashSet<string> ImageTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff" };

        readonly bool persistent;
        bool restoring;

        public Line() : this(true) { }

        // Tests can exercise a complete card lifecycle without touching the real profile.
        internal Line(bool persist)
        {
            persistent = persist;
            if (!persistent) return;
            Restore();
            gustTimer.Tick += delegate
            {
                if (Items.Count > 0 && DraggingId == Guid.Empty && Gust != null) Gust();
                gustTimer.Interval = TimeSpan.FromSeconds(7 + rnd.NextDouble() * 9);
            };
            gustTimer.Interval = TimeSpan.FromSeconds(7 + rnd.NextDouble() * 9);
            gustTimer.Start();

            // Refresh cards when files are edited in another app.
            editTimer.Interval = TimeSpan.FromSeconds(1);
            editTimer.Tick += delegate { PruneSlowly(); ReloadEdited(); };
            editTimer.Start();
        }

        public bool SoundOn
        {
            get { return !Settings.Get("soundOff"); }
            set { Settings.Set("soundOff", !value); }
        }

        public int LiveCount { get { return Items.Count(i => !i.Falling); } }

        public Pegged Find(Guid id) { return Items.FirstOrDefault(i => i.Id == id); }

        void Notify() { if (Changed != null) Changed(); }

        static void After(double seconds, Action action)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            t.Tick += delegate { t.Stop(); action(); };
            t.Start();
        }

        // Hanging and dropping

        public Guid Hang(string path, bool quietly = false, bool flying = false)
        {
            if (!CanUseFile(path)) return Guid.Empty;
            return Attach(path, null, quietly, flying);
        }

        internal Guid Link(string path, bool quietly = false)
        {
            // Do not promote a file already committed to a pending cleanup.
            if (!LinkedFiles.CanLink(path) || (Emptying && InInbox(path))) return Guid.Empty;
            string reference;
            try { reference = LinkedFiles.Protect(path); }
            catch (Exception) { return Guid.Empty; }
            return Attach(path, reference, quietly || !persistent, false);
        }

        Guid Attach(string path, string reference, bool quietly, bool flying)
        {
            var existing = Items.FirstOrDefault(i => !i.Falling && SamePath(i.Path, path));
            if (existing != null && (reference == null || existing.IsLinked)) return Guid.Empty;
            var thumb = LoadThumb(path);
            if (thumb == null) return Guid.Empty;
            if (existing != null)
            {
                // The watcher may have seen this screenshot before its owner
                // explicitly picked it. Upgrade the same card and its history.
                existing.LinkOriginal(reference, thumb);
                Save();
                Notify();
                return existing.Id;
            }
            var item = new Pegged(path, thumb, reference) { Flying = flying };
            Items.Add(item);
            // Prefer an ordinary older card. If every previous card was linked,
            // make room for the new one by taking down the oldest reference.
            while (LiveCount > MaxItems)
            {
                var oldest = Items.FirstOrDefault(i => !i.Falling && !i.IsLinked && i != item)
                    ?? Items.First(i => !i.Falling);
                Drop(oldest.Id, true);
            }
            Save();
            if (!quietly && SoundOn) Sounds.Tink();
            Notify();
            return item.Id;
        }

        /// The capture has reached the line: the real card takes over.
        public void Land(Guid id)
        {
            var item = Find(id);
            if (item == null) return;
            item.Flying = false;
            Notify();
        }

        public void Drop(Guid id, bool quietly = false)
        {
            var item = Find(id);
            if (item == null || item.Falling) return;
            if (OnFall != null) OnFall(item);
            item.Falling = true;
            Save();
            if (!quietly && SoundOn) Sounds.Pop();
            Notify();
            After(0.6, delegate
            {
                Items.Remove(item);
                Notify();
            });
        }

        public void Clear()
        {
            var live = Items.Where(i => !i.Falling).ToList();
            for (int n = 0; n < live.Count; n++)
            {
                var item = live[n];
                bool quiet = n > 0;
                if (n == 0) Drop(item.Id, quiet);
                else After(0.06 * n, delegate { Drop(item.Id, quiet); });
            }
        }

        /// The screenshots caught from the clipboard, on the line or not.
        public static string[] InboxFiles()
        {
            try { return ManagedFolder(InboxFolder) ? Directory.GetFiles(InboxFolder).Where(InInbox).ToArray() : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        public bool IsLinkedPath(string path)
        {
            return Items.Any(i => i.IsLinked && String.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));
        }

        public string[] UnlinkedInboxFiles()
        {
            return InboxFiles().Where(path => !IsLinkedPath(path)).ToArray();
        }

        /// Whether EmptyInbox is still sending files to the Recycle Bin.
        public bool Emptying;

        /// Only recycle unchanged copies from the confirmation. New screenshots
        /// and files linked while the dialog was open are outside that scope.
        public void EmptyInbox(InboxEntry[] snapshot, Action<int> done)
        {
            if (Emptying) return;
            var files = InboxEntry.Confirmed(snapshot, path => !IsLinkedPath(path) && InInbox(path));
            if (files.Length == 0) { if (done != null) done(0); return; }
            Emptying = true;
            if (SoundOn) Sounds.Rustle();
            var ui = Dispatcher.CurrentDispatcher;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (var f in files)
                {
                    if (!InInbox(f.Path) || !f.Unchanged()) continue;
                    // A file open elsewhere gets the shell's own retry or skip dialog.
                    try { FileSystem.DeleteFile(f.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing); }
                    catch (Exception) { }
                }
                int left = files.Count(f => f.Unchanged());
                ui.BeginInvoke(new Action(delegate
                {
                    Emptying = false;
                    // Keep cards for changed or locked files on the line.
                    Prune();
                    if (done != null) done(left);
                }));
            });
        }

        /// Photos whose file was deleted or moved away fall off by themselves.
        public void Prune()
        {
            // File watchers may fire between the temporary rename and replace
            // of a linked file. Let the periodic check handle those cards.
            foreach (var item in Items.Where(i => !i.Falling && !i.IsLinked && !File.Exists(i.Path)).ToList())
                Drop(item.Id, true);
        }

        /// The timer's version of Prune, for files outside the watched folder.
        /// An editor that saves by writing a temporary file and renaming it
        /// over the original leaves a moment with no file; only a file still
        /// missing a second later has really gone.
        void PruneSlowly()
        {
            foreach (var item in Items.Where(i => !i.Falling).ToList())
            {
                if (File.Exists(item.Path)) item.MissingTicks = 0;
                else if (++item.MissingTicks >= 2) Drop(item.Id, true);
            }
        }

        // Actions on one photo

        static BitmapSource LoadThumb(string path)
        {
            if (LinkedFiles.IsText(path)) return Notes.Thumb(path);
            if (LinkedFiles.IsDocument(path)) return LinkedFiles.DocumentThumb(path);
            return Thumbnails.Load(path, 480);
        }

        /// A note in another colour: saved with the note, redrawn at once.
        public void SetNoteColor(Guid id, int color)
        {
            var item = Find(id);
            if (item == null || !item.IsNote || !item.CanUse) return;
            Notes.SetColor(item.Path, color);
            item.NoteColor = Notes.ColorOf(item.Path);
            var thumb = Notes.Thumb(item.Path);
            if (thumb != null) item.Thumb = thumb;
            Notify();
        }

        public void Copy(Guid id) { Copy(id, false); }

        public void Copy(Guid id, bool fileOnly)
        {
            var item = Find(id);
            if (item == null || !item.CanUse) return;
            try
            {
                var data = new DataObject();
                if (item.IsNote && !fileOnly)
                {
                    // A note copies as its text, ready to paste anywhere.
                    string text = Notes.Read(item.Path);
                    if (text == null) throw new IOException();
                    data.SetText(text, TextDataFormat.UnicodeText);
                }
                else
                {
                    if (item.IsImage && !fileOnly)
                    {
                        var full = Thumbnails.Load(item.Path, 0);
                        if (full != null) data.SetImage(full);
                        var png = PngData(item.Path, full);
                        if (png != null) data.SetData("PNG", new MemoryStream(png));
                    }
                    data.SetFileDropList(new StringCollection { item.Path });
                    data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
                }
                ClipboardCatcher.IgnoreNext();
                PutOnClipboard(data);
            }
            catch (Exception)
            {
                System.Media.SystemSounds.Beep.Play();
                return;
            }
            CopiedId = id;
            Notify();
            After(1.2, delegate
            {
                if (CopiedId == id) { CopiedId = Guid.Empty; Notify(); }
            });
        }

        /// Puts the copy on the clipboard, then flushes it so it outlives
        /// ClipRail. Clipboard history and other watchers open the clipboard
        /// the moment it changes, so the flush often loses that race; the
        /// copy is already there by then, so the flush is simply tried again
        /// a little later instead of setting the clipboard again, which would
        /// only start the race over.
        static void PutOnClipboard(DataObject data)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    Clipboard.SetDataObject(data, false);
                    break;
                }
                catch (System.Runtime.InteropServices.COMException)
                {
                    if (attempt >= 9) throw;
                    System.Threading.Thread.Sleep(50);
                }
            }
            FlushLater(data, 0);
        }

        static void FlushLater(DataObject data, int attempt)
        {
            try
            {
                if (Clipboard.IsCurrent(data)) Clipboard.Flush();
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                if (attempt < 10) After(0.1 * (attempt + 1), delegate { FlushLater(data, attempt + 1); });
            }
        }

        public void Open(Guid id)
        {
            var item = Find(id);
            if (item == null || !item.CanUse) return;
            try
            {
                if (item.IsLink && Notes.WebUrl(Notes.Read(item.Path)) == item.Url)
                    Process.Start(new ProcessStartInfo(item.Url) { UseShellExecute = true });
                else if (item.IsNote && item.IsLinked) EditText(item.Path);
                else Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true });
            }
            catch (Exception) { System.Media.SystemSounds.Beep.Play(); }
        }

        static void EditText(string path)
        {
            var editor = Path.Combine(Environment.SystemDirectory, "notepad.exe");
            Process.Start(new ProcessStartInfo(editor, "\"" + path + "\"") { UseShellExecute = false });
        }

        /// Moves the file to the Recycle Bin and takes the photo off the line.
        public void Trash(Guid id)
        {
            var item = Find(id);
            if (item == null || item.Falling || !IsOwn(id)) return;
            try
            {
                if (File.Exists(item.Path))
                    FileSystem.DeleteFile(item.Path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
            catch (Exception ex)
            {
                // Removing the card must still work when Windows cannot recycle
                // an encrypted file. Preserve the file, never permanently delete it.
                Drop(id, true);
                MessageBox.Show(Loc.L(
                    "Taken down. Windows could not recycle the file. The saved copy remains at the path below.",
                    "Retirada de la cuerda. Windows no pudo enviar el archivo a la papelera. La copia sigue en la ruta indicada.",
                    "已取下卡片。Windows 无法将文件移入回收站，副本仍保存在下方路径。")
                    + Environment.NewLine + item.Path + Environment.NewLine + ex.Message,
                    "ClipRail", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            Drop(id, true);
            if (SoundOn) Sounds.Rustle();
        }

        /// Only captures made in ClipRail's own folder are eligible for cleanup.
        public bool IsInInbox(Guid id)
        {
            var item = Find(id);
            return item != null && !item.IsLinked && InInbox(item.Path);
        }

        public static bool InInbox(string path)
        {
            return ManagedPath(path, InboxFolder, CaptureName) && CanUseFile(path);
        }

        static bool ManagedFolder(string folder)
        {
            // A junction at either ClipRail or its child could redirect cleanup.
            return (File.GetAttributes(Path.GetDirectoryName(folder)) & FileAttributes.ReparsePoint) == 0
                && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) == 0;
        }

        static bool ManagedPath(string path, string folder, Regex name)
        {
            try
            {
                return String.Equals(Path.GetDirectoryName(path), folder, StringComparison.OrdinalIgnoreCase)
                    && name.IsMatch(Path.GetFileName(path)) && ManagedFolder(folder);
            }
            catch (Exception) { return false; }
        }

        // History is user-editable. Reject shell targets, relative paths, network
        // shares, alternate streams and disguised executables before any launch.
        internal static bool IsRegularLocalFile(string path)
        {
            try
            {
                if (String.IsNullOrEmpty(path) || path.Length < 4 || path[1] != ':' || path[2] != '\\'
                    || path.IndexOf(':', 2) >= 0 || path != Path.GetFullPath(path)) return false;
                string current = Path.GetPathRoot(path);
                if (new DriveInfo(current).DriveType == DriveType.Network) return false;
                // Check ancestors before looking up their children. Never walk
                // through a junction into a different directory or network share.
                FileAttributes attributes = FileAttributes.Directory;
                foreach (string name in path.Substring(current.Length).Split('\\'))
                {
                    if (DeviceName.IsMatch(name)) return false;
                    current = Path.Combine(current, name);
                    attributes = File.GetAttributes(current);
                    if ((attributes & (FileAttributes.Device | FileAttributes.ReparsePoint)) != 0) return false;
                }
                return (attributes & FileAttributes.Directory) == 0;
            }
            catch (Exception) { return false; }
        }

        internal static bool IsImagePath(string path)
        {
            return ImageTypes.Contains(Path.GetExtension(path));
        }

        internal static bool CanUseFile(string path)
        {
            try
            {
                if (!IsRegularLocalFile(path)) return false;
                string extension = Path.GetExtension(path);
                bool note = extension.Equals(".txt", StringComparison.OrdinalIgnoreCase);
                if (!note && !ImageTypes.Contains(extension)) return false;
                if (note && !ManagedPath(path, Notes.Folder, NoteName)) return false;
                if (!note)
                    using (var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        StepExport.CheckSignature(file, extension);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// The photo hanging from one file now stands for another with the
        /// same picture: the copy ClipRail caught gives way to the one Windows
        /// saved, so a capture is kept once.
        public void Repoint(string from, string to)
        {
            if (!CanUseFile(to) || Notes.IsNote(to)) return;
            var item = Items.FirstOrDefault(i => !i.Falling && !i.IsLinked && i.IsImage && SamePath(i.Path, from));
            if (item == null) return;
            item.Path = to;
            item.LastWrite = Pegged.SafeWriteTime(to);
            Save();
        }

        /// Only an explicit recycle action may remove an app-managed file.
        public bool IsOwn(Guid id)
        {
            var item = Find(id);
            return item != null && !item.IsLinked && (item.IsNote ? CanUseFile(item.Path) : InInbox(item.Path));
        }

        /// Copy to the Desktop and leave both the card and its source in place.
        public void SaveToDesktop(Guid id)
        {
            var item = Find(id);
            if (item == null) return;
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            try
            {
                CopyToFolder(item.Path, desktop, item.IsLinked);
            }
            catch (Exception)
            {
                System.Media.SystemSounds.Beep.Play();
            }
        }

        internal static string CopyToFolder(string source, string folder, bool linked = false)
        {
            if (!(linked ? LinkedFiles.CanLink(source) : CanUseFile(source))) throw new InvalidDataException();
            if (!Directory.Exists(folder)) throw new DirectoryNotFoundException();
            string target = UniquePath(folder, Path.GetFileName(source));
            File.Copy(source, target, false);
            return target;
        }

        public static string UniquePath(string folder, string name)
        {
            string stem = System.IO.Path.GetFileNameWithoutExtension(name);
            string ext = System.IO.Path.GetExtension(name);
            string candidate = System.IO.Path.Combine(folder, name);
            for (int n = 2; File.Exists(candidate) || Directory.Exists(candidate); n++)
                candidate = System.IO.Path.Combine(folder, stem + " " + n + ext);
            return candidate;
        }

        /// External images are edited on a fresh canvas. Saving creates a new
        /// card, and cancelling never writes a file.
        public void Markup(Guid id)
        {
            var item = Find(id);
            if (item == null || !item.CanUse) return;
            if (item.IsNote)
            {
                // Saving in Notepad redraws the note on the line.
                try { EditText(item.Path); }
                catch (Exception) { System.Media.SystemSounds.Beep.Play(); }
                return;
            }
            if (item.IsDocument) { Open(id); return; }
            if (item.IsLinked || !InInbox(item.Path))
            {
                string copy = null;
                try
                {
                    if (ImageEditor.Edit(item.Path, delegate
                    {
                        Directory.CreateDirectory(InboxFolder);
                        if (!ManagedFolder(InboxFolder)) throw new IOException();
                        string name = Loc.L("Screenshot", "Captura", "截图") + " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss") + ".png";
                        copy = UniquePath(InboxFolder, name);
                        return copy;
                    })) Hang(copy);
                }
                catch (Exception) { System.Media.SystemSounds.Beep.Play(); }
                return;
            }
            try { Process.Start("mspaint.exe", "\"" + item.Path + "\""); }
            catch (Exception)
            {
                try { Process.Start(new ProcessStartInfo(item.Path) { UseShellExecute = true, Verb = "edit" }); }
                catch (Exception) { Open(id); }
            }
        }

        public void Reveal(Guid id)
        {
            var item = Find(id);
            if (item == null || !item.CanUse) return;
            try { Process.Start("explorer.exe", "/select,\"" + item.Path + "\""); }
            catch (Exception) { System.Media.SystemSounds.Beep.Play(); }
        }

        internal void ReloadEdited()
        {
            bool changed = false;
            foreach (var item in Items.Where(i => !i.Falling))
            {
                var stamp = Pegged.SafeWriteTime(item.Path);
                if (stamp == item.LastWrite || stamp == DateTime.MinValue || !item.CanUse) continue;
                var thumb = LoadThumb(item.Path);
                if (thumb == null) continue;   // still being written, try next second
                item.LastWrite = stamp;
                item.Thumb = thumb;
                if (item.IsNote) item.RefreshNote();
                changed = true;
            }
            if (changed) Notify();
        }

        // Persistence

        void Save()
        {
            if (!persistent || restoring) return;
            Settings.Pegged = Items.Where(i => !i.Falling).Select(i => i.HistoryEntry).ToArray();
        }

        internal Guid RestoreEntry(string entry)
        {
            if (!LinkedFiles.IsReference(entry)) return Hang(entry, true);
            string path = LinkedFiles.Resolve(entry);
            if (!LinkedFiles.CanLink(path)) return Guid.Empty;
            return Attach(path, entry, true, false);
        }

        void Restore()
        {
            // The line's real capacity is only known once it is on a screen;
            // bring everything back and let the next capture trim it.
            int max = MaxItems;
            MaxItems = int.MaxValue;
            restoring = true;
            try { foreach (var entry in Settings.Pegged) RestoreEntry(entry); }
            finally { MaxItems = max; restoring = false; }
        }

        static bool SamePath(string a, string b)
        {
            return string.Equals(System.IO.Path.GetFullPath(a), System.IO.Path.GetFullPath(b),
                                 StringComparison.OrdinalIgnoreCase);
        }

        static byte[] PngData(string path, BitmapSource full)
        {
            try
            {
                if (System.IO.Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase))
                    return File.ReadAllBytes(path);
                if (full == null) return null;
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(full));
                var ms = new MemoryStream();
                enc.Save(ms);
                return ms.ToArray();
            }
            catch (Exception) { return null; }
        }
    }

    static class Thumbnails
    {
        /// Decodes an image without keeping the file open, so it can still be
        /// moved, dragged into a folder or deleted while it hangs. A maxPixels
        /// of 0 loads it at full size.
        public static BitmapSource Load(string path, int maxPixels)
        {
            try
            {
                byte[] bytes;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length == 0) return null;
                    bytes = new byte[fs.Length];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = fs.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                }
                var size = PixelSize(bytes);
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                img.StreamSource = new MemoryStream(bytes);
                if (maxPixels > 0 && (size.Width > maxPixels || size.Height > maxPixels))
                {
                    if (size.Width >= size.Height) img.DecodePixelWidth = maxPixels;
                    else img.DecodePixelHeight = maxPixels;
                }
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch (Exception) { return null; }
        }

        public static Size PixelSizeOf(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var frame = BitmapFrame.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                    return new Size(frame.PixelWidth, frame.PixelHeight);
                }
            }
            catch (Exception) { return new Size(0, 0); }
        }

        /// Whether two image files hold the same picture. The clipboard copy
        /// and the file Windows saves can differ in encoding and alpha, so
        /// only colour counts, with a little slack for rounding; anything
        /// beyond 0.5% of pixels clearly different is another picture.
        public static bool SamePicture(string a, string b)
        {
            try
            {
                byte[] pa, pb;
                int wa, ha, wb, hb;
                if (!Pixels(a, out pa, out wa, out ha) || !Pixels(b, out pb, out wb, out hb)) return false;
                return SamePixels(pa, wa, ha, pb, wb, hb);
            }
            catch (Exception) { return false; }
        }

        /// A dedicated edited capture keeps its original bitmap in memory for
        /// a few seconds, so a late notification from Pictures\\Screenshots
        /// can still be folded instead of appearing as an unmarked duplicate.
        public static bool SamePicture(BitmapSource image, string path)
        {
            try
            {
                byte[] pa, pb;
                int wa, ha, wb, hb;
                if (!Pixels(image, out pa, out wa, out ha) || !Pixels(path, out pb, out wb, out hb)) return false;
                return SamePixels(pa, wa, ha, pb, wb, hb);
            }
            catch (Exception) { return false; }
        }

        static bool SamePixels(byte[] pa, int wa, int ha, byte[] pb, int wb, int hb)
        {
            if (wa != wb || ha != hb) return false;
            long allowed = (long)wa * ha / 200, differing = 0;
            for (int i = 0; i < pa.Length; i += 4)
            {
                if (Math.Abs(pa[i] - pb[i]) > 8 || Math.Abs(pa[i + 1] - pb[i + 1]) > 8 || Math.Abs(pa[i + 2] - pb[i + 2]) > 8)
                    if (++differing > allowed) return false;
            }
            return true;
        }

        static bool Pixels(string path, out byte[] px, out int w, out int h)
        {
            px = null; w = h = 0;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var frame = BitmapFrame.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var bgr = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgr32, null, 0);
                w = bgr.PixelWidth; h = bgr.PixelHeight;
                px = new byte[w * h * 4];
                bgr.CopyPixels(px, w * 4, 0);
            }
            return true;
        }

        static bool Pixels(BitmapSource image, out byte[] px, out int w, out int h)
        {
            px = null; w = h = 0;
            if (image == null) return false;
            var bgr = new FormatConvertedBitmap(image, System.Windows.Media.PixelFormats.Bgr32, null, 0);
            w = bgr.PixelWidth; h = bgr.PixelHeight;
            px = new byte[w * h * 4];
            bgr.CopyPixels(px, w * 4, 0);
            return true;
        }

        static Size PixelSize(byte[] bytes)
        {
            var frame = BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            return new Size(frame.PixelWidth, frame.PixelHeight);
        }
    }
}
