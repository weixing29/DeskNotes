using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskNotes
{
    internal sealed class SettingsDialog : Form
    {
        private readonly NumericUpDown intervalInput;
        private readonly NumericUpDown retentionInput;
        private readonly CheckBox topMostInput;
        private readonly CheckBox startupInput;
        private readonly CheckBox confirmDeleteInput;
        private readonly AppSettings settings;

        internal SettingsDialog(AppSettings settings)
        {
            this.settings = settings;
            Text = "DeskNotes 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(440, 380);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.White;

            Label title = new Label
            {
                Text = "备份与显示",
                Font = new Font("Segoe UI Semibold", 15f, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = Color.FromArgb(38, 38, 38),
                AutoSize = true,
                Location = new Point(22, 18)
            };
            Controls.Add(title);

            TableLayoutPanel layout = new TableLayoutPanel
            {
                Location = new Point(22, 58),
                Size = new Size(396, 256),
                ColumnCount = 2,
                RowCount = 3,
                AutoSize = false,
                BackColor = Color.White
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 66));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34));

            AddInfoRow(layout, 0, "自动备份间隔", "应用运行时，每隔指定时间创建一个备份。", 76);
            intervalInput = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 1440,
                Value = Clamp(settings.BackupIntervalMinutes, 1, 1440),
                Width = 95,
                Anchor = AnchorStyles.Right,
                AccessibleName = "自动备份间隔（分钟）"
            };
            layout.Controls.Add(intervalInput, 1, 0);

            AddInfoRow(layout, 1, "保留备份数量", "超过数量后自动删除最旧的备份。", 76);
            retentionInput = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 365,
                Value = Clamp(settings.BackupRetentionCount, 1, 365),
                Width = 95,
                Anchor = AnchorStyles.Right,
                AccessibleName = "保留备份数量"
            };
            layout.Controls.Add(retentionInput, 1, 1);

            topMostInput = new CheckBox
            {
                Text = "便笺始终置顶",
                Checked = settings.AlwaysOnTop,
                AutoSize = true,
                AccessibleName = "便笺始终置顶"
            };
            startupInput = new CheckBox
            {
                Text = "登录 Windows 后自动启动",
                Checked = settings.RunAtStartup,
                AutoSize = true,
                AccessibleName = "登录 Windows 后自动启动"
            };
            confirmDeleteInput = new CheckBox
            {
                Text = "删除便笺前确认",
                Checked = settings.ConfirmBeforeDelete,
                AutoSize = true,
                AccessibleName = "删除便笺前确认"
            };
            Panel options = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) };
            options.Controls.Add(topMostInput);
            topMostInput.Location = new Point(0, 4);
            startupInput.Location = new Point(0, 34);
            confirmDeleteInput.Location = new Point(0, 64);
            options.Controls.Add(startupInput);
            options.Controls.Add(confirmDeleteInput);
            layout.Controls.Add(options, 0, 2);
            layout.SetColumnSpan(options, 2);
            while (layout.RowStyles.Count < 3)
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
            layout.RowStyles[2].Height = 104;
            Controls.Add(layout);

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Bottom,
                Height = 58,
                Padding = new Padding(0, 10, 22, 10),
                BackColor = Color.FromArgb(248, 249, 251)
            };
            Button cancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Width = 88,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                AccessibleName = "取消设置"
            };
            Button save = new Button
            {
                Text = "保存",
                DialogResult = DialogResult.OK,
                Width = 88,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(245, 197, 66),
                ForeColor = Color.FromArgb(48, 42, 24),
                AccessibleName = "保存设置"
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(save);
            Controls.Add(buttons);
            AcceptButton = save;
            CancelButton = cancel;
        }

        internal AppSettings ResultSettings
        {
            get
            {
                AppSettings result = new AppSettings
                {
                    BackupIntervalMinutes = (int)intervalInput.Value,
                    BackupRetentionCount = (int)retentionInput.Value,
                    AlwaysOnTop = topMostInput.Checked,
                    RunAtStartup = startupInput.Checked,
                    ConfirmBeforeDelete = confirmDeleteInput.Checked
                };
                return result;
            }
        }

        private static void AddInfoRow(TableLayoutPanel layout, int row, string heading, string description, int height)
        {
            Panel panel = new Panel { Dock = DockStyle.Fill };
            Label title = new Label
            {
                Text = heading,
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 10f, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = Color.FromArgb(38, 38, 38),
                Location = new Point(0, 4)
            };
            Label detail = new Label
            {
                Text = description,
                AutoSize = false,
                Width = 245,
                Height = 34,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular, GraphicsUnit.Point),
                ForeColor = Color.FromArgb(102, 102, 102),
                Location = new Point(0, 26)
            };
            panel.Controls.Add(title);
            panel.Controls.Add(detail);
            layout.Controls.Add(panel, 0, row);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        }

        private static int Clamp(int value, int min, int max)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }
}
