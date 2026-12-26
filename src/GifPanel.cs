using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace SmartClipboard
{
    internal class GifEntry : IDisposable
    {
        public string Title;
        public string PreviewUrl;
        public string FullUrl;
        public string LocalPath;
        public bool IsLocal;
        public bool Loading, Failed, Disposed;
        /// <summary>Only exists while the GIF is on or near the screen.</summary>
        public GifPlayer Player;
        byte[] downloaded;

        /// <summary>The GIF file itself. Local ones are read again each time; downloads are kept.</summary>
        public byte[] ReadBytes()
        {
            if (IsLocal) return File.ReadAllBytes(LocalPath);
            if (downloaded != null) return downloaded;
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "SmartClipboard/1.0";
                return downloaded = wc.DownloadData(PreviewUrl);
            }
        }

        public void ReleasePlayer()
        {
            if (Player != null) Player.Dispose();
            Player = null;
        }

        public void Dispose()
        {
            Disposed = true;
            ReleasePlayer();
        }
    }

    /// <summary>GIFs picker supporting local GIF library + online search (Tenor, GIPHY, KLIPY).</summary>
    internal class GifPanel : FlatControl
    {
        public event Action<string> PasteFileRequested;
        public event Action<string> CopyFileRequested;
        public event Action<string> PasteUrlRequested;
        public event Action<string> CopyUrlRequested;
        public event Action OpenSettingsRequested;
        public event Action<string> ToastRequested;
        public event Action<GifEntry, Rectangle> ZoomChanged;

        public static readonly string[] FilterLabels = { "All", "Online", "Local" };

        readonly AppSettings settings;
        readonly List<GifEntry> entries = new List<GifEntry>();
        readonly Timer animTimer = new Timer { Interval = 15 };
        readonly Timer searchDebounce = new Timer { Interval = 450 };

        string pendingQuery = "";
        bool wantFavs, wantOnline = true, wantLocal = true;
        int requestVersion;
        int scrollY, maxScroll, hoverIndex = -1, hoverBtn = -1;
        int cols = 2, cellW = 160, cellH = 104, gap = 8, padX = 8;
        bool loadingOnline, draggingThumb, zooming;
        int dragStartY, dragStartScroll, holdIndex = -1;
        readonly Timer holdTimer = new Timer { Interval = 210 };
        string statusMsg = "", raisedHint;

        Rectangle btnAddR, btnFolderR, btnApiR;

        public static string LocalGifsDir { get { return Path.Combine(Program.DataDir, "gifs"); } }
        static string CacheDir { get { return Path.Combine(Path.GetTempPath(), "SmartClipboard", "gifs"); } }
        int TopBarHeight { get { return S(34); } }
        
        /// <summary>Status or usage line, shown by the footer.</summary>
        public string Hint
        {
            get { return entries.Count == 0 ? "" : !string.IsNullOrEmpty(statusMsg) ? statusMsg : (ClickPastes ? "Click a GIF to paste" : "Click a GIF to copy") + "  \u00B7  Right-click for more"; }
        }
        public event Action HintChanged;

        public readonly Toast Toast;
        public int ItemCount { get { return entries.Count; } }

        public GifPanel(AppSettings settings)
        {
            this.settings = settings;
            Toast = new Toast(this);
            Cursor = Cursors.Default;
            animTimer.Tick += (s, e) => AdvanceFrames();
            searchDebounce.Tick += (s, e) =>
            {
                searchDebounce.Stop();
                ReloadNow();
            };
            holdTimer.Tick += (s, e) =>
            {
                holdTimer.Stop();
                if (holdIndex >= 0 && holdIndex < entries.Count)
                {
                    zooming = true;
                    Capture = true;
                    if (ZoomChanged != null) ZoomChanged(entries[holdIndex], RectangleToScreen(CellRect(holdIndex)));
                }
            };
        }

        /// <summary>Plays GIFs only while they can be seen; leaving the tab or hiding the window frees them.</summary>
        public void SetActive(bool active)
        {
            animTimer.Enabled = active;
            if (!active) foreach (GifEntry e in entries) e.ReleasePlayer();
        }

        void AdvanceFrames()
        {
            if (!Visible) return;
            int top = TopBarHeight, margin = (Height - top) / 2;
            var size = new Size(cellW, cellH);
            for (int i = 0; i < entries.Count; i++)
            {
                GifEntry e = entries[i];
                Rectangle r = CellRect(i);
                bool seen = r.Bottom > top && r.Top < Height, near = r.Bottom > top - margin && r.Top < Height + margin;
                if (!near)
                {
                    if (r.Bottom < top - margin * 2 || r.Top > Height + margin * 2) e.ReleasePlayer();
                    continue;
                }
                if (e.Player == null) { LoadPlayer(e); continue; }
                if (!seen && e.Player.Frame != null) continue; // first frame is ready for when it scrolls in
                if (!e.Player.Advance(size) || !seen) continue;
                Invalidate(Rectangle.Intersect(r, new Rectangle(0, top, Width, Height - top)));
                Update(); // one cell at a time: Windows would merge several into one area and every GIF inside it would be redrawn
            }
        }

        public void RefreshGifs(string query, FilterState filter, bool immediate)
        {
            pendingQuery = (query ?? "").Trim();
            wantFavs = filter.Has(Shelves.Starred);
            wantOnline = filter.Picks.Count == 0 || filter.IsPicked(1);
            wantLocal = filter.Picks.Count == 0 || filter.IsPicked(2);
            searchDebounce.Stop();
            if (immediate) ReloadNow();
            else searchDebounce.Start();
        }

        public void ReloadNow()
        {
            int ver = ++requestVersion;
            ClearEntries();
            scrollY = 0;
            hoverIndex = -1;

            bool hasKey = !string.IsNullOrWhiteSpace(settings.GifApiKey);

            if (wantFavs)
            {
                loadingOnline = false;
                LoadFavoriteGifs(pendingQuery);
                statusMsg = entries.Count == 0 ? "No favorite GIFs yet — right-click any GIF to favorite" : "";
            }
            else
            {
                if (wantLocal) LoadLocalGifs(pendingQuery);

                if (wantOnline && hasKey)
                {
                    loadingOnline = true;
                    statusMsg = string.IsNullOrEmpty(pendingQuery) ? "Loading trending GIFs…" : "Searching GIFs…";
                    string q = pendingQuery;
                    string provider = (string.IsNullOrEmpty(settings.GifProvider) || settings.GifProvider == "Tenor") ? "KLIPY" : settings.GifProvider;
                    string key = settings.GifApiKey.Trim();
                    ThreadPool.QueueUserWorkItem(_ => FetchOnline(ver, provider, key, q));
                }
                else
                {
                    loadingOnline = false;
                    if (wantOnline && !hasKey)
                        statusMsg = entries.Count > 0
                            ? "Showing local GIFs  ·  Add a free KLIPY or GIPHY key in Settings"
                            : "Add a free KLIPY or GIPHY API key in Settings, or click + Add GIF";
                    else
                        statusMsg = entries.Count == 0 ? "No local GIFs yet — click + Add GIF to add some" : "";
                }
            }

            RecalcLayout();
            Invalidate();
        }

        void ClearEntries()
        {
            foreach (var e in entries) e.Dispose();
            entries.Clear();
        }

        static string GifFavKey(GifEntry e)
        {
            return e.IsLocal ? e.LocalPath : e.FullUrl;
        }

        void LoadFavoriteGifs(string query)
        {
            foreach (string key in ExtrasData.GetFavorites("gif"))
            {
                if (string.IsNullOrEmpty(key)) continue;
                bool isUrl = key.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || key.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                if (isUrl ? !wantOnline : !wantLocal || !File.Exists(key)) continue;
                string title = isUrl ? "Favorite GIF" : Path.GetFileNameWithoutExtension(key);
                if (!string.IsNullOrEmpty(query) && title.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var entry = isUrl
                    ? new GifEntry { Title = title, PreviewUrl = key, FullUrl = key, IsLocal = false }
                    : new GifEntry { Title = title, LocalPath = key, IsLocal = true };
                entries.Add(entry);
            }
        }

        void LoadLocalGifs(string query)
        {
            try
            {
                if (!Directory.Exists(LocalGifsDir)) return;
                var files = Directory.GetFiles(LocalGifsDir, "*.gif");
                Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                foreach (string f in files)
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    if (!string.IsNullOrEmpty(query) && name.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var entry = new GifEntry { Title = name, LocalPath = f, IsLocal = true };
                    entries.Add(entry);
                }
            }
            catch { }
        }

        void FetchOnline(int ver, string provider, string key, string query)
        {
            var fetched = new List<GifEntry>();
            string error = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                string url = BuildApiUrl(provider, key, query);
                string json;
                using (var wc = new WebClient())
                {
                    wc.Encoding = Encoding.UTF8;
                    wc.Headers[HttpRequestHeader.UserAgent] = "SmartClipboard/1.0";
                    json = wc.DownloadString(url);
                }
                fetched = ParseApiResults(provider, json);
            }
            catch (Exception ex)
            {
                error = "GIF search error: " + ex.Message;
            }

            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (ver != requestVersion || IsDisposed) return;
                    loadingOnline = false;
                    if (error != null)
                    {
                        statusMsg = error;
                    }
                    else
                    {
                        foreach (var e in fetched)
                        {
                            entries.Add(e);
                        }
                        statusMsg = entries.Count == 0 ? "No GIFs found for \"" + query + "\"" : "";
                    }
                    RecalcLayout();
                    Invalidate();
                });
            }
            catch { }
        }

        static string BuildApiUrl(string provider, string key, string query)
        {
            string ek = Uri.EscapeDataString(key);
            string eq = Uri.EscapeDataString(query ?? "");
            if (string.Equals(provider, "GIPHY", StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrEmpty(eq)
                    ? "https://api.giphy.com/v1/gifs/trending?api_key=" + ek + "&limit=24&rating=pg-13"
                    : "https://api.giphy.com/v1/gifs/search?api_key=" + ek + "&q=" + eq + "&limit=24&rating=pg-13";
            }
            // Default: KLIPY
            return string.IsNullOrEmpty(eq)
                ? "https://api.klipy.com/api/v1/" + ek + "/gifs/trending?per_page=24"
                : "https://api.klipy.com/api/v1/" + ek + "/gifs/search?q=" + eq + "&per_page=24";
        }

        static List<GifEntry> ParseApiResults(string provider, string json)
        {
            var list = new List<GifEntry>();
            if (string.IsNullOrEmpty(json)) return list;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var rx = new Regex("https:\\\\/\\\\/[^\"\\s]+?\\.gif(?:\\?[^\"\\s]*)?|https://[^\"\\s]+?\\.gif(?:\\?[^\"\\s]*)?", RegexOptions.IgnoreCase);
            var matches = rx.Matches(json);

            var urls = new List<string>();
            foreach (Match m in matches)
            {
                string u = m.Value.Replace("\\/", "/");
                if (seen.Add(u)) urls.Add(u);
            }

            if (string.Equals(provider, "GIPHY", StringComparison.OrdinalIgnoreCase))
            {
                var previews = urls.Where(u => u.IndexOf("200w.gif", StringComparison.OrdinalIgnoreCase) >= 0 || u.IndexOf("200.gif", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                var source = previews.Count > 0 ? previews : urls;
                foreach (string u in source.Take(24))
                    list.Add(new GifEntry { Title = "GIPHY GIF", PreviewUrl = u, FullUrl = u });
            }
            else
            {
                // KLIPY returns hd/md/sm/xs variants per GIF; deduplicate by parent folder / prefer sm or md for crisp preview
                var smUrls = urls.Where(u => u.IndexOf("/sm/", StringComparison.OrdinalIgnoreCase) >= 0 || u.IndexOf("_sm.", StringComparison.OrdinalIgnoreCase) >= 0 || u.IndexOf("/md/", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                var source = smUrls.Count > 0 ? smUrls : urls;
                foreach (string u in source.Take(24))
                    list.Add(new GifEntry { Title = "KLIPY GIF", PreviewUrl = u, FullUrl = u });
            }
            return list;
        }

        void LoadPlayer(GifEntry entry)
        {
            if (entry.Loading || entry.Failed) return;
            entry.Loading = true;
            int radius = S(13);
            Color backdrop = Theme.Current.Surface;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                GifPlayer player = null;
                try { player = new GifPlayer(entry.ReadBytes(), radius, true, backdrop); }
                catch (Exception ex) { Program.Log(ex); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        entry.Loading = false;
                        entry.Failed = player == null;
                        if (player != null && (entry.Disposed || IsDisposed || !animTimer.Enabled)) player.Dispose();
                        else entry.Player = player;
                        if (entry.Failed) Invalidate();
                    });
                }
                catch (InvalidOperationException) { if (player != null) player.Dispose(); } // the window closed meanwhile
            });
        }

        bool ClickPastes { get { return settings.ClickAction == ClickAction.Paste; } }

        /// <summary>Copies or pastes the GIF as a file, downloading it first when it is online (falls back to its URL).</summary>
        void ActivateEntry(GifEntry entry, bool paste)
        {
            if (entry == null) return;
            Action<string> onFile = paste ? PasteFileRequested : CopyFileRequested;
            Action<string> onUrl = paste ? PasteUrlRequested : CopyUrlRequested;
            if (entry.IsLocal && File.Exists(entry.LocalPath))
            {
                if (onFile != null) onFile(entry.LocalPath);
                return;
            }
            if (string.IsNullOrEmpty(entry.FullUrl)) return;
            if (ToastRequested != null) ToastRequested("Downloading GIF…");
            string url = entry.FullUrl;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string cached = DownloadToCache(url);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (cached != null)
                        {
                            if (onFile != null) onFile(cached);
                        }
                        else if (onUrl != null)
                        {
                            onUrl(url);
                        }
                    });
                }
                catch { }
            });
        }

        static string DownloadToCache(string url)
        {
            try
            {
                Directory.CreateDirectory(CacheDir);
                string file = Path.Combine(CacheDir, ClipItem.Md5(url) + ".gif");
                if (File.Exists(file) && new FileInfo(file).Length > 0) return file;
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | SecurityProtocolType.Tls12;
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "SmartClipboard/1.0";
                    wc.DownloadFile(url, file);
                }
                return file;
            }
            catch { return null; }
        }

        public void PromptAddGif() { AddLocalGifsDialog(); }

        void AddLocalGifsDialog()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Add GIFs to Smart Clipboard",
                Filter = "GIF animations|*.gif",
                Multiselect = true
            })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    Directory.CreateDirectory(LocalGifsDir);
                    int added = 0;
                    foreach (string src in dlg.FileNames)
                    {
                        string dst = Path.Combine(LocalGifsDir, Path.GetFileName(src));
                        File.Copy(src, dst, true);
                        added++;
                    }
                    if (added > 0)
                    {
                        ReloadNow();
                        if (ToastRequested != null) ToastRequested(added == 1 ? "Added 1 GIF" : "Added " + added + " GIFs");
                    }
                }
                catch { }
            }
        }

        void OpenGifsFolder()
        {
            try
            {
                Directory.CreateDirectory(LocalGifsDir);
                Process.Start("explorer.exe", "\"" + LocalGifsDir + "\"");
            }
            catch { }
        }

        void ShowEntryMenu(GifEntry entry, Point screen)
        {
            var m = new ContextMenuStrip { Font = Fonts.Ui, ShowImageMargin = false };
            var pasteItem = new ToolStripMenuItem("Paste GIF file") { Font = Fonts.UiSemi };
            pasteItem.Click += (s, e) => ActivateEntry(entry, true);
            m.Items.Add(pasteItem);

            var copyItem = new ToolStripMenuItem("Copy GIF file");
            copyItem.Click += (s, e) => ActivateEntry(entry, false);
            m.Items.Add(copyItem);

            string favKey = GifFavKey(entry);
            bool isFav = ExtrasData.IsFavorite("gif", favKey);
            var favItem = new ToolStripMenuItem(isFav ? "Remove from favorites" : "Add to favorites");
            favItem.Click += (s, e) =>
            {
                bool added = ExtrasData.ToggleFavorite("gif", favKey);
                if (ToastRequested != null) ToastRequested(added ? "Added GIF to favorites" : "Removed from favorites");
                if (wantFavs) ReloadNow(); else Invalidate();
            };
            m.Items.Add(favItem);

            if (!entry.IsLocal && !string.IsNullOrEmpty(entry.FullUrl))
            {
                var pasteUrl = new ToolStripMenuItem("Paste GIF URL");
                pasteUrl.Click += (s, e) => { if (PasteUrlRequested != null) PasteUrlRequested(entry.FullUrl); };
                m.Items.Add(pasteUrl);

                var copyUrl = new ToolStripMenuItem("Copy GIF URL");
                copyUrl.Click += (s, e) => { if (CopyUrlRequested != null) CopyUrlRequested(entry.FullUrl); };
                m.Items.Add(copyUrl);

                var saveLocal = new ToolStripMenuItem("Save to Local GIFs");
                saveLocal.Click += (s, e) =>
                {
                    string url = entry.FullUrl;
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        string cached = DownloadToCache(url);
                        if (cached != null)
                        {
                            try
                            {
                                Directory.CreateDirectory(LocalGifsDir);
                                string dst = Path.Combine(LocalGifsDir, "gif-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".gif");
                                File.Copy(cached, dst, true);
                                BeginInvoke((MethodInvoker)delegate
                                {
                                    if (ToastRequested != null) ToastRequested("Saved to Local GIFs");
                                    if (wantLocal && !wantFavs) ReloadNow();
                                });
                            }
                            catch { }
                        }
                    });
                };
                m.Items.Add(saveLocal);
            }
            else if (entry.IsLocal && File.Exists(entry.LocalPath))
            {
                var del = new ToolStripMenuItem("Delete local GIF");
                del.Click += (s, e) =>
                {
                    try { File.Delete(entry.LocalPath); ReloadNow(); } catch { }
                };
                m.Items.Add(del);
            }
            m.Items.Add(new ToolStripSeparator());
            var openF = new ToolStripMenuItem("Open GIFs folder");
            openF.Click += (s, e) => OpenGifsFolder();
            m.Items.Add(openF);
            m.Closed += (s, e) => BeginInvoke((MethodInvoker)(() => m.Dispose()));
            m.Show(screen);
        }

        // ---------- Layout & Input ----------

        void RecalcLayout()
        {
            if (Hint != raisedHint) { raisedHint = Hint; if (HintChanged != null) HintChanged(); }
            int barW = S(6);
            padX = S(14);
            int availW = Math.Max(S(120), Width - padX * 2 - barW);
            gap = S(8);
            cols = Math.Max(availW >= S(460) ? 3 : 2, availW / S(250));
            cellW = (availW - gap * (cols - 1)) / cols;
            cellH = Math.Max(S(100), (int)(cellW * 0.62f));

            int rows = cols > 0 ? (entries.Count + cols - 1) / cols : 0;
            int contentH = S(8) + rows * (cellH + gap);
            int viewH = Math.Max(1, Height - TopBarHeight);
            maxScroll = Math.Max(0, contentH - viewH);
            if (scrollY > maxScroll) scrollY = maxScroll;
            if (scrollY < 0) scrollY = 0;

            int bh = S(26), by = S(4);
            btnAddR = new Rectangle(padX, by, S(82), bh);
            btnFolderR = new Rectangle(btnAddR.Right + S(6), by, S(78), bh);
            btnApiR = new Rectangle(Math.Max(btnFolderR.Right + S(6), Width - padX - S(92)), by, S(92), bh);
        }

        Rectangle CellRect(int index)
        {
            int r = index / cols;
            int c = index % cols;
            int x = padX + c * (cellW + gap);
            int y = TopBarHeight + S(4) + r * (cellH + gap) - scrollY;
            return new Rectangle(x, y, cellW, cellH);
        }

        int HitTest(Point pt)
        {
            if (pt.Y < TopBarHeight || pt.Y >= Height) return -1;
            int x = pt.X - padX;
            int y = pt.Y - TopBarHeight - S(4) + scrollY;
            if (x < 0 || y < 0) return -1;
            int strideX = cellW + gap, strideY = cellH + gap;
            int c = x / strideX, r = y / strideY;
            if (c < 0 || c >= cols) return -1;
            if (x % strideX > cellW || y % strideY > cellH) return -1;
            int idx = r * cols + c;
            return (idx >= 0 && idx < entries.Count) ? idx : -1;
        }

        int HitButton(Point pt)
        {
            if (btnAddR.Contains(pt)) return 0;
            if (btnFolderR.Contains(pt)) return 1;
            if (btnApiR.Contains(pt)) return 2;
            return -1;
        }

        Rectangle ThumbRect()
        {
            int viewH = Math.Max(1, Height - TopBarHeight);
            if (maxScroll <= 0) return Rectangle.Empty;
            int totalH = viewH + maxScroll;
            int th = Math.Max(S(26), (int)((long)viewH * viewH / totalH));
            int ty = TopBarHeight + (int)((long)scrollY * (viewH - th) / maxScroll);
            return new Rectangle(Width - S(10), ty + S(2), S(4), Math.Max(S(16), th - S(4)));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalcLayout();
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (maxScroll <= 0) return;
            int delta = (int)Math.Round(-e.Delta / 120f * S(60)); // touchpads send fractions of a notch
            int next = Math.Max(0, Math.Min(maxScroll, scrollY + delta));
            if (next != scrollY) { scrollY = next; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && maxScroll > 0 && e.X >= Width - S(16) && e.Y >= TopBarHeight)
            {
                draggingThumb = true;
                dragStartY = e.Y;
                dragStartScroll = scrollY;
                Capture = true;
                return;
            }
            if (e.Button == MouseButtons.Left)
            {
                int idx = HitTest(e.Location);
                if (idx >= 0)
                {
                    holdIndex = idx;
                    zooming = false;
                    holdTimer.Stop();
                    holdTimer.Start();
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingThumb)
            {
                int viewH = Math.Max(1, Height - TopBarHeight);
                Rectangle tr = ThumbRect();
                int track = Math.Max(1, viewH - tr.Height);
                scrollY = Math.Max(0, Math.Min(maxScroll, dragStartScroll + (int)((long)(e.Y - dragStartY) * maxScroll / track)));
                Invalidate();
                return;
            }
            if (zooming)
            {
                int idx = HitTest(e.Location);
                if (idx >= 0 && idx < entries.Count && idx != holdIndex)
                {
                    holdIndex = idx;
                    hoverIndex = idx;
                    Invalidate();
                    if (ZoomChanged != null) ZoomChanged(entries[idx], RectangleToScreen(CellRect(idx)));
                }
                return;
            }
            int hb = HitButton(e.Location);
            int hi = hb >= 0 ? -1 : HitTest(e.Location);
            Cursor = (hb >= 0 || hi >= 0) ? Cursors.Hand : Cursors.Default;
            if (hb != hoverBtn || hi != hoverIndex) { hoverBtn = hb; hoverIndex = hi; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverBtn != -1 || hoverIndex != -1) { hoverBtn = -1; hoverIndex = -1; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            holdTimer.Stop();
            if (zooming)
            {
                zooming = false;
                Capture = false;
                holdIndex = -1;
                if (ZoomChanged != null) ZoomChanged(null, Rectangle.Empty);
                return;
            }
            holdIndex = -1;
            if (draggingThumb) { draggingThumb = false; Capture = false; return; }
            int hb = HitButton(e.Location);
            if (hb >= 0 && e.Button == MouseButtons.Left)
            {
                if (hb == 0) AddLocalGifsDialog();
                else if (hb == 1) OpenGifsFolder();
                else if (hb == 2 && OpenSettingsRequested != null) OpenSettingsRequested();
                return;
            }
            int idx = HitTest(e.Location);
            if (idx < 0 || idx >= entries.Count) return;
            if (e.Button == MouseButtons.Left) ActivateEntry(entries[idx], ClickPastes);
            else if (e.Button == MouseButtons.Middle)
            {
                bool added = ExtrasData.ToggleFavorite("gif", GifFavKey(entries[idx]));
                if (ToastRequested != null) ToastRequested(added ? "Added GIF to favorites" : "Removed from favorites");
                if (wantFavs) ReloadNow(); else Invalidate();
            }
            else if (e.Button == MouseButtons.Right) ShowEntryMenu(entries[idx], PointToScreen(e.Location));
        }

        void DrawActionBtn(Graphics g, Rectangle r, string text, bool hovered, bool primary)
        {
            Theme t = Theme.Current;
            Color fill = primary ? (hovered ? Theme.Blend(t.Bright, Color.White, 0.2f) : t.Bright) : (hovered ? t.SurfaceHover : t.Surface);
            Gfx.FillRound(g, fill, r, r.Height / 2);
            if (!primary) Gfx.DrawRound(g, hovered ? t.Accent : t.Border, r, r.Height / 2, 1.2f * Theme.Scale);
            TextRenderer.DrawText(g, text, Fonts.UiTab, r, primary ? t.Ink : t.Text, Gfx.Center);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme t = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(t.Bg);
            RecalcLayout();

            // Top action strip (painted after scroll area or clipped cleanly)
            int viewTop = TopBarHeight;
            int viewH = Math.Max(0, Height - viewTop);

            if (entries.Count == 0)
            {
                var er = new Rectangle(S(18), viewTop + S(28), Math.Max(0, Width - S(36)), S(80));
                string msg = loadingOnline ? "Loading GIFs…" : (string.IsNullOrEmpty(statusMsg) ? "No GIFs to show" : statusMsg);
                TextRenderer.DrawText(g, msg, Fonts.Ui, er, t.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
            }
            else
            {
                var st = g.Save();
                g.SetClip(new Rectangle(0, viewTop, Width, viewH));
                g.InterpolationMode = InterpolationMode.NearestNeighbor; // frames already have the size of a cell
                g.PixelOffsetMode = PixelOffsetMode.Half;

                for (int i = 0; i < entries.Count; i++)
                {
                    Rectangle r = CellRect(i);
                    if (r.Bottom < viewTop || r.Top > viewTop + viewH || !r.IntersectsWith(e.ClipRectangle)) continue;
                    bool hov = i == hoverIndex;
                    GifEntry ge = entries[i];

                    Bitmap frame = ge.Player != null ? ge.Player.Frame : null;
                    if (frame != null) g.DrawImage(frame, r);
                    else
                    {
                        Gfx.FillRound(g, t.Surface, r, S(13));
                        TextRenderer.DrawText(g, ge.Failed ? "Can't open this GIF" : "Loading…", Fonts.UiSmall, r, t.SubText, Gfx.Center | TextFormatFlags.PreserveGraphicsClipping);
                    }
                    if (hov) Gfx.DrawRound(g, t.Accent, r, S(13), 3f * Theme.Scale);
                    else if (t.ShowCardBorders) Gfx.DrawRound(g, t.Border, r, S(13), 1f);

                    if (ge.IsLocal)
                    {
                        var badge = new Rectangle(r.X + S(5), r.Bottom - S(20), Math.Min(r.Width - S(10), S(48)), S(16));
                        Gfx.FillRound(g, Color.FromArgb(195, t.HeaderBg), badge, S(4));
                        Gfx.FreeText(g, "LOCAL", Fonts.UiSmall, t.Text, badge.X + badge.Width / 2f, badge.Y + badge.Height / 2f);
                    }
                    if (ExtrasData.IsFavorite("gif", GifFavKey(ge)))
                    {
                        var sb = new Rectangle(r.Right - S(22), r.Y + S(5), S(17), S(17));
                        Gfx.FillRound(g, Color.FromArgb(195, t.HeaderBg), sb, S(4));
                        Gfx.FreeText(g, "★", Fonts.UiSmall, t.Accent, sb.X + sb.Width / 2f, sb.Y + sb.Height / 2f);
                    }
                }

                Rectangle tr = ThumbRect();
                if (!tr.IsEmpty) Gfx.FillRound(g, draggingThumb ? t.Accent : t.Track, tr, S(2));
                g.Restore(st);
            }

            // Top action strip (opaque background prevents any scroll bleed)
            if (e.ClipRectangle.Top < viewTop)
            {
                using (var bg = new SolidBrush(t.Bg)) g.FillRectangle(bg, 0, 0, Width, TopBarHeight);
                DrawActionBtn(g, btnAddR, "+ Add GIF", hoverBtn == 0, false);
                DrawActionBtn(g, btnFolderR, "GIFs folder", hoverBtn == 1, false);
                bool hasKey = !string.IsNullOrWhiteSpace(settings.GifApiKey);
                DrawActionBtn(g, btnApiR, hasKey ? (settings.GifProvider + " API") : "Set GIF API", hoverBtn == 2, !hasKey);
            }

            Toast.Paint(g, t, 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animTimer.Dispose();
                searchDebounce.Dispose();
                holdTimer.Dispose();
                ClearEntries();
            }
            base.Dispose(disposing);
        }
    }
}
