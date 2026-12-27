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
            var theme=ModernTheme.Load();
            Text = "DeskNotes 云账户";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize = new Size(470, 374);
            Font = ModernUi.Font(10,false);
            BackColor = theme.Canvas;
            ForeColor=theme.Ink;
            var mark=new ModernMark {Text="D",Font=ModernUi.Font(22,true),BackColor=theme.Accent,ForeColor=theme.AccentInk,TextAlign=ContentAlignment.MiddleCenter,Location=new Point(24,21),Size=new Size(48,48)};
            Controls.Add(mark);
            var title=new Label {Text=CloudApi.IsOfficialServer?"DeskNotes 官方云账户":"DeskNotes 自建云账户",Font=ModernUi.Font(16,true),AutoSize=true,Location=new Point(85,21),ForeColor=theme.Ink};
            Controls.Add(title);
            var subtitle=new Label {Text="欢迎回来  ·  同步你的个人笔记",AutoSize=true,Font=ModernUi.Font(10,false),Location=new Point(87,50),ForeColor=theme.Muted};
            Controls.Add(subtitle);
            var card=new ModernCard {Location=new Point(24,87),Size=new Size(422,211),BackColor=theme.Surface};
            var usernameLabel=new Label {Text="用户名",AutoSize=true,Location=new Point(16,12),ForeColor=theme.Ink};
            usernameInput=new TextBox {Location=new Point(12,9),Width=365,BorderStyle=BorderStyle.None,BackColor=theme.Rail,ForeColor=theme.Ink,Font=ModernUi.Font(11,false),AccessibleName="用户名"};
            var userBox=new ModernCard {Location=new Point(16,37),Size=new Size(390,43),BackColor=theme.Rail};userBox.Controls.Add(usernameInput);
            var passwordLabel=new Label {Text="密码（至少 8 位）",AutoSize=true,Location=new Point(16,93),ForeColor=theme.Ink};
            passwordInput=new TextBox {Location=new Point(12,9),Width=365,BorderStyle=BorderStyle.None,BackColor=theme.Rail,ForeColor=theme.Ink,UseSystemPasswordChar=true,Font=ModernUi.Font(11,false),AccessibleName="密码"};
            var pwdBox=new ModernCard {Location=new Point(16,118),Size=new Size(390,43),BackColor=theme.Rail};pwdBox.Controls.Add(passwordInput);
            errorLabel=new Label {Text="",ForeColor=theme==ModernTheme.Themes[5]?Color.LightPink:Color.FromArgb(157,40,61),AutoSize=false,Width=390,Height=42,Location=new Point(16,165)};
            card.Controls.AddRange(new Control[]{usernameLabel,userBox,passwordLabel,pwdBox,errorLabel});
            Controls.Add(card);
            var buttons=new FlowLayoutPanel {FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Bottom,Height=64,Padding=new Padding(0,6,20,10),BackColor=theme.Canvas};
            var cancel=new ModernButton("取消",96,false){DialogResult=DialogResult.Cancel,Theme=theme};
            var register=new ModernButton("注册新账户",128,false){Theme=theme};
            var login=new ModernButton("登录",100,true){DialogResult=DialogResult.OK,Theme=theme};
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
