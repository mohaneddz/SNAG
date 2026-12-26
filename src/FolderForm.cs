using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>Name, color, icon and secrecy of a new or existing folder.</summary>
    internal class FolderForm : Form
    {
        public readonly TextBox NameBox;
        public readonly ThemedCheckBox SecretBox;
        public int Tint { get { return swatches.Picked; } }
        public string Mark { get { return own.Text.Trim().Length > 0 ? own.Text.Trim() : icons.Picked; } }

        /// <summary>The theme's color first, then the fixed ones.</summary>
        class Swatches : FlatControl
        {
            public int Picked;
            int hover = -2;

            int Count { get { return SavedFolder.Tints.Length + 1; } }
            int Cell { get { return Width / Count; } }
            int At(int x) { return Math.Max(0, Math.Min(Count - 1, x / Cell)) - 1; }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (At(e.X) != hover) { hover = At(e.X); Cursor = Cursors.Hand; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -2; Invalidate(); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                Picked = At(e.X);
                Invalidate();
                if (Changed != null) Changed();
            }

            public event Action Changed;

            protected override void OnPaint(PaintEventArgs e)
            {
                Theme t = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(t.Bg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = -1; i < SavedFolder.Tints.Length; i++)
                {
                    float size = i == Picked ? S(26) : i == hover ? S(24) : S(21);
                    float x = Cell * (i + 1.5f) - size / 2, y = (Height - size) / 2;
                    using (var b = new SolidBrush(SavedFolder.ColorOf(i))) g.FillEllipse(b, x, y, size, size);
                    if (i < 0) Gfx.FreeText(g, Glyphs.Palette, Fonts.IconSmall, Color.White, x + size / 2, y + size / 2);
                    if (i != Picked) continue;
                    using (var pen = new Pen(t.Text, 2f * Theme.Scale)) g.DrawEllipse(pen, x - S(3), y - S(3), size + S(6), size + S(6));
                }
            }
        }

        /// <summary>A grid of cover marks. The first is the folder's own initial.</summary>
        class Icons : FlatControl
        {
            public string Picked = "";
            public Color Tint;
            int hover = -1;
            const int Columns = 10;

            public event Action Chosen;

            int Cell { get { return Width / Columns; } }
            int RowHeight { get { return Height / ((FolderIcon.Choices.Length + Columns) / Columns); } }

            int At(Point p)
            {
                int i = p.Y / RowHeight * Columns + Math.Min(Columns - 1, p.X / Cell);
                return i >= 0 && i <= FolderIcon.Choices.Length ? i : -1;
            }

            static string MarkAt(int i) { return i == 0 ? "" : FolderIcon.Choices[i - 1]; }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int h = At(e.Location);
                if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                int i = At(e.Location);
                if (i < 0) return;
                Picked = MarkAt(i);
                Invalidate();
                if (Chosen != null) Chosen();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Theme t = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(t.Bg);
                for (int i = 0; i <= FolderIcon.Choices.Length; i++)
                {
                    var r = new Rectangle(i % Columns * Cell + S(2), i / Columns * RowHeight + S(2), Cell - S(4), RowHeight - S(4));
                    bool on = Picked == MarkAt(i);
                    Gfx.FillRound(g, on ? Tint : i == hover ? t.SurfaceHover : t.Surface, r, S(8));
                    Color ink = on ? (Theme.Luma(Tint) > 0.62 ? t.Ink : Color.White) : t.Text;
                    if (i == 0) Gfx.Glyph(g, "Aa", Fonts.UiTab, ink, r);
                    else Gfx.Glyph(g, MarkAt(i), Fonts.Icon, ink, r);
                }
            }
        }

        readonly Swatches swatches;
        readonly Icons icons;
        readonly TextBox own;

        public FolderForm(SavedFolder current, SavedFolder parent, Icon icon)
        {
            Theme t = Theme.Current;
            Text = current != null ? "Edit folder" : parent != null ? "New folder in " + parent.Name : "New folder";
            Icon = icon;
            Font = Fonts.Ui;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(400), Theme.S(468));
            BackColor = t.Bg;
            ForeColor = t.Text;
            bool inherited = parent != null && parent.Secret;

            var nameLabel = Caption("Folder name:", 14);
            var name = new ThemedInput(current == null ? "" : current.Name, 368) { Location = new Point(Theme.S(16), Theme.S(36)) };
            NameBox = name.Box;
            NameBox.MaxLength = 40;
            swatches = new Swatches { Picked = current == null ? SavedFolder.ThemeTint : current.Tint, Bounds = new Rectangle(Theme.S(16), Theme.S(80), Theme.S(368), Theme.S(38)) };

            var iconLabel = Caption("Icon:", 126);
            string mark = current == null ? "" : current.Icon;
            bool listed = mark.Length == 0 || Array.IndexOf(FolderIcon.Choices, mark) >= 0;
            icons = new Icons { Picked = listed ? mark : null, Tint = SavedFolder.ColorOf(swatches.Picked), Bounds = new Rectangle(Theme.S(16), Theme.S(148), Theme.S(370), Theme.S(108)) };
            var ownLabel = Caption("Or your own emoji or letters (Win + . for emoji):", 262);
            var ownInput = new ThemedInput(listed ? "" : mark, 368) { Location = new Point(Theme.S(16), Theme.S(284)) };
            own = ownInput.Box;
            own.MaxLength = 11;
            own.TextChanged += (o, e) =>
            {
                if (own.Text.Trim().Length == 0) { if (icons.Picked == null) icons.Picked = ""; }
                else icons.Picked = null;
                icons.Invalidate();
            };
            icons.Chosen += () => own.Clear();
            swatches.Changed += () => { icons.Tint = SavedFolder.ColorOf(swatches.Picked); icons.Invalidate(); };

            SecretBox = new ThemedCheckBox("Secret (passwords, keys)", inherited || (current != null && current.OwnSecret)) { Location = new Point(Theme.S(16), Theme.S(330)), Enabled = !inherited };
            var hint = new Label
            {
                Text = inherited ? "Secret because the folder around it is."
                    : "Hides the contents on screen and keeps copies out of clipboard history. Text and files only. Anyone using your Windows account can still open it.",
                Location = new Point(Theme.S(16), Theme.S(358)), Size = new Size(Theme.S(368), Theme.S(52)), ForeColor = t.SubText, Font = Fonts.UiSmall
            };

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.S(50), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.S(16), Theme.S(8), Theme.S(16), Theme.S(10)), WrapContents = false };
            var ok = new ThemedButton(current == null ? "Create" : "Save", ButtonKind.Primary) { Margin = new Padding(Theme.S(8), 0, 0, 0) };
            ok.Click += (o, e) => Accept();
            var cancel = new ThemedButton("Cancel", ButtonKind.Subtle) { Margin = new Padding(0) };
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);

            Controls.AddRange(new Control[] { nameLabel, name, swatches, iconLabel, icons, ownLabel, ownInput, SecretBox, hint, buttons });
        }

        static Label Caption(string text, int y)
        {
            return new Label { Text = text, AutoSize = true, Location = new Point(Theme.S(16), Theme.S(y)), ForeColor = Theme.Current.SubText };
        }

        void Accept()
        {
            if (NameBox.Text.Trim().Length == 0) { NameBox.Focus(); return; }
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter) { Accept(); return true; }
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); NameBox.Focus(); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DialogTheme.ApplyDwm(Handle);
        }
    }
}
