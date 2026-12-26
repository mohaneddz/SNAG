using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SmartClipboard
{
    /// <summary>Name, color and secrecy of a new or existing folder.</summary>
    internal class FolderForm : Form
    {
        public readonly TextBox NameBox;
        public readonly ThemedCheckBox SecretBox;
        public int Tint { get { return swatches.Picked; } }

        class Swatches : FlatControl
        {
            public int Picked;
            int hover = -1;

            int Cell { get { return Width / SavedFolder.Tints.Length; } }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                int h = Math.Min(SavedFolder.Tints.Length - 1, e.X / Cell);
                if (h != hover) { hover = h; Cursor = Cursors.Hand; Invalidate(); }
            }

            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                Picked = Math.Max(0, Math.Min(SavedFolder.Tints.Length - 1, e.X / Cell));
                Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Theme t = Theme.Current;
                Graphics g = e.Graphics;
                g.Clear(t.Bg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = 0; i < SavedFolder.Tints.Length; i++)
                {
                    float size = i == Picked ? S(28) : i == hover ? S(26) : S(22);
                    float x = Cell * (i + 0.5f) - size / 2, y = (Height - size) / 2;
                    using (var b = new SolidBrush(SavedFolder.Tints[i])) g.FillEllipse(b, x, y, size, size);
                    if (i != Picked) continue;
                    using (var pen = new Pen(t.Text, 2f * Theme.Scale)) g.DrawEllipse(pen, x - S(3), y - S(3), size + S(6), size + S(6));
                }
            }
        }

        readonly Swatches swatches;

        public FolderForm(SavedFolder current, int suggestedTint, Icon icon)
        {
            Theme t = Theme.Current;
            Text = current == null ? "New folder" : "Edit folder";
            Icon = icon;
            Font = Fonts.Ui;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            ShowInTaskbar = false;
            ClientSize = new Size(Theme.S(400), Theme.S(266));
            BackColor = t.Bg;
            ForeColor = t.Text;

            var nameLabel = new Label { Text = "Folder name:", AutoSize = true, Location = new Point(Theme.S(16), Theme.S(14)), ForeColor = t.SubText };
            var name = new ThemedInput(current == null ? "" : current.Name, 368) { Location = new Point(Theme.S(16), Theme.S(36)) };
            NameBox = name.Box;
            NameBox.MaxLength = 40;
            swatches = new Swatches { Picked = current == null ? suggestedTint : current.Tint, Bounds = new Rectangle(Theme.S(16), Theme.S(82), Theme.S(368), Theme.S(40)) };
            SecretBox = new ThemedCheckBox("Secret (passwords, keys)", current != null && current.Secret) { Location = new Point(Theme.S(16), Theme.S(134)) };
            var hint = new Label
            {
                Text = "Hides the contents on screen and keeps copies out of clipboard history. Text and files only. Anyone using your Windows account can still open it.",
                Location = new Point(Theme.S(16), Theme.S(162)), Size = new Size(Theme.S(368), Theme.S(52)), ForeColor = t.SubText, Font = Fonts.UiSmall
            };

            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Theme.S(50), FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(Theme.S(16), Theme.S(8), Theme.S(16), Theme.S(10)), WrapContents = false };
            var ok = new ThemedButton(current == null ? "Create" : "Save", ButtonKind.Primary) { Margin = new Padding(Theme.S(8), 0, 0, 0) };
            ok.Click += (o, e) => Accept();
            var cancel = new ThemedButton("Cancel", ButtonKind.Subtle) { Margin = new Padding(0) };
            cancel.Click += (o, e) => { DialogResult = DialogResult.Cancel; Close(); };
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);

            Controls.AddRange(new Control[] { nameLabel, name, swatches, SecretBox, hint, buttons });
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
