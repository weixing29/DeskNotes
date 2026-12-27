using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskNotes
{
    internal sealed partial class NoteWindow : Form
    {
        private readonly TrayApplicationContext application;
        private readonly NoteData data;
        private readonly Panel headerPanel;
        private readonly Panel contentPanel;
        private readonly Panel footerPanel;
        private readonly Label titleLabel;
        private readonly Label statusLabel;
        private readonly Label hintLabel;
        private readonly Panel resizeGrip;
        private readonly RichTextBox editor;
        private readonly Button colorButton;
        private readonly Button topButton;
        private readonly Button minimizeButton;
        private readonly Button deleteButton;
        private readonly Timer saveTimer;
        private bool suppressClose;
        private bool applyingRemote;

        internal NoteWindow(TrayApplicationContext application, NoteData data)
        {
            if (application == null) throw new ArgumentNullException("application");
            if (data == null) throw new ArgumentNullException("data");

            this.application = application;
            this.data = data;
            suppressClose = false;

            Text = "DeskNotes 便笺";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = false;
            TopMost = application.Settings.AlwaysOnTop;
            Size initialSize = GetVisibleSize(data.X, data.Y, data.Width, data.Height);
            ClientSize = initialSize;
            Location = GetVisibleLocation(data.X, data.Y, initialSize.Width, initialSize.Height);
            KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

            headerPanel = new Panel { Dock = DockStyle.Top, Height = 44 };
            contentPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 5, 14, 8) };
            footerPanel = new Panel { Dock = DockStyle.Bottom, Height = 28 };
            titleLabel = new Label
            {
                Text = "便笺 v"+UpdateService.CurrentVersion.ToString(3),
                AutoSize = false,
                Width = 120,
                Height = 24,
                Location = new Point(14, 10),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI Semibold", 10f, FontStyle.Regular, GraphicsUnit.Point)
            };
            statusLabel = new Label
            {
                Text = "已保存",
                AutoSize = false,
                Width = 150,
                Height = 20,
                Location = new Point(14, 4),
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point)
            };
            hintLabel = new Label
            {
                Text = "Ctrl+S 保存  ·  Ctrl+V 粘贴图片",
                AutoSize = false,
                Width = 250,
                Height = 20,
                Location = new Point(70, 4),
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Segoe UI", 8f, FontStyle.Regular, GraphicsUnit.Point)
            };

            resizeGrip = new Panel
            {
                Width = 20,
                Height = 20,
                Cursor = Cursors.SizeNWSE,
                BackColor = Color.Transparent,
                AccessibleName = "拖动调整便笺大小",
                AccessibleDescription = "按住鼠标左键拖动，可调整便笺宽度和高度。"
            };

            editor = new RichTextBox
            {
                AcceptsTab = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                WordWrap = true,
                BorderStyle = BorderStyle.None,
                Dock = DockStyle.Fill,
                DetectUrls = false,
                HideSelection = false,
                Font = new Font("Segoe UI", data.FontSize, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = Color.FromArgb(43, 43, 43),
                AccessibleName = "便笺内容",
                AccessibleDescription = "输入和编辑文字、粘贴图片，内容会自动保存。"
            };

            colorButton = CreateToolButton("●", "更改便笺颜色");
            topButton = CreateToolButton("置顶", "切换是否始终置顶");
            minimizeButton = CreateToolButton("—", "最小化到托盘");
            minimizeButton.Font = new Font("Segoe UI", 12f, FontStyle.Regular, GraphicsUnit.Point);
            deleteButton = CreateToolButton("×", "保存并最小化到托盘");
            deleteButton.Font = new Font("Segoe UI", 15f, FontStyle.Regular, GraphicsUnit.Point);

            headerPanel.Controls.Add(titleLabel);
            headerPanel.Controls.Add(colorButton);
            headerPanel.Controls.Add(topButton);
            headerPanel.Controls.Add(minimizeButton);
            headerPanel.Controls.Add(deleteButton);
            contentPanel.Controls.Add(editor);
            footerPanel.Controls.Add(statusLabel);
            footerPanel.Controls.Add(hintLabel);
            footerPanel.Controls.Add(resizeGrip);
            resizeGrip.BringToFront();
            Controls.Add(contentPanel);
            Controls.Add(headerPanel);
            Controls.Add(footerPanel);

            saveTimer = new Timer { Interval = 650 };

            ApplyColor();
            RefreshTopMostUi();
            LoadContent();
            WireEvents();
            LayoutChrome();
        }

        internal NoteData Data { get { return data; } }
        internal bool IsDirty { get; private set; }

        private static Button CreateToolButton(string text, string accessibleName)
        {
            Button button = new Button
            {
                Text = text,
                Width = 34,
                Height = 28,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.Transparent,
                ForeColor = Color.FromArgb(65, 58, 38),
                Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point),
                TextAlign = ContentAlignment.MiddleCenter,
                AccessibleName = accessibleName,
                TabStop = true
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 255, 255, 90);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(255, 255, 255, 130);
            return button;
        }

        private static Size GetVisibleSize(int x, int y, int width, int height)
        {
            Screen screen = Screen.FromPoint(new Point(x, y));
            Rectangle area = screen.WorkingArea;
            int visibleWidth = Math.Min(width, Math.Max(260, area.Width - 40));
            int visibleHeight = Math.Min(height, Math.Max(180, area.Height - 40));
            return new Size(visibleWidth, visibleHeight);
        }

        private static Point GetVisibleLocation(int x, int y, int width, int height)
        {
            Screen screen = Screen.FromPoint(new Point(x, y));
            Rectangle area = screen.WorkingArea;
            int left = Math.Max(area.Left + 12, Math.Min(x, area.Right - width - 12));
            int top = Math.Max(area.Top + 12, Math.Min(y, area.Bottom - height - 12));
            return new Point(left, top);
        }
    }
}
