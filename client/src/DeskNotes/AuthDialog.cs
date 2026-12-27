using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeskNotes
{
    internal sealed class AuthDialog : Form
    {
        private readonly TextBox usernameInput;
        private readonly TextBox passwordInput;
        private readonly Label errorLabel;
        private bool registerMode;

        internal AuthDialog()
        {
            Text = "DeskNotes 云账户";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ClientSize = new Size(430, 280);
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = Color.White;

            Label title = new Label
            {
                Text = CloudApi.IsOfficialServer?"登录或注册官方云账户":"登录或注册自建云账户",
                Font = new Font("Segoe UI Semibold", 15f, FontStyle.Regular, GraphicsUnit.Point),
                AutoSize = true,
                Location = new Point(24, 20)
            };
            Controls.Add(title);

            Label usernameLabel = new Label
            {
                Text = "用户名",
                AutoSize = true,
                Location = new Point(24, 70)
            };
            usernameInput = new TextBox
            {
                Location = new Point(24, 92),
                Width = 382,
                Height = 30,
                Font = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Point),
                AccessibleName = "用户名"
            };
            Label passwordLabel = new Label
            {
                Text = "密码（至少 8 位）",
                AutoSize = true,
                Location = new Point(24, 136)
            };
            passwordInput = new TextBox
            {
                Location = new Point(24, 158),
                Width = 382,
                Height = 30,
                UseSystemPasswordChar = true,
                Font = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Point),
                AccessibleName = "密码"
            };
            errorLabel = new Label
            {
                Text = string.Empty,
                ForeColor = Color.FromArgb(190, 45, 45),
                AutoSize = false,
                Width = 382,
                Height = 34,
                Location = new Point(24, 196)
            };
            Controls.Add(usernameLabel);
            Controls.Add(usernameInput);
            Controls.Add(passwordLabel);
            Controls.Add(passwordInput);
            Controls.Add(errorLabel);

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Bottom,
                Height = 58,
                Padding = new Padding(0, 10, 24, 10),
                BackColor = Color.FromArgb(248, 249, 251)
            };
            Button cancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Width = 88,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            Button register = new Button
            {
                Text = "注册",
                Width = 88,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            Button login = new Button
            {
                Text = "登录",
                DialogResult = DialogResult.OK,
                Width = 88,
                Height = 34,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(245, 197, 66),
                ForeColor = Color.FromArgb(48, 42, 24)
            };
            register.Click += register_Click;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(register);
            buttons.Controls.Add(login);
            Controls.Add(buttons);
            AcceptButton = login;
            CancelButton = cancel;
        }

        internal string Username { get { return usernameInput.Text.Trim(); } }
        internal string Password { get { return passwordInput.Text; } }
        internal bool IsRegister { get { return registerMode; } }

        internal void ShowError(string message)
        {
            errorLabel.Text = message;
        }

        private void register_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Username) || Password.Length < 8)
            {
                ShowError("请填写用户名和至少 8 位密码。");
                return;
            }
            registerMode = true;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
