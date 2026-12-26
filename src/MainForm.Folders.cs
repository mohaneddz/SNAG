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
        FolderGrid grid, dock, shelf;
        Rectangle contentArea;
        bool shelfFull;                    // the open folder holds only folders, so they get the whole page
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
            grid = new FolderGrid(FolderStyle.Page) { Visible = false, EmptyHint = "Make one for passwords, links, replies or anything you want to keep." };
            dock = new FolderGrid(FolderStyle.Tray) { Visible = false };
            shelf = new FolderGrid(FolderStyle.Shelf) { Visible = false };
            viewBar.ViewPicked += SwitchView;
            foreach (FolderGrid pane in new[] { grid, shelf })
            {
                pane.Opened += OpenFolder;
                pane.MenuRequested += ShowFolderMenu;
                pane.Moved += MoveFolder;
                pane.Dropped += OnFolderDrop;
            }
            grid.NewRequested += () => PromptNewFolder(null, null);
            dock.Dropped += OnFolderDrop;
            dock.NewRequested += () => PromptNewFolder(null, null);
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
            bool changed = folders != foldersView;
            foldersView = folders;
            openFolder = null;
            folderFilter.Picks.Clear();
            folderFilter.Shelves = Shelves.None;
            ResetClipsView();
            if (GridShowing) grid.PlayEntrance(); else if (changed) list.PlayEntrance();
        }

        void OpenFolder(SavedFolder folder)
        {
            openFolder = folder;
            folderFilter.Picks.Clear();
            folderFilter.Shelves = Shelves.None;
            ResetClipsView();
            shelf.PlayEntrance();
            list.PlayEntrance();
        }

        /// <summary>Up one level.</summary>
        void CloseFolder()
        {
            SavedFolder was = openFolder;
            if (was == null) return;
            openFolder = was.Parent;
            folderFilter.Picks.Clear();
            folderFilter.Shelves = Shelves.None;
            ResetClipsView();
            FolderGrid pane = openFolder == null ? grid : shelf;
            pane.PlayEntrance();
            pane.CloseFrom(was);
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
            shelf.Visible = false;
            shelfFull = false;
            dock.Visible = false;
            if (!clips) return;
            viewBar.SetState(foldersView, ViewActions());
            filters.Visible = !GridShowing;
            filters.SetOptions(FilterSelector.ClipLabels, Filter);
            search.SetPlaceholder(!foldersView ? "Find your stuff..." : openFolder == null ? "Find a folder..." : "Find in " + openFolder.Path + "...");
            tips.SetToolTip(btnAdd, GridShowing ? "New folder (Ctrl+N)" : "New item (Ctrl+N)");
        }

        ViewBar.Chip[] ViewActions()
        {
            if (!foldersView) return new ViewBar.Chip[0];
            if (openFolder == null)
                return new[] { new ViewBar.Chip { Glyph = Glyphs.Add, Text = "New folder", Tip = "New folder (Ctrl+N)", Click = () => PromptNewFolder(null, null) } };
            return new[]
            {
                new ViewBar.Chip { Glyph = Glyphs.ChevronLeft, Tip = "Back to " + (openFolder.Parent == null ? "all folders" : openFolder.Parent.Name) + " (Backspace)", Click = CloseFolder },
                new ViewBar.Chip { Glyph = Glyphs.NewFolder, Tip = "New folder inside (Ctrl+Shift+N)", Click = () => PromptNewFolder(null, openFolder) },
                new ViewBar.Chip { Glyph = Glyphs.Add, Text = "New item", Tip = "New item (Ctrl+N)", Click = CreateSnippet }
            };
        }

        /// <summary>Splits the content area between the subfolders of an open folder and its items.</summary>
        void LayoutContent()
        {
            grid.Bounds = contentArea;
            Rectangle items = contentArea;
            bool shelved = InFolder && shelf.FolderCount > 0;
            shelfFull = shelved && list.Items.Count == 0;
            if (shelved)
            {
                shelf.Bounds = contentArea;
                int height = shelfFull ? contentArea.Height : Math.Min(shelf.PreferredHeight, contentArea.Height * 11 / 20);
                shelf.Height = height;
                items = new Rectangle(contentArea.X, contentArea.Y + height, contentArea.Width, Math.Max(0, contentArea.Height - height));
            }
            shelf.Visible = shelved;
            list.Bounds = items;
            if (OnClips) list.Visible = !GridShowing && !shelfFull;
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

        static bool Matches(SavedFolder folder, string[] terms)
        {
            return terms.All(term => folder.Tree.Any(f =>
                f.Name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                f.Items.Any(it => it.SearchText.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)));
        }

        /// <summary>A search matches folder names and what is inside; secret folders only match by name and label.</summary>
        void RefreshGrid(string[] terms)
        {
            grid.SetFolders(store.Roots.Where(f => Matches(f, terms)).ToList(), terms.Length == 0);
            UpdateBottom();
        }

        // ---------- folders ----------

        void SaveFolders() { store.Save(); }

        void PromptNewFolder(List<ClipItem> contents, SavedFolder parent)
        {
            preview.HidePreview();
            using (var f = new FolderForm(null, parent, appIcon))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                var folder = new SavedFolder { Name = f.NameBox.Text.Trim(), Tint = f.Tint, Icon = f.Mark };
                folder.OwnSecret = f.SecretBox.Checked && !(parent != null && parent.Secret);
                store.Insert(folder, parent);
                SaveFolders();
                RefreshActiveView(true);
                if (contents != null) FileInto(folder, contents);
                else ShowToast("Created " + folder.Name);
            }
        }

        void EditFolder(SavedFolder folder)
        {
            using (var f = new FolderForm(folder, folder.Parent, appIcon))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                folder.Name = f.NameBox.Text.Trim();
                folder.Tint = f.Tint;
                folder.Icon = f.Mark;
                if (folder.Parent == null || !folder.Parent.Secret)
                {
                    if (f.SecretBox.Checked && folder.HasPictures)
                        MessageBox.Show(this, "Move the pictures out first. Secret folders hold text and files only.", "SNAG");
                    else folder.OwnSecret = f.SecretBox.Checked;
                }
                SaveFolders();
                RefreshActiveView(true);
            }
        }

        void DeleteFolder(SavedFolder folder)
        {
            int items = folder.Tree.Sum(f => f.Items.Count), inside = folder.Tree.Count() - 1;
            var holds = new List<string>();
            if (items > 0) holds.Add(items == 1 ? "1 item" : items + " items");
            if (inside > 0) holds.Add(inside == 1 ? "1 folder" : inside + " folders");
            string question = "Delete the folder \"" + folder.Name + "\"" + (holds.Count == 0 ? "?" : " and the " + string.Join(" and ", holds.ToArray()) + " in it? This can't be undone.");
            if (MessageBox.Show(this, question, "SNAG", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK)
                return;
            FolderGrid pane = folder.Parent == null ? grid : shelf;
            // Deleted at once; the animation is only for show and may be cut short by a redraw.
            store.Delete(folder);
            SaveFolders();
            pane.Vanish(folder, () => BeginInvoke((MethodInvoker)delegate { RefreshActiveView(true); }));
        }

        void MoveFolder(SavedFolder folder, int to)
        {
            if (search.Box.TextLength > 0) return;
            List<SavedFolder> siblings = store.ListOf(folder.Parent);
            siblings.Remove(folder);
            siblings.Insert(Math.Max(0, Math.Min(siblings.Count, to)), folder);
            SaveFolders();
        }

        void MoveInto(SavedFolder folder, SavedFolder parent)
        {
            store.Move(folder, parent);
            SaveFolders();
            RefreshActiveView(true);
            ShowToast("Moved " + folder.Name + (parent == null ? " to the top level" : " into " + parent.Name));
        }

        void ShowFolderMenu(SavedFolder folder, Point screen)
        {
            SavedFolder here = InFolder ? openFolder : null;
            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowImageMargin = false };
            if (folder != null)
            {
                AddMenu(m.Items, "Open", "Enter", () => OpenFolder(folder)).Font = Fonts.UiSemi;
                AddMenu(m.Items, "Edit\u2026", "F2", () => EditFolder(folder));
                AddMenu(m.Items, "New folder inside\u2026", null, () => PromptNewFolder(null, folder));
                var targets = store.All.Where(f => FolderStore.CanMove(folder, f)).ToList();
                if (folder.Parent != null || targets.Count > 0)
                {
                    var move = AddMenu(m.Items, "Move folder to", null, null);
                    if (folder.Parent != null) AddMenu(move.DropDownItems, "Top level", null, () => MoveInto(folder, null));
                    foreach (SavedFolder target in targets)
                    {
                        SavedFolder t = target;
                        AddMenu(move.DropDownItems, t.Path.Replace("&", "&&"), null, () => MoveInto(folder, t));
                    }
                }
                AddMenu(m.Items, "Delete folder", "Del", () => DeleteFolder(folder));
                m.Items.Add(new ToolStripSeparator());
            }
            AddMenu(m.Items, "New folder\u2026", here == null ? "Ctrl+N" : "Ctrl+Shift+N", () => PromptNewFolder(null, here));
            m.Closed += (s, e) => BeginInvoke((MethodInvoker)(() => m.Dispose()));
            m.Show(screen);
        }

        // ---------- filing clips ----------

        /// <summary>Adds "Save to folder" (history) or "Move to folder" (saved copies) to a menu.</summary>
        void AddFolderChoices(ToolStripItemCollection into, List<ClipItem> targets)
        {
            SavedFolder from = targets[0].Folder;
            foreach (SavedFolder folder in store.All)
            {
                SavedFolder f = folder;
                if (f == from) continue;
                AddMenu(into, f.Path.Replace("&", "&&") + (f.Secret ? "  (secret)" : ""), null, () => FileInto(f, targets)).Enabled = targets.Any(it => FolderStore.Accepts(f, it));
            }
            if (into.Count > 0) into.Add(new ToolStripSeparator());
            AddMenu(into, "New folder\u2026", null, () => PromptNewFolder(targets, null));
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
            foreach (FolderGrid pane in new[] { dock, grid, shelf })
                if (pane.Visible) pane.Receive(folder);
            ShowToast((historyChanged ? "Moved " : "Saved ") + (taken.Count == 1 ? "" : taken.Count + " items ") + "to " + folder.Name);
        }

        void OnDragStarted(List<ClipItem> its)
        {
            dragging = its;
            preview.HidePreview();
            dockTimer.Stop();
            dock.SetFolders(store.Roots, true);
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
                else PromptNewFolder(copy, null);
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
        bool FolderKeys(Keys key, bool ctrl, bool shift)
        {
            bool searchEmpty = search.Box.TextLength == 0;
            if (OnClips && ctrl && key == Keys.L) { SwitchView(!foldersView); return true; }
            if (OnClips && foldersView && ctrl && shift && key == Keys.N) { PromptNewFolder(null, openFolder); return true; }
            if (InFolder && searchEmpty && (key == Keys.Back || (key == Keys.Escape && list.Selection.Count == 0))) { CloseFolder(); return true; }
            FolderGrid pane = GridShowing ? grid : shelfFull ? shelf : null;
            if (pane == null) return false;
            SavedFolder focused = pane.FocusedFolder;
            switch (key)
            {
                case Keys.Left: if (!searchEmpty) return false; pane.MoveFocus(-1, 0); return true;
                case Keys.Right: if (!searchEmpty) return false; pane.MoveFocus(1, 0); return true;
                case Keys.Up: pane.MoveFocus(0, -1); return true;
                case Keys.Down: pane.MoveFocus(0, 1); return true;
                case Keys.Enter: pane.OpenFocused(); return true;
                case Keys.F2: if (focused != null) EditFolder(focused); return true;
                case Keys.Delete:
                    if (!searchEmpty) return false;
                    if (focused != null) DeleteFolder(focused);
                    return true;
                case Keys.N: if (!ctrl || !GridShowing) return false; PromptNewFolder(null, null); return true;
                case Keys.Tab: return !ctrl && GridShowing;
            }
            return false;
        }
    }
}
