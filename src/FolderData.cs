using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>A named collection of saved clips. A secret one masks what it holds and hides it from other clipboard tools.</summary>
    internal class SavedFolder
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Name = "";
        public int Tint;
        public bool Secret;
        public readonly List<ClipItem> Items = new List<ClipItem>();

        public static readonly Color[] Tints =
        {
            Theme.C(0xFFC34D), Theme.C(0x6FB7FF), Theme.C(0x8F7BFF), Theme.C(0xFF7AB6),
            Theme.C(0xFF7A6B), Theme.C(0x5FD79A), Theme.C(0x4FD8D8), Theme.C(0xB9C2D4)
        };

        public Color Color { get { return Tints[((Tint % Tints.Length) + Tints.Length) % Tints.Length]; } }
    }

    /// <summary>
    /// The folders and their copies, kept apart from the history so trimming and clearing never touch them.
    /// The file is encrypted with Windows DPAPI: only this user on this PC can read it.
    /// </summary>
    internal class FolderStore
    {
        const int Version = 1;
        static string FilePath { get { return Path.Combine(Program.DataDir, "folders.bin"); } }
        public static string ImagesDir { get { return Path.Combine(Program.DataDir, "folderImages"); } }

        public readonly List<SavedFolder> Folders = new List<SavedFolder>();

        public IEnumerable<ClipItem> AllItems { get { return Folders.SelectMany(f => f.Items); } }

        public static FolderStore Load()
        {
            var store = new FolderStore();
            if (!File.Exists(FilePath)) return store;
            try
            {
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(FilePath), null, DataProtectionScope.CurrentUser);
                using (var r = new BinaryReader(new MemoryStream(plain), Encoding.UTF8))
                {
                    if (r.ReadInt32() != Version) throw new InvalidDataException("Unknown folders file version");
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        var f = new SavedFolder { Id = r.ReadString(), Name = r.ReadString(), Tint = r.ReadInt32(), Secret = r.ReadBoolean() };
                        for (int k = r.ReadInt32(); k > 0; k--)
                        {
                            ClipItem it = HistoryStore.ReadItem(r, HistoryStore.Version);
                            it.Folder = f;
                            f.Items.Add(it);
                        }
                        store.Folders.Add(f);
                    }
                }
            }
            catch (Exception ex)
            {
                // Keep the unreadable file: the next save would otherwise replace it with an empty one.
                Program.Log(ex);
                try { File.Copy(FilePath, FilePath + "." + DateTime.Now.ToString("yyyyMMddHHmmss") + ".unreadable", true); } catch { }
                store.Folders.Clear();
            }
            return store;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Program.DataDir);
                var memory = new MemoryStream();
                using (var w = new BinaryWriter(memory, Encoding.UTF8))
                {
                    w.Write(Version);
                    w.Write(Folders.Count);
                    foreach (SavedFolder f in Folders)
                    {
                        w.Write(f.Id); w.Write(f.Name); w.Write(f.Tint); w.Write(f.Secret);
                        w.Write(f.Items.Count);
                        foreach (ClipItem it in f.Items) HistoryStore.WriteItem(w, it);
                    }
                }
                string tmp = FilePath + ".tmp";
                File.WriteAllBytes(tmp, ProtectedData.Protect(memory.ToArray(), null, DataProtectionScope.CurrentUser));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Program.Log(ex); }
        }

        /// <summary>Secret folders take text and files only: pictures live on disk as plain PNGs.</summary>
        public static bool Accepts(SavedFolder f, ClipItem it) { return !f.Secret || it.Kind != ClipKind.Image; }

        /// <summary>Puts a copy of a clip in a folder. Returns false if nothing was added.</summary>
        public bool Add(SavedFolder folder, ClipItem source)
        {
            if (source.Folder == folder || !Accepts(folder, source)) return false;
            ClipItem twin = folder.Items.FirstOrDefault(x => x.Hash == source.Hash);
            if (twin != null)
            {
                folder.Items.Remove(twin);
                folder.Items.Insert(0, twin);
                return true;
            }
            var copy = new ClipItem
            {
                Folder = folder,
                Kind = source.Kind, TextKind = source.TextKind, Swatch = source.Swatch,
                Text = source.Text, Html = source.Html, Rtf = source.Rtf,
                Files = (string[])source.Files.Clone(),
                ImageW = source.ImageW, ImageH = source.ImageH,
                Hash = source.Hash, Source = source.Source, Label = source.Label
            };
            if (source.Kind == ClipKind.Image)
            {
                try
                {
                    Directory.CreateDirectory(ImagesDir);
                    copy.ImageFile = copy.Id + ".png";
                    File.Copy(HistoryStore.ImagePath(source), HistoryStore.ImagePath(copy));
                }
                catch (Exception ex) { Program.Log(ex); return false; }
            }
            folder.Items.Insert(0, copy);
            return true;
        }

        public void Remove(ClipItem it)
        {
            if (it.Folder == null) return;
            HistoryStore.DeleteFiles(it);
            it.Folder.Items.Remove(it);
        }

        public void Delete(SavedFolder folder)
        {
            foreach (ClipItem it in folder.Items) HistoryStore.DeleteFiles(it);
            Folders.Remove(folder);
        }
    }

    internal static class SecretClipboard
    {
        /// <summary>The formats password managers set so that clipboard history and cloud sync leave a payload alone.</summary>
        public static DataObject Guard(DataObject d)
        {
            if (d == null) return null;
            d.SetData("ExcludeClipboardContentFromMonitorProcessing", false, new MemoryStream(new byte[4]));
            d.SetData("CanIncludeInClipboardHistory", false, new MemoryStream(new byte[4]));
            d.SetData("CanUploadToCloudClipboard", false, new MemoryStream(new byte[4]));
            return d;
        }
    }
}
