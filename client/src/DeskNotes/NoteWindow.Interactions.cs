using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DeskNotes
{
    internal sealed partial class NoteWindow
    {
        private const int WM_GETMINMAXINFO = 0x0024;
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCLIENT = 1;
        private const int HTCAPTION = 2;
        private const int HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public Point ptReserved;
            public Point ptMaxSize;
            public Point ptMaxPosition;
            public Point ptMinTrackSize;
            public Point ptMaxTrackSize;
        }

        [DllImport("user32.dll")]
        private static extern int ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        private void WireEvents()
        {
            headerPanel.MouseDown += headerPanel_MouseDown;
            titleLabel.MouseDown += headerPanel_MouseDown;
            colorButton.Click += colorButton_Click;
            topButton.Click += topButton_Click;
            minimizeButton.Click += minimizeButton_Click;
            deleteButton.Click += deleteButton_Click;
            editor.TextChanged += editor_TextChanged;
            editor.MouseUp += editor_MouseUp;
            resizeGrip.MouseDown += resizeGrip_MouseDown;
            resizeGrip.Paint += resizeGrip_Paint;
            saveTimer.Tick += saveTimer_Tick;
            Move += NoteWindow_Move;
            Resize += NoteWindow_Resize;
        }

        private void LayoutChrome()
        {
            if (headerPanel == null || footerPanel == null) return;

            int right = Width;
            deleteButton.SetBounds(right - 42, 8, 30, 28);
            minimizeButton.SetBounds(right - 78, 8, 30, 28);
            topButton.SetBounds(right - 118, 8, 36, 28);
            colorButton.SetBounds(right - 156, 8, 34, 28);
            titleLabel.Width = Math.Max(50, Width - 178);

            resizeGrip.SetBounds(Width - 22, footerPanel.Height - 22, 20, 20);
            hintLabel.Visible = Width >= 420;
            hintLabel.Width = Math.Max(100, Width - 210);
            hintLabel.Location = new Point(Width - hintLabel.Width - 42, 4);
        }

        private void ApplyColor()
        {
            NotePalette.ColorInfo color = NotePalette.Find(data.Color);
            BackColor = color.Background;
            headerPanel.BackColor = color.Header;
            contentPanel.BackColor = color.Background;
            footerPanel.BackColor = color.Background;
            resizeGrip.BackColor = color.Background;
            editor.BackColor = color.Background;
            titleLabel.ForeColor = Color.FromArgb(64, 57, 38);
            statusLabel.ForeColor = Color.FromArgb(96, 88, 66);
            hintLabel.ForeColor = Color.FromArgb(112, 103, 78);
            colorButton.BackColor = color.Header;
            topButton.BackColor = color.Header;
            minimizeButton.BackColor = color.Header;
            deleteButton.BackColor = color.Header;
            Invalidate(true);
        }

        internal void RefreshTopMostUi()
        {
            TopMost = application.Settings.AlwaysOnTop;
            topButton.Text = TopMost ? "置顶" : "浮窗";
            topButton.AccessibleDescription = TopMost ? "当前始终置顶，点击取消" : "当前不置顶，点击置顶";
        }

        private void LoadContent()
        {
            if (!string.IsNullOrWhiteSpace(data.Rtf))
            {
                try
                {
                    editor.Rtf = data.Rtf;
                    editor.SelectionStart = editor.TextLength;
                    editor.ScrollToCaret();
                    return;
                }
                catch
                {
                }
            }

            editor.Text = data.Text ?? string.Empty;
            editor.SelectionStart = editor.TextLength;
            editor.ScrollToCaret();
        }

        internal void ApplyRemoteData(NoteData remote)
        {
            if (remote == null) return;
            applyingRemote = true;
            try
            {
                data.SourceHash = remote.SourceHash; data.Title = remote.Title; data.Source = remote.Source; data.Category = remote.Category; data.CategoryLocked = remote.CategoryLocked;
                data.Text = remote.Text ?? string.Empty;
                data.Rtf = remote.Rtf ?? string.Empty;
                data.X = remote.X;
                data.Y = remote.Y;
                data.Width = remote.Width;
                data.Height = remote.Height;
                data.Color = remote.Color;
                data.FontSize = remote.FontSize;
                data.CreatedUtc = remote.CreatedUtc;
                data.ModifiedUtc = remote.ModifiedUtc;
                data.Deleted = remote.Deleted;

                if (!string.IsNullOrWhiteSpace(remote.Rtf))
                    editor.Rtf = remote.Rtf;
                else
                    editor.Text = data.Text;
                editor.Font = new Font("Segoe UI", data.FontSize, FontStyle.Regular, GraphicsUnit.Point);
                Size size = GetVisibleSize(data.X, data.Y, data.Width, data.Height);
                ClientSize = size;
                Location = GetVisibleLocation(data.X, data.Y, size.Width, size.Height);
                ApplyColor();
                RefreshTopMostUi();
                LayoutChrome();
                statusLabel.Text = "已从云端同步";
            }
            finally
            {
                applyingRemote = false;
            }
        }

        private void MarkChanged()
        {
            if (applyingRemote) return;
            string old = (data.Text??"").Replace("\r\n","\n");
            string current = editor.Text.Replace("\r\n","\n");
            if(old != current) data.Text = editor.Text;
            if(old != current || !string.IsNullOrWhiteSpace(data.Rtf)) data.Rtf = editor.Rtf;
            NoteClassifier.Apply(data);
            data.ModifiedUtc = DateTime.UtcNow;
            IsDirty = true;
            statusLabel.Text = "正在编辑…";
            saveTimer.Stop();
            saveTimer.Start();
        }

        internal void UpdateData(bool markSaved)
        {
            data.X = Left;
            data.Y = Top;
            data.Width = Width;
            data.Height = Height;
            if (IsDirty) { NoteClassifier.Apply(data); }
            if (markSaved)
            {
                IsDirty = false;
                saveTimer.Stop();
                statusLabel.Text = "已保存 " + DateTime.Now.ToString("HH:mm");
            }
        }

        internal void SaveNow()
        {
            UpdateData(true);
            application.SaveAll(false);
        }

        private void RequestDelete()
        {
            application.RequestDeleteNote(this);
        }

        internal void ForceClose()
        {
            suppressClose = true;
            Close();
        }

        private void ShowColorMenu(Control anchor, bool includeFontAndDelete)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            if (includeFontAndDelete)
            {
                ToolStripMenuItem pasteImage = new ToolStripMenuItem("粘贴图片 (Ctrl+V)");
                pasteImage.Enabled = ClipboardContainsImage();
                pasteImage.Click += delegate { PasteImage(); };
                menu.Items.Add(pasteImage);
                menu.Items.Add(new ToolStripSeparator());
            }

            if (includeFontAndDelete)
            {
                ToolStripMenuItem larger = new ToolStripMenuItem("增大字号 (Ctrl+↑)");
                larger.Click += delegate { ChangeFontSize(1); };
                ToolStripMenuItem smaller = new ToolStripMenuItem("减小字号 (Ctrl+↓)");
                smaller.Click += delegate { ChangeFontSize(-1); };
                menu.Items.Add(larger);
                menu.Items.Add(smaller);
                menu.Items.Add(new ToolStripSeparator());
            }

            foreach (NotePalette.ColorInfo color in NotePalette.Colors)
            {
                ToolStripMenuItem item = new ToolStripMenuItem(color.DisplayName);
                item.Checked = string.Equals(color.Name, data.Color, StringComparison.OrdinalIgnoreCase);
                item.Click += delegate { SelectColor(color.Name); };
                menu.Items.Add(item);
            }

            if (includeFontAndDelete)
            {
                menu.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem delete = new ToolStripMenuItem("删除这张便笺 (Ctrl+W)");
                delete.Click += delegate { RequestDelete(); };
                menu.Items.Add(delete);
            }

            menu.Show(anchor, anchor.PointToClient(Cursor.Position));
        }

        private static bool ClipboardContainsImage()
        {
            try
            {
                return Clipboard.ContainsImage();
            }
            catch
            {
                return false;
            }
        }

        private void PasteImage()
        {
            if (!ClipboardContainsImage()) return;
            IDataObject original = null;
            try
            {
                original = Clipboard.GetDataObject();
                using (Image source = Clipboard.GetImage())
                {
                    if (source == null)
                    {
                        editor.Paste();
                    }
                    else
                    {
                        Size scaledSize = GetScaledSize(source.Size, Math.Max(220, Width - 70), 520);
                        if (scaledSize == source.Size)
                        {
                            editor.Paste();
                        }
                        else
                        {
                            using (Bitmap scaled = new Bitmap(scaledSize.Width, scaledSize.Height))
                            {
                                using (Graphics graphics = Graphics.FromImage(scaled))
                                {
                                    graphics.CompositingQuality = CompositingQuality.HighQuality;
                                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                    graphics.DrawImage(source, 0, 0, scaled.Width, scaled.Height);
                                }
                                Clipboard.SetImage(scaled);
                                editor.Paste();
                            }
                        }
                    }
                }

                data.Rtf=editor.Rtf; MarkChanged();
                statusLabel.Text = "已粘贴图片";
            }
            catch (Exception ex)
            {
                MessageBox.Show("粘贴图片失败。\r\n\r\n" + ex.Message, "DeskNotes", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                try
                {
                    if (original != null)
                        Clipboard.SetDataObject(original, true, 10, 100);
                    else
                        Clipboard.Clear();
                }
                catch
                {
                }
            }
        }

        private static Size GetScaledSize(Size original, int maxWidth, int maxHeight)
        {
            if (original.Width <= maxWidth && original.Height <= maxHeight)
                return original;

            double scale = Math.Min((double)maxWidth / original.Width, (double)maxHeight / original.Height);
            int width = Math.Max(1, (int)Math.Round(original.Width * scale));
            int height = Math.Max(1, (int)Math.Round(original.Height * scale));
            return new Size(width, height);
        }

        private void SelectColor(string name)
        {
            data.Color = name;
            ApplyColor();
            MarkChanged();
        }

        private void ChangeFontSize(float delta)
        {
            float size = Math.Max(8f, Math.Min(32f, data.FontSize + delta));
            if (Math.Abs(size - data.FontSize) < 0.01f) return;
            data.FontSize = size;
            editor.Font = new Font("Segoe UI", size, FontStyle.Regular, GraphicsUnit.Point);
            MarkChanged();
        }

        private void BeginMove(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
        }

        private void resizeGrip_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HTBOTTOMRIGHT, 0);
        }

        private void resizeGrip_Paint(object sender, PaintEventArgs e)
        {
            using (Pen pen = new Pen(Color.FromArgb(135, 120, 82)))
            {
                e.Graphics.DrawLine(pen, 5, 14, 14, 5);
                e.Graphics.DrawLine(pen, 10, 19, 19, 10);
            }
        }

        private void headerPanel_MouseDown(object sender, MouseEventArgs e)
        {
            BeginMove(sender, e);
        }

        private void colorButton_Click(object sender, EventArgs e)
        {
            ShowColorMenu(colorButton, false);
        }

        private void topButton_Click(object sender, EventArgs e)
        {
            application.ToggleAllTopMost();
        }

        private void minimizeButton_Click(object sender, EventArgs e)
        {
            SaveNow();
            Hide();
        }

        private void deleteButton_Click(object sender, EventArgs e)
        {
            minimizeButton_Click(sender,e);
        }

        private void editor_TextChanged(object sender, EventArgs e)
        {
            MarkChanged();
        }

        private void editor_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right)
                ShowColorMenu(editor, true);
        }

        private void saveTimer_Tick(object sender, EventArgs e)
        {
            saveTimer.Stop();
            application.SaveAll(false);
        }

        private void NoteWindow_Move(object sender, EventArgs e)
        {
            if (suppressClose) return;
            MarkChanged();
        }

        private void NoteWindow_Resize(object sender, EventArgs e)
        {
            LayoutChrome();
            if (suppressClose || editor == null) return;
            MarkChanged();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!suppressClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                minimizeButton_Click(this,EventArgs.Empty);
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.S)
            {
                application.SaveAll(true);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.V && ClipboardContainsImage())
            {
                PasteImage();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.N)
            {
                application.NewNote();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.W)
            {
                minimizeButton_Click(this,EventArgs.Empty);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.Up)
            {
                ChangeFontSize(1);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode == Keys.Down)
            {
                ChangeFontSize(-1);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_GETMINMAXINFO)
            {
                MINMAXINFO info = (MINMAXINFO)Marshal.PtrToStructure(m.LParam, typeof(MINMAXINFO));
                info.ptMinTrackSize = new Point(260, 180);
                Marshal.StructureToPtr(info, m.LParam, false);
                return;
            }

            base.WndProc(ref m);
            if (m.Msg == WM_NCHITTEST && m.Result.ToInt32() == HTCLIENT)
            {
                Point client = PointToClient(new Point((int)m.LParam));
                if (client.X >= ClientSize.Width - 14 && client.Y >= ClientSize.Height - 14)
                    m.Result = (IntPtr)HTBOTTOMRIGHT;
            }
        }
    }
}
