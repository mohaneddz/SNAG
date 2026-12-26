using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>The whole folders page, the tray that rises during a drag, or the subfolders shelf inside a folder.</summary>
    internal enum FolderStyle { Page, Tray, Shelf }

    /// <summary>
    /// The folders as little 3D objects: they lean towards the pointer, swing their covers open, fan their papers out,
    /// swallow what is dropped on them and can be dragged into a new order.
    /// </summary>
    internal class FolderGrid : FlatControl, IAnimated
    {
        /// <summary>One tile and its motion. A null folder is the "new folder" tile.</summary>
        class Tile
        {
            public SavedFolder Folder;
            public readonly Spring Open = new Spring(0, 210f, 14f), Lift = new Spring(0, 260f, 15f), Yaw = new Spring(0, 130f, 12f),
                Pitch = new Spring(0, 130f, 12f), Pop = new Spring(0, 300f, 9f), Show = new Spring(1f, 170f, 14f),
                X = new Spring(0, 210f, 20f), Y = new Spring(0, 210f, 20f);
            public bool Placed, Vanishing;
            public Bitmap Picture;       // the folder at rest, drawn once
            public string PictureKey;
            public float Delay, Catch;   // seconds before the entrance starts; 1 to 0 while a sheet drops in
        }

        public event Action<SavedFolder> Opened;
        public event Action NewRequested;
        public event Action<SavedFolder, Point> MenuRequested;       // null folder: the empty space
        public event Action<SavedFolder, IDataObject> Dropped;       // null folder: the "new folder" tile
        public event Action<SavedFolder, int> Moved;                 // folder, its new position among those shown

        public readonly Toast Toast;
        public string EmptyHint = "";

        readonly FolderStyle style;
        bool tray { get { return style == FolderStyle.Tray; } }
        readonly List<Tile> tiles = new List<Tile>();
        readonly Dictionary<string, Tile> known = new Dictionary<string, Tile>();
        readonly Confetti confetti = new Confetti();
        readonly Timer openTimer = new Timer { Interval = 210 };
        Tile hover, pressed, dragged, dropTarget, opening, focused;
        Point downAt, pointer;
        float scroll, targetScroll;
        int columns = 1;
        float cellW, cellH;
        Action vanished;
        Tile vanishing;

        public FolderGrid(FolderStyle style)
        {
            this.style = style;
            Toast = new Toast(this);
            AllowDrop = true;
            Motion.Add(this);
            openTimer.Tick += (s, e) =>
            {
                openTimer.Stop();
                Tile t = opening;
                opening = null;
                if (t != null && t.Folder != null && Opened != null) Opened(t.Folder);
            };
        }

        public int FolderCount { get { return tiles.Count(t => t.Folder != null); } }
        public SavedFolder FocusedFolder { get { return focused != null ? focused.Folder : null; } }

        // ---------- data ----------

        public void SetFolders(IEnumerable<SavedFolder> folders, bool withNewTile)
        {
            var wanted = folders.ToList();
            if (withNewTile) wanted.Add(null);
            tiles.Clear();
            foreach (SavedFolder f in wanted)
            {
                string key = f == null ? "+" : f.Id;
                Tile t;
                if (!known.TryGetValue(key, out t))
                {
                    known[key] = t = new Tile { Folder = f };
                    if (Motion.Running && Motion.Enabled) { t.Show.Value = 0f; t.Delay = 0.05f; }
                }
                t.Folder = f;
                t.Show.Target = 1;
                tiles.Add(t);
            }
            if (vanishing != null && !tiles.Contains(vanishing)) FinishVanishing();
            if (focused != null && !tiles.Contains(focused)) focused = null;
            hover = pressed = dragged = dropTarget = null;
            Arrange();
            Motion.Wake();
            Invalidate();
        }

        /// <summary>Folders tumble in one after another.</summary>
        public void PlayEntrance()
        {
            if (!Motion.Enabled) return;
            for (int i = 0; i < tiles.Count; i++)
            {
                Tile t = tiles[i];
                t.Show.Value = 0f;
                t.Show.Target = 1f;
                t.Delay = i * 0.055f;
                t.Yaw.Value = -1.1f;
            }
            Motion.Wake();
            Invalidate();
        }

        /// <summary>Starts a folder wide open and lets it swing shut, for coming back out of it.</summary>
        public void CloseFrom(SavedFolder folder)
        {
            Tile t = TileOf(folder);
            if (t == null || !Motion.Enabled) return;
            t.Open.Value = 1.5f;
            t.Pop.Velocity = 5f;
            Motion.Wake();
        }

        /// <summary>A sheet flies into the folder.</summary>
        public void Receive(SavedFolder folder)
        {
            Tile t = TileOf(folder);
            if (t == null) return;
            if (Motion.Enabled) { t.Catch = 1f; t.Open.Value = 1.2f; }
            Invalidate();
            Motion.Wake();
        }

        /// <summary>Spins a folder away, then calls done.</summary>
        public void Vanish(SavedFolder folder, Action done)
        {
            Tile t = TileOf(folder);
            if (t == null || !Motion.Enabled || !Motion.Running) { done(); return; }
            t.Vanishing = true;
            t.Show.Target = 0f;
            t.Yaw.Velocity = 14f;
            vanishing = t;
            vanished = done;
            Motion.Wake();
        }

        Tile TileOf(SavedFolder folder) { return tiles.FirstOrDefault(t => t.Folder == folder); }

        // ---------- layout ----------

        float FolderWidth { get { return Math.Min(cellW * 0.72f, tray ? S(74) : style == FolderStyle.Shelf ? S(80) : S(150)); } }
        float RowOffset { get { return tray ? S(14) : style == FolderStyle.Shelf ? S(24) : S(34); } }
        int TopPad { get { return tray ? S(22) : S(10); } }

        void Arrange()
        {
            if (tiles.Count == 0) return;
            if (tray)
            {
                columns = tiles.Count;
                cellW = Math.Min(S(112), (Width - S(16)) / (float)columns);
                cellH = Height - TopPad;
            }
            else
            {
                columns = Math.Max(1, (Width - S(16)) / S(style == FolderStyle.Shelf ? 116 : 132));
                cellW = Math.Min(S(210), (Width - S(16)) / (float)columns);
                cellH = FolderWidth * 0.72f + S(style == FolderStyle.Shelf ? 70 : 84);
            }
            float left = (Width - cellW * columns) / 2f;
            for (int i = 0; i < tiles.Count; i++)
            {
                Tile t = tiles[i];
                float x = left + cellW * (i % columns + 0.5f), y = TopPad + cellH * (i / columns) + FolderWidth * 0.36f + RowOffset;
                if (!t.Placed) { t.X.Snap(x); t.Y.Snap(y); t.Placed = true; }
                else if (t != dragged) { t.X.Target = x; t.Y.Target = y; }
            }
            ClampScroll();
        }

        /// <summary>The height that shows every row without scrolling.</summary>
        public int PreferredHeight
        {
            get { return tiles.Count == 0 ? 0 : (int)(TopPad + cellH * ((tiles.Count + columns - 1) / columns) + S(6)); }
        }

        float MaxScroll
        {
            get { return tray || tiles.Count == 0 ? 0 : Math.Max(0, PreferredHeight + (style == FolderStyle.Page ? S(24) : 0) - Height); }
        }

        void ClampScroll()
        {
            targetScroll = Math.Max(0, Math.Min(MaxScroll, targetScroll));
            scroll = Math.Max(0, Math.Min(MaxScroll, scroll));
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); Invalidate(); }

        Tile HitTest(Point p)
        {
            float halfW = cellW / 2f, up = FolderWidth * 0.48f, down = FolderWidth * 0.36f + S(34);
            foreach (Tile t in tiles)
            {
                float x = t.X.Value, y = t.Y.Value - scroll;
                if (p.X >= x - halfW && p.X < x + halfW && p.Y >= y - up && p.Y < y + down) return t;
            }
            return null;
        }

        // ---------- keyboard ----------

        public void MoveFocus(int dx, int dy)
        {
            if (tiles.Count == 0) return;
            int at = focused == null ? -1 : tiles.IndexOf(focused);
            int next = at < 0 ? 0 : Math.Max(0, Math.Min(tiles.Count - 1, at + dx + dy * columns));
            focused = tiles[next];
            focused.Pop.Velocity += 3f;
            float y = focused.Y.Target;
            if (y - cellH / 2 < targetScroll) targetScroll = y - cellH / 2;
            else if (y + cellH / 2 > targetScroll + Height) targetScroll = y + cellH / 2 - Height;
            ClampScroll();
            Motion.Wake();
            Invalidate();
        }

        public void OpenFocused()
        {
            Tile t = focused ?? tiles.FirstOrDefault();
            if (t != null) Activate(t);
        }

        void Activate(Tile t)
        {
            if (opening != null) return;
            if (t.Folder == null) { t.Pop.Velocity += 7f; if (NewRequested != null) NewRequested(); return; }
            confetti.Throw(t.X.Value, t.Y.Value - scroll, 22);
            t.Pop.Velocity += 7f;
            opening = t;
            openTimer.Interval = Motion.Enabled ? 210 : 1;
            openTimer.Start();
            Motion.Wake();
        }

        // ---------- motion ----------

        public bool Step(float dt)
        {
            if (!Visible || tiles.Count == 0) return confetti.Step(dt);
            bool moving = confetti.Step(dt);
            float d = targetScroll - scroll;
            if (d != 0)
            {
                if (Math.Abs(d) < 0.6f || !Motion.Enabled) scroll = targetScroll;
                else scroll += d * (1f - (float)Math.Exp(-dt * 18f));
                moving = true;
            }

            bool near = Motion.Enabled && ClientRectangle.Contains(pointer);
            foreach (Tile t in tiles)
            {
                if (t.Delay > 0) { t.Delay -= dt; moving = true; continue; }
                bool lit = t == hover || t == focused;
                float dx = pointer.X - t.X.Value, dy = pointer.Y - (t.Y.Value - scroll);
                float reach = near ? Math.Max(0f, 1f - (float)Math.Sqrt(dx * dx + dy * dy) / S(230)) : 0f;
                t.Yaw.Target = reach * Clamp(dx / S(70)) * 0.55f;
                t.Pitch.Target = reach * Clamp(dy / S(70)) * -0.35f;
                t.Lift.Target = t == dragged || t == dropTarget ? 1.4f : lit ? 1f : 0f;
                t.Open.Target = t == opening ? 1.7f : t == dropTarget ? 1.35f : t == pressed ? 0.3f : lit ? 0.85f : 0f;
                moving |= t.Open.Step(dt) | t.Lift.Step(dt) | t.Yaw.Step(dt) | t.Pitch.Step(dt) | t.Pop.Step(dt) | t.Show.Step(dt) | t.X.Step(dt) | t.Y.Step(dt);
                if (t.Catch > 0)
                {
                    t.Catch -= dt * 2.2f;
                    if (t.Catch <= 0) { t.Catch = 0; t.Pop.Velocity = 9f; confetti.Throw(t.X.Value, t.Y.Value - scroll, 16); }
                    moving = true;
                }
            }

            if (vanishing != null && vanishing.Show.Value < 0.06f) FinishVanishing();
            if (moving || Motion.AmbientFrame) Invalidate();
            return moving;
        }

        static void DropPicture(Tile t)
        {
            if (t.Picture == null) return;
            t.Picture.Dispose();
            t.Picture = null;
            t.PictureKey = null;
        }

        void FinishVanishing()
        {
            Action done = vanished;
            DropPicture(vanishing);
            known.Remove(vanishing.Folder.Id);
            vanishing = null;
            vanished = null;
            done();
        }

        static float Clamp(float v) { return Math.Max(-1f, Math.Min(1f, v)); }

        public void ReleaseGraphics()
        {
            foreach (Tile t in known.Values) DropPicture(t);
            openTimer.Stop();
            confetti.Clear();
            hover = pressed = dragged = dropTarget = opening = null;
            scroll = targetScroll;
            if (vanishing != null) FinishVanishing();
            foreach (Tile t in tiles)
            {
                t.Open.Snap(0); t.Lift.Snap(0); t.Yaw.Snap(0); t.Pitch.Snap(0); t.Pop.Snap(0); t.Show.Snap(1);
                t.X.Snap(t.X.Target); t.Y.Snap(t.Y.Target);
                t.Delay = t.Catch = 0;
            }
        }

        // ---------- mouse ----------

        void SetHover(Tile t)
        {
            if (t == hover) return;
            hover = t;
            focused = null;
            Cursor = t != null ? Cursors.Hand : Cursors.Default;
            if (t != null) { t.Pop.Velocity += 3.5f; t.Yaw.Velocity += 1.6f; }
            Motion.Wake();
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            pointer = e.Location;
            if (pressed != null && pressed.Folder != null && !tray && e.Button == MouseButtons.Left && dragged == null)
            {
                Size slack = SystemInformation.DragSize;
                if (Math.Abs(e.X - downAt.X) > slack.Width || Math.Abs(e.Y - downAt.Y) > slack.Height) dragged = pressed;
            }
            if (dragged != null) { Drag(e.Location); return; }
            SetHover(HitTest(e.Location));
            Motion.Wake();
        }

        /// <summary>The held folder follows the pointer and the others step aside.</summary>
        void Drag(Point p)
        {
            float x = p.X, y = p.Y + scroll;
            dragged.Yaw.Velocity += (x - dragged.X.Value) * 0.02f;
            dragged.X.Snap(x); dragged.Y.Snap(y);
            Tile under = HitTest(p);
            Tile other = tiles.FirstOrDefault(t => t != dragged && t.Folder != null && Math.Abs(t.X.Target - x) < cellW / 2 && Math.Abs(t.Y.Target - y) < cellH / 2);
            if (other != null && under != null)
            {
                int to = tiles.IndexOf(other);
                tiles.Remove(dragged);
                tiles.Insert(to, dragged);
                Arrange();
            }
            Motion.Wake();
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            pointer = new Point(-10000, -10000);
            if (dragged == null) SetHover(null);
            Motion.Wake();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            downAt = e.Location;
            pressed = HitTest(e.Location);
            if (pressed != null) pressed.Pop.Velocity -= 4f;
            Motion.Wake();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            Tile down = pressed, held = dragged;
            pressed = dragged = null;
            Motion.Wake();
            if (held != null)
            {
                held.Pop.Velocity = 6f;
                Arrange();
                if (Moved != null) Moved(held.Folder, tiles.IndexOf(held));
                return;
            }
            Tile t = HitTest(e.Location);
            if (e.Button == MouseButtons.Right)
            {
                if (MenuRequested != null) MenuRequested(t != null ? t.Folder : null, PointToScreen(e.Location));
            }
            else if (e.Button == MouseButtons.Left && t != null && t == down) Activate(t);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            SetHover(null);
            targetScroll -= e.Delta / 120f * S(96);
            ClampScroll();
            Motion.Wake();
        }

        // ---------- drag and drop ----------

        protected override void OnDragOver(DragEventArgs e)
        {
            base.OnDragOver(e);
            pointer = PointToClient(new Point(e.X, e.Y));
            Tile t = HitTest(pointer);
            if (t != dropTarget)
            {
                dropTarget = t;
                if (t != null) { t.Pop.Velocity += 5f; t.Yaw.Velocity += 2.5f; }
                Invalidate();
            }
            e.Effect = t != null ? DragDropEffects.Copy : DragDropEffects.None;
            Motion.Nudge();
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            dropTarget = null;
            pointer = new Point(-10000, -10000);
            Motion.Wake();
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            Tile t = HitTest(PointToClient(new Point(e.X, e.Y)));
            dropTarget = null;
            Motion.Wake();
            if (t != null && Dropped != null) Dropped(t.Folder, e.Data);
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme theme = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (tray)
            {
                var panel = new RectangleF(S(6), S(2), Width - S(12), Height + S(20));
                using (var path = Gfx.Round(panel, S(16)))
                {
                    using (var b = new SolidBrush(theme.Surface)) g.FillPath(b, path);
                    using (var pen = new Pen(theme.Bright, 1.4f * Theme.Scale)) g.DrawPath(pen, path);
                }
                Gfx.FreeText(g, "Drop it in a folder", Fonts.Shape, theme.SubText, Width / 2f, S(14));
            }
            // The hovered and held folders go last so they overlap their neighbours.
            foreach (Tile t in tiles.OrderBy(t => t == dragged || t == dropTarget ? 2 : t == hover ? 1 : 0))
            {
                if (Resting(t)) DrawResting(g, theme, t, tiles.IndexOf(t));
                else PaintTile(g, theme, t, tiles.IndexOf(t));
            }
            if (tiles.Count == 1 && tiles[0].Folder == null && EmptyHint.Length > 0)
                TextRenderer.DrawText(g, EmptyHint, Fonts.Ui, new Rectangle(S(28), (int)(tiles[0].Y.Value + FolderWidth * 0.36f + S(52)), Width - S(56), S(70)), theme.SubText, Gfx.Wrap | TextFormatFlags.HorizontalCenter);
            confetti.Paint(g, theme);
            Toast.Paint(g, theme, 0);
        }

        bool Resting(Tile t)
        {
            return t != hover && t != focused && t != dragged && t != dropTarget && t != opening && t.Folder != null && t.Delay <= 0 && t.Catch <= 0
                && Still(t.Open, 0) && Still(t.Lift, 0) && Still(t.Yaw, 0) && Still(t.Pitch, 0) && Still(t.Pop, 0) && Still(t.Show, 1);
        }

        static bool Still(Spring s, float at) { return Math.Abs(s.Value - at) < 0.004f && Math.Abs(s.Velocity) < 0.05f; }

        /// <summary>A resting folder is one picture that bobs, which costs a fraction of drawing it.</summary>
        void DrawResting(Graphics g, Theme theme, Tile t, int index)
        {
            float w = FolderWidth;
            float x = t.X.Value, y = t.Y.Value - scroll;
            if (y - cellH > Height || y + cellH < 0) return;
            var size = new Size((int)Math.Ceiling(Math.Min(cellW, w * 1.3f)), (int)Math.Ceiling(w * 1.15f));
            float centreX = size.Width / 2f, centreY = w * 0.62f;
            string key = string.Concat(size.Width, "|", t.Folder.Color.ToArgb(), "|", theme.Bg.ToArgb(), "|", FolderIcon.Of(t.Folder), "|",
                Math.Min(3, t.Folder.Items.Count + t.Folder.Children.Count), t.Folder.Secret);
            if (t.PictureKey != key)
            {
                DropPicture(t);
                t.Picture = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (Graphics picture = Graphics.FromImage(t.Picture))
                {
                    picture.SmoothingMode = SmoothingMode.AntiAlias;
                    PaintFolder(picture, theme, t, centreX, centreY, 0, 0);
                }
                t.PictureKey = key;
            }
            float bob = Motion.Energy * (float)Math.Sin(Motion.Time * 1.8f + index * 0.9f);
            g.DrawImage(t.Picture, (int)Math.Round(x - centreX), (int)Math.Round(y - centreY + bob * S(2)), t.Picture.Width, t.Picture.Height);
            PaintCaption(g, theme, t, x, y, w * 0.70f);
        }

        /// <summary>Turns a point on the folder (x right, y down, z towards the viewer) into screen space.</summary>
        struct Camera
        {
            public float X, Y, Scale, Distance;
            public float CosYaw, SinYaw, CosPitch, SinPitch, Roll;

            public PointF At(float x, float y, float z)
            {
                float x1 = x * CosYaw + z * SinYaw, z1 = z * CosYaw - x * SinYaw;
                float y1 = y * CosPitch - z1 * SinPitch, z2 = z1 * CosPitch + y * SinPitch;
                float k = Distance / (Distance - z2) * Scale;
                float cos = (float)Math.Cos(Roll), sin = (float)Math.Sin(Roll);
                return new PointF(X + (x1 * cos - y1 * sin) * k, Y + (x1 * sin + y1 * cos) * k);
            }
        }

        /// <summary>Rounds the corners of a flat outline, sampling each curve so it survives projection.</summary>
        static List<PointF> Rounded(PointF[] outline, float radius)
        {
            var points = new List<PointF>();
            int n = outline.Length;
            for (int i = 0; i < n; i++)
            {
                PointF c = outline[i], a = Towards(c, outline[(i + n - 1) % n], radius), b = Towards(c, outline[(i + 1) % n], radius);
                for (int s = 0; s <= 6; s++)
                {
                    float u = s / 6f, v = 1 - u;
                    points.Add(new PointF(v * v * a.X + 2 * u * v * c.X + u * u * b.X, v * v * a.Y + 2 * u * v * c.Y + u * u * b.Y));
                }
            }
            return points;
        }

        static PointF Towards(PointF from, PointF to, float distance)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y, length = (float)Math.Sqrt(dx * dx + dy * dy);
            float step = Math.Min(distance, length / 2f) / Math.Max(0.001f, length);
            return new PointF(from.X + dx * step, from.Y + dy * step);
        }

        static PointF[] Project(Camera cam, List<PointF> flat, float z)
        {
            var points = new PointF[flat.Count];
            for (int i = 0; i < points.Length; i++) points[i] = cam.At(flat[i].X, flat[i].Y, z);
            return points;
        }

        static void Fill(Graphics g, PointF[] points, Color top, Color bottom)
        {
            float min = points.Min(p => p.Y), max = points.Max(p => p.Y);
            var span = new RectangleF(0, min - 1, 10, Math.Max(2, max - min + 2));
            using (var b = new LinearGradientBrush(span, top, bottom, 90f)) g.FillPolygon(b, points);
        }

        void PaintTile(Graphics g, Theme theme, Tile t, int index)
        {
            float centreX = t.X.Value, centreY = t.Y.Value - scroll;
            if (t.Delay > 0 || t.Show.Value < 0.03f || centreY - cellH > Height || centreY + cellH < 0) return;
            float energy = Motion.Energy;
            PaintFolder(g, theme, t, centreX, centreY, energy * (float)Math.Sin(Motion.Time * 1.8f + index * 0.9f),
                energy * 0.09f * (float)Math.Sin(Motion.Time * 1.1f + index * 0.7f));
            PaintCaption(g, theme, t, centreX, centreY, FolderWidth * 0.70f);
        }

        void PaintFolder(Graphics g, Theme theme, Tile t, float centreX, float centreY, float bob, float sway)
        {
            float show = Math.Max(0f, t.Show.Value);
            float w = FolderWidth, h = w * 0.70f;
            float lift = t.Lift.Value, open = Math.Max(-0.08f, t.Open.Value), pop = t.Pop.Value;
            var cam = new Camera
            {
                X = centreX,
                Y = centreY - lift * S(tray ? 3 : 6) + bob * S(2) - (1 - show) * S(46),
                Scale = show * (1f + lift * 0.07f + pop * 0.045f),
                Distance = w * 3.2f,
                Roll = (t.Vanishing ? (1 - show) * 2.4f : (1 - show) * -0.5f) + pop * 0.012f
            };
            float yaw = t.Yaw.Value + sway + 0.10f;
            float pitch = t.Pitch.Value - 0.12f;
            cam.CosYaw = (float)Math.Cos(yaw); cam.SinYaw = (float)Math.Sin(yaw);
            cam.CosPitch = (float)Math.Cos(pitch); cam.SinPitch = (float)Math.Sin(pitch);

            // Shadow: shrinks and fades as the folder rises.
            float spread = w * (0.56f - lift * 0.05f) * show, floor = centreY + h * 0.62f;
            for (int ring = 3; ring >= 1; ring--)
                using (var b = new SolidBrush(Color.FromArgb((int)((theme.Dark ? 46 : 20) * Math.Min(1f, show)), 0, 0, 0)))
                    g.FillEllipse(b, centreX - spread * (0.7f + ring * 0.11f), floor - S(3) * ring, spread * (1.4f + ring * 0.22f), S(6) * ring);

            Color tint = t.Folder != null ? t.Folder.Color : Theme.Blend(theme.Surface, theme.Bright, 0.35f);
            float left = -w / 2, right = w / 2, top = -h / 2, bottom = h / 2, tab = h * 0.16f, corner = w * 0.07f, depth = w * 0.09f;
            var back = Rounded(new[]
            {
                new PointF(left, top - tab), new PointF(left + w * 0.38f, top - tab), new PointF(left + w * 0.48f, top),
                new PointF(right, top), new PointF(right, bottom), new PointF(left, bottom)
            }, corner);

            bool glowing = t == hover || t == dropTarget || t == focused;
            if (t.Folder == null) { PaintNewTile(g, theme, cam, back, w, h, open, glowing); return; }

            // Back cover, with its thickness built from stacked darker copies.
            Color edge = Theme.Blend(tint, Color.Black, 0.55f);
            using (var b = new SolidBrush(edge))
                for (int layer = 4; layer >= 1; layer--) g.FillPolygon(b, Project(cam, back, -depth - layer * w * 0.012f));
            PointF[] backFace = Project(cam, back, -depth);
            if (glowing)
                using (var path = new GraphicsPath())
                {
                    path.AddPolygon(backFace);
                    Gfx.Halo(g, path, Theme.Blend(tint, Color.White, 0.3f), S(9), t == dropTarget ? 1.8f : 0.9f);
                }
            Fill(g, backFace, Theme.Blend(tint, Color.Black, 0.16f), Theme.Blend(tint, Color.Black, 0.40f));

            PaintPapers(g, t, cam, w, h, depth, open);
            PaintFront(g, theme, t, cam, w, h, depth, open, tint);
            if (t.Catch > 0) PaintCatch(g, cam, w, h, t.Catch);
        }

        /// <summary>Up to three sheets that rise and fan out as the cover opens.</summary>
        void PaintPapers(Graphics g, Tile t, Camera cam, float w, float h, float depth, float open)
        {
            int sheets = Math.Min(3, t.Folder.Items.Count + t.Folder.Children.Count);
            for (int i = 0; i < sheets; i++)
            {
                float spreadOpen = Math.Min(open, 1.05f), fan = (i - (sheets - 1) / 2f) * spreadOpen * 0.17f, rise = spreadOpen * h * (0.11f + 0.08f * i);
                float pw = w * 0.78f, ph = h * 0.82f, z = -depth * 0.7f + i * depth * 0.3f;
                float cos = (float)Math.Cos(fan), sin = (float)Math.Sin(fan), baseY = h * 0.23f - rise;
                Func<float, float, PointF> at = (x, y) => cam.At(x * cos - (y - ph / 2) * sin + fan * w * 0.22f, x * sin + (y - ph / 2) * cos + baseY, z);
                var sheet = Rounded(new[] { new PointF(-pw / 2, -ph / 2), new PointF(pw / 2, -ph / 2), new PointF(pw / 2, ph / 2), new PointF(-pw / 2, ph / 2) }, w * 0.035f);
                PointF[] face = sheet.Select(p => at(p.X, p.Y)).ToArray();
                Color paper = Theme.Blend(Color.White, t.Folder.Color, 0.04f + 0.09f * (sheets - 1 - i));
                using (var b = new SolidBrush(paper)) g.FillPolygon(b, face);
                using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0), 1f)) g.DrawPolygon(pen, face);
                Color ink = Color.FromArgb(t.Folder.Secret ? 200 : 90, Theme.Blend(t.Folder.Color, Color.Black, 0.5f));
                for (int line = 0; line < 3; line++)
                {
                    float y = -ph / 2 + ph * (0.14f + line * 0.14f), length = pw * (line == 2 ? 0.45f : 0.72f);
                    using (var pen = new Pen(ink, Math.Max(1.5f, w * 0.028f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        if (t.Folder.Secret) pen.DashPattern = new[] { 0.1f, 2f };
                        pen.DashCap = DashCap.Round;
                        g.DrawLine(pen, at(-pw * 0.36f, y), at(-pw * 0.36f + length, y));
                    }
                }
            }
        }

        /// <summary>The front cover swings on its bottom edge towards the viewer.</summary>
        void PaintFront(Graphics g, Theme theme, Tile t, Camera cam, float w, float h, float depth, float open, Color tint)
        {
            float cover = h * 0.90f, angle = open * 0.62f, cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle), hinge = h / 2, z = depth * 0.2f;
            Func<float, float, float, PointF> at = (x, s, extra) => cam.At(x * (1f + 0.04f * open * (s / cover)), hinge - s * cos, z + s * sin + extra);
            var flat = Rounded(new[] { new PointF(-w / 2, 0), new PointF(w / 2, 0), new PointF(w / 2, cover), new PointF(-w / 2, cover) }, w * 0.07f);
            using (var b = new SolidBrush(Theme.Blend(tint, Color.Black, 0.45f)))
                for (int layer = 3; layer >= 1; layer--) g.FillPolygon(b, flat.Select(p => at(p.X, p.Y, -layer * w * 0.012f)).ToArray());
            PointF[] face = flat.Select(p => at(p.X, p.Y, 0)).ToArray();
            float shade = Math.Max(0f, Math.Min(1f, open)) * 0.12f;
            Fill(g, face, Theme.Blend(Theme.Blend(tint, Color.White, 0.34f), Color.Black, shade), Theme.Blend(tint, Color.Black, 0.06f + shade));
            using (var pen = new Pen(Color.FromArgb(170, 255, 255, 255), 1.4f * Theme.Scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, at(-w * 0.42f, cover, 0), at(w * 0.42f, cover, 0));

            // Emblem, laid onto the cover's plane.
            PointF topLeft = at(-w / 2, cover, 0), topRight = at(w / 2, cover, 0), bottomLeft = at(-w / 2, 0, 0);
            GraphicsState state = g.Save();
            using (var plane = new Matrix(new RectangleF(-w / 2, -cover / 2, w, cover), new[] { topLeft, topRight, bottomLeft }))
                g.MultiplyTransform(plane);
            float badge = cover * 0.56f;
            using (var b = new SolidBrush(Color.FromArgb(225, 255, 255, 255))) g.FillEllipse(b, -badge / 2, -badge / 2, badge, badge);
            FolderIcon.Draw(g, FolderIcon.Of(t.Folder), badge * 0.66f, Theme.Blend(tint, Color.Black, 0.62f));
            g.Restore(state);
        }

        /// <summary>The sheet falling in after something was saved.</summary>
        void PaintCatch(Graphics g, Camera cam, float w, float h, float remaining)
        {
            float travel = 1 - remaining, y = -h * 1.5f + travel * travel * h * 1.6f, pw = w * 0.42f * (0.5f + remaining * 0.5f), ph = pw * 0.75f;
            float turn = remaining * 4f, cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn);
            Func<float, float, PointF> at = (x, v) => cam.At(x * cos - v * sin, x * sin + v * cos + y, w * 0.25f);
            var face = new[] { at(-pw / 2, -ph / 2), at(pw / 2, -ph / 2), at(pw / 2, ph / 2), at(-pw / 2, ph / 2) };
            using (var b = new SolidBrush(Color.White)) g.FillPolygon(b, face);
            using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0), 1f)) g.DrawPolygon(pen, face);
        }

        void PaintNewTile(Graphics g, Theme theme, Camera cam, List<PointF> back, float w, float h, float open, bool glowing)
        {
            PointF[] face = Project(cam, back, 0);
            using (var b = new SolidBrush(Color.FromArgb(glowing ? 70 : 28, theme.Bright))) g.FillPolygon(b, face);
            using (var pen = new Pen(glowing ? theme.Bright : theme.Track, 1.8f * Theme.Scale) { DashPattern = new[] { 3f, 2.5f }, LineJoin = LineJoin.Round })
                g.DrawPolygon(pen, face);
            float arm = w * 0.13f * (1f + open * 0.25f), turn = open * (float)Math.PI / 2, cos = (float)Math.Cos(turn) * arm, sin = (float)Math.Sin(turn) * arm;
            using (var pen = new Pen(glowing ? theme.Bright : theme.SubText, Math.Max(3f, w * 0.055f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawLine(pen, cam.At(-cos, -sin, w * 0.1f), cam.At(cos, sin, w * 0.1f));
                g.DrawLine(pen, cam.At(sin, -cos, w * 0.1f), cam.At(-sin, cos, w * 0.1f));
            }
        }

        void PaintCaption(Graphics g, Theme theme, Tile t, float x, float y, float h)
        {
            int width = (int)cellW - S(6), top = (int)(y + h * 0.62f + S(tray ? 4 : 8));
            string name = t.Folder != null ? t.Folder.Name : "New folder";
            TextRenderer.DrawText(g, name, Fonts.UiTab, new Rectangle((int)x - width / 2, top, width, S(18)), t == hover || t == dropTarget ? theme.Text : Theme.Blend(theme.Text, theme.SubText, 0.25f), Gfx.Center | TextFormatFlags.EndEllipsis);
            if (tray || t.Folder == null) return;
            int count = t.Folder.Items.Count, inside = t.Folder.Children.Count;
            string detail = count == 1 ? "1 item" : count + " items";
            if (inside > 0) detail = (count > 0 ? detail + "  \u00B7  " : "") + (inside == 1 ? "1 folder" : inside + " folders");
            if (t.Folder.Secret) detail += "  \u00B7  secret";
            TextRenderer.DrawText(g, detail, Fonts.UiSmall, new Rectangle((int)x - width / 2, top + S(17), width, S(16)), theme.SubText, Gfx.Center | TextFormatFlags.EndEllipsis);
        }
    }
}
