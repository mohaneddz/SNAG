using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace SmartClipboard
{
    /// <summary>The Folders side of the clips tab.</summary>
    internal partial class MainForm
    {
        FolderStore store;
        ViewBar viewBar;
        FolderGrid grid, dock;
        readonly Timer dockTimer = new Timer { Interval = 700 };
        readonly FilterState folderFilter = new FilterState();
        SavedFolder openFolder;
        List<ClipItem> dragging;
        bool foldersView;

        bool OnClips { get { return modeBar.Selected == AppMode.Clipboard; } }
        bool GridShowing { get { return OnClips && foldersView && openFolder == null; } }
        bool InFolder { get { return OnClips && foldersView && openFolder != null; } }

        void InitFolders()
        {
            store = FolderStore.Load();
            viewBar = new ViewBar();
            grid = new FolderGrid(false) { Visible = false, EmptyHint = "Make one for passwords, links, replies or anything you want to keep." };
            dock = new FolderGrid(true) { Visible = false };
            viewBar.ViewPicked += SwitchView;
            viewBar.ActionClicked += () => { if (openFolder != null) CloseFolder(); else if (foldersView) PromptNewFolder(null); };
            grid.Opened += OpenFolder;
            grid.NewRequested += () => PromptNewFolder(null);
            grid.MenuRequested += ShowFolderMenu;
            grid.Moved += MoveFolder;
            grid.Dropped += OnFolderDrop;
            dock.Dropped += OnFolderDrop;
            dock.NewRequested += () => PromptNewFolder(null);
            list.AllowDrop = true;
            list.DragEnter += (s, e) => e.Effect = dragging == null && InFolder ? DragDropEffects.Copy : DragDropEffects.None;
            list.DragDrop += (s, e) => { if (dragging == null && InFolder) OnFolderDrop(openFolder, e.Data); };
            list.DragStarted += OnDragStarted;
            list.DragEnded += () => { dragging = null; dockTimer.Start(); };
            dockTimer.Tick += (s, e) => { dockTimer.Stop(); dock.Visible = false; };
        }

        // ---------- switching ----------

        void SwitchView(bool folders)
        {
            if (folders == foldersView && openFolder == null) return;
            if (folders == foldersView) { CloseFolder(); return; }
            foldersView = folders;
            openFolder = null;
            folderFilter.Picks.Clear();
            folderFilter.Shelves = Shelves.None;
            ResetClipsView();
            if (GridShowing) grid.PlayEntrance(); else list.PlayEntrance();
        }

        void OpenFolder(SavedFolder folder)
        {
            openFolder = folder;
            folderFilter.Picks.Clear();
            folderFilter.Shelves = Shelves.None;
            ResetClipsView();
            list.PlayEntrance();
        }

        void CloseFolder()
        {
            SavedFolder was = openFolder;
            if (was == null) return;
            openFolder = null;
            ResetClipsView();
            grid.PlayEntrance();
            grid.CloseFrom(was);
        }

        void ResetClipsView()
        {
            preview.HidePreview();
            hoverTimer.Stop();
            list.ClearSelection();
            list.CursorIndex = -1;
            list.ScrollToFraction(0);
            if (search.Box.TextLength > 0) search.Box.Clear();
            OnModeChanged();
        }

        /// <summary>Shows the right controls for the current tab and view.</summary>
        void SyncClipsViews()
        {
            bool clips = OnClips;
            viewBar.Visible = clips;
            grid.Visible = GridShowing;
            list.Visible = clips && !GridShowing;
            dock.Visible = false;
            if (!clips) return;
            viewBar.SetState(foldersView, !foldersView ? "" : openFolder == null ? "New folder" : "All folders", openFolder == null ? Glyphs.Add : Glyphs.ChevronLeft);
            filters.Visible = !GridShowing;
            filters.SetOptions(FilterSelector.ClipLabels, Filter);
            search.SetPlaceholder(!foldersView ? "Find your stuff..." : openFolder == null ? "Find a folder..." : "Find in this folder...");
            tips.SetToolTip(btnAdd, GridShowing ? "New folder (Ctrl+N)" : "New snippet (Ctrl+N)");
        }

        string ClipsHeadline
        {
            get
            {
                if (!foldersView) return "The Stack.";
                if (openFolder == null) return "The Folders.";
                return openFolder.Name.Length > 14 ? openFolder.Name.Substring(0, 13).TrimEnd() + "\u2026" : openFolder.Name;
            }
        }

        /// <summary>A search in the grid matches folder names and what is inside; secret folders only match by name and label.</summary>
        void RefreshGrid(string[] terms)
        {
            var shown = store.Folders.Where(f => terms.All(term =>
                f.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Items.Any(it => it.SearchText.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0))).ToList();
            grid.SetFolders(shown, terms.Length == 0);
            UpdateBottom();
        }

        // ---------- folders ----------

        void SaveFolders() { store.Save(); }

        SavedFolder PromptNewFolder(List<ClipItem> contents)
        {
            preview.HidePreview();
            using (var f = new FolderForm(null, store.Folders.Count % SavedFolder.Tints.Length, appIcon))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return null;
                var folder = new SavedFolder { Name = f.NameBox.Text.Trim(), Tint = f.Tint, Secret = f.SecretBox.Checked };
                store.Folders.Add(folder);
                SaveFolders();
                RefreshActiveView(true);
                if (contents != null) FileInto(folder, contents);
                else ShowToast("Created " + folder.Name);
                return folder;
            }
        }

        void EditFolder(SavedFolder folder)
        {
            using (var f = new FolderForm(folder, folder.Tint, appIcon))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                folder.Name = f.NameBox.Text.Trim();
                folder.Tint = f.Tint;
                if (f.SecretBox.Checked && folder.Items.Any(it => it.Kind == ClipKind.Image))
                    MessageBox.Show(this, "Move the pictures out first. Secret folders hold text and files only.", "SNAG");
                else folder.Secret = f.SecretBox.Checked;
                SaveFolders();
                RefreshActiveView(true);
            }
        }

        void DeleteFolder(SavedFolder folder)
        {
            int n = folder.Items.Count;
            if (MessageBox.Show(this, "Delete the folder \"" + folder.Name + "\"" + (n == 0 ? "?" : " and the " + (n == 1 ? "item" : n + " items") + " in it? This can't be undone."),
                    "SNAG", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                return;
            // Deleted at once; the animation is only for show and may be cut short by a redraw.
            store.Delete(folder);
            SaveFolders();
            grid.Vanish(folder, () => BeginInvoke((MethodInvoker)delegate { RefreshActiveView(true); }));
        }

        void MoveFolder(SavedFolder folder, int to)
        {
            if (search.Box.TextLength > 0) return;
            store.Folders.Remove(folder);
            store.Folders.Insert(Math.Max(0, Math.Min(store.Folders.Count, to)), folder);
            SaveFolders();
        }

        void ShowFolderMenu(SavedFolder folder, Point screen)
        {
            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowImageMargin = false };
            if (folder != null)
            {
                AddMenu(m.Items, "Open", "Enter", () => OpenFolder(folder)).Font = Fonts.UiSemi;
                AddMenu(m.Items, "Edit\u2026", "F2", () => EditFolder(folder));
                AddMenu(m.Items, "Delete folder", "Del", () => DeleteFolder(folder));
                m.Items.Add(new ToolStripSeparator());
            }
            AddMenu(m.Items, "New folder\u2026", "Ctrl+N", () => PromptNewFolder(null));
            m.Closed += (s, e) => BeginInvoke((MethodInvoker)(() => m.Dispose()));
            m.Show(screen);
        }

        // ---------- filing clips ----------

        /// <summary>Adds "Save to folder" (history) or "Move to folder" (saved copies) to a menu.</summary>
        void AddFolderChoices(ToolStripItemCollection into, List<ClipItem> targets)
        {
            SavedFolder from = targets[0].Folder;
            foreach (SavedFolder folder in store.Folders)
            {
                SavedFolder f = folder;
                if (f == from) continue;
                AddMenu(into, f.Name.Replace("&", "&&") + (f.Secret ? "  (secret)" : ""), null, () => FileInto(f, targets)).Enabled = targets.Any(it => FolderStore.Accepts(f, it));
            }
            if (into.Count > 0) into.Add(new ToolStripSeparator());
            AddMenu(into, "New folder\u2026", null, () => PromptNewFolder(targets));
        }

        void ShowFolderChoices(List<ClipItem> targets, Point screen)
        {
            if (targets.Count == 0) return;
            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowImageMargin = false };
            AddFolderChoices(m.Items, targets);
            m.Closed += (s, e) => BeginInvoke((MethodInvoker)(() => m.Dispose()));
            m.Show(screen);
        }

        /// <summary>
        /// History items are copied into the folder and saved ones are moved. Into a secret folder they are always
        /// moved, so no readable copy stays behind in the history.
        /// </summary>
        void FileInto(SavedFolder folder, List<ClipItem> targets)
        {
            var taken = new List<ClipItem>();
            bool historyChanged = false;
            foreach (ClipItem it in targets.AsEnumerable().Reverse().ToList())
            {
                if (!store.Add(folder, it)) continue;
                taken.Add(it);
                if (it.Folder != null) store.Remove(it);
                else if (folder.Secret)
                {
                    items.Remove(it);
                    HistoryStore.DeleteFiles(it);
                    historyChanged = true;
                }
            }
            if (taken.Count == 0)
            {
                ShowToast(targets.All(it => !FolderStore.Accepts(folder, it)) ? "Secret folders hold text and files only" : "Already in " + folder.Name, false);
                return;
            }
            SaveFolders();
            if (historyChanged) HistoryStore.Save(items, settings.PersistHistory);
            list.ClearSelection();
            RefreshActiveView(true);
            FolderGrid target = dock.Visible ? dock : grid.Visible ? grid : null;
            if (target != null) target.Receive(folder);
            ShowToast((historyChanged ? "Moved " : "Saved ") + (taken.Count == 1 ? "" : taken.Count + " items ") + "to " + folder.Name);
        }

        void OnDragStarted(List<ClipItem> its)
        {
            dragging = its;
            preview.HidePreview();
            dockTimer.Stop();
            dock.SetFolders(store.Folders, true);
            int height = S(124);
            dock.SetBounds(0, footer.Top - height, ClientSize.Width, height);
            dock.Visible = true;
            dock.BringToFront();
            dock.PlayEntrance();
        }

        /// <summary>A clip dragged from the list, or anything dragged in from another app.</summary>
        void OnFolderDrop(SavedFolder folder, IDataObject data)
        {
            List<ClipItem> dropped = dragging;
            if (dropped == null)
            {
                ClipItem read = null;
                try { read = ClipData.Read(data, settings); } catch (Exception ex) { Program.Log(ex); }
                if (read == null) return;
                read.Source = "Dropped";
                if (read.Kind == ClipKind.Image) { AddItem(read); read = items.FirstOrDefault(x => x.Hash == read.Hash); }
                if (read == null) return;
                dropped = new List<ClipItem> { read };
            }
            var copy = new List<ClipItem>(dropped);
            // Filing redraws the list and may open a dialog, so let the drag finish first.
            BeginInvoke((MethodInvoker)delegate
            {
                if (folder != null) FileInto(folder, copy);
                else PromptNewFolder(copy);
            });
        }

        bool ConfirmDeleteSaved(List<ClipItem> saved)
        {
            string what = saved.Count == 1 ? "this item" : saved.Count + " items";
            return MessageBox.Show(this, "Delete " + what + " from " + saved[0].Folder.Name + "? This can't be undone.", "SNAG",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;
        }

        // ---------- keyboard ----------

        /// <summary>Keys that mean something else in the folder views. Returns true when handled.</summary>
        bool FolderKeys(Keys key, bool ctrl)
        {
            bool searchEmpty = search.Box.TextLength == 0;
            if (OnClips && ctrl && key == Keys.L) { SwitchView(!foldersView); return true; }
            if (InFolder && searchEmpty && (key == Keys.Back || (key == Keys.Escape && list.Selection.Count == 0))) { CloseFolder(); return true; }
            if (!GridShowing) return false;
            switch (key)
            {
                case Keys.Left: if (!searchEmpty) return false; grid.MoveFocus(-1, 0); return true;
                case Keys.Right: if (!searchEmpty) return false; grid.MoveFocus(1, 0); return true;
                case Keys.Up: grid.MoveFocus(0, -1); return true;
                case Keys.Down: grid.MoveFocus(0, 1); return true;
                case Keys.Enter: grid.OpenFocused(); return true;
                case Keys.F2: if (grid.FocusedFolder != null) EditFolder(grid.FocusedFolder); return true;
                case Keys.Delete:
                    if (!searchEmpty) return false;
                    if (grid.FocusedFolder != null) DeleteFolder(grid.FocusedFolder);
                    return true;
                case Keys.N: if (!ctrl) return false; PromptNewFolder(null); return true;
                case Keys.PageUp:
                case Keys.PageDown:
                case Keys.Tab: return key == Keys.Tab && !ctrl;
            }
            return false;
        }
    }
}
