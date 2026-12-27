using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
namespace DeskNotes {
 internal sealed partial class TrayApplicationContext {
    private Form activeLibraryForm;
    private bool IsProfileLocked {get {return File.Exists(Path.Combine(AppPaths.Root,"profile-locked.txt"));}}
    private void LockProfile(){try{if(File.Exists(Path.Combine(AppPaths.Root,"bound-account.txt")))File.WriteAllText(Path.Combine(AppPaths.Root,"profile-locked.txt"),"locked");}catch{}}
    private void UnlockProfile(){try{string f=Path.Combine(AppPaths.Root,"profile-locked.txt");if(File.Exists(f))File.Delete(f);}catch{}}
    private sealed class ProfileItem {
      internal string Id,Name;
      public override string ToString(){return Name+(Id==AppPaths.ActiveProfileId?"（当前）":"");}
    }
    private void ShowProfileManager(){
      if(AppPaths.OverrideRoot){ShowError("独立资料库","当前使用自定义数据目录，不能在此切换。");return;}
      using(Form f=new Form{Text="DeskNotes · 独立资料库",Width=590,Height=400,StartPosition=FormStartPosition.CenterScreen,Font=new Font("Microsoft YaHei UI",10f)}){
       var list=new ListBox{Dock=DockStyle.Fill};
       list.Items.Add(new ProfileItem{Id="default",Name="默认资料库"});
       string dir=Path.Combine(AppPaths.BaseRoot,"Profiles");Directory.CreateDirectory(dir);
       foreach(string folder in Directory.GetDirectories(dir)){
        string id=Path.GetFileName(folder);Guid parsed;if(!Guid.TryParseExact(id,"N",out parsed))continue;
        string name="独立资料库 "+id.Substring(0,8);try{string path=Path.Combine(folder,"profile-name.txt");if(File.Exists(path))name=File.ReadAllText(path).Trim();}catch{}
        list.Items.Add(new ProfileItem{Id=id,Name=name});
       }
       var top=new Label{Text="每个资料库独立存储、独立登录。切换不会复制任何笔记。",Height=50,Dock=DockStyle.Top,Padding=new Padding(12)};
       var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=80,Padding=new Padding(10),WrapContents=true};
       var choose=new Button{Text="切换到所选资料库",AutoSize=true};
       var nameInput=new TextBox{Width=170,MaxLength=48};
       var create=new Button{Text="新建空白资料库",AutoSize=true};
       bottom.Controls.AddRange(new Control[]{choose,new Label{Text="新资料库名称",AutoSize=true,Padding=new Padding(5,7,0,0)},nameInput,create});
       choose.Click+=delegate{var item=list.SelectedItem as ProfileItem;if(item!=null&&item.Id!=AppPaths.ActiveProfileId)SwitchProfile(item.Id);};
       create.Click+=delegate{
        string name=nameInput.Text.Trim();if(name.Length==0){MessageBox.Show("请输入资料库名称");return;}
        try{
          string id=Guid.NewGuid().ToString("N");string folder=AppPaths.ResolveProfile(AppPaths.BaseRoot,id);
          Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"profile-name.txt"),name);
          File.WriteAllText(Path.Combine(folder,"notes.json"),"{\"schemaVersion\":3,\"notes\":[]}");
          SwitchProfile(id);
        }catch(Exception ex){ShowError("新建资料库失败",ex.Message);}
       };
       f.Controls.Add(list);f.Controls.Add(bottom);f.Controls.Add(top);
       for(int i=0;i<list.Items.Count;i++)if(((ProfileItem)list.Items[i]).Id==AppPaths.ActiveProfileId)list.SelectedIndex=i;
       f.ShowDialog();
      }
    }
    private void SwitchProfile(string id) {
      if(MessageBox.Show("当前资料库会先保存并备份，然后重启到选定的独立资料库。原有笔记不会复制或删除。是否切换？","确认资料库切换",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
      string previous=AppPaths.ActiveProfileId;
      try{
       StoredData current=PersistNotes();storage.CreateBackup(current,settings.BackupRetentionCount);
       string target=AppPaths.ResolveProfile(AppPaths.BaseRoot,id);if(!Directory.Exists(target))throw new InvalidOperationException("目标资料库不存在。");
       string exe=Application.ExecutablePath;string script=Path.Combine(Path.GetTempPath(),"DeskNotes-profile-"+Guid.NewGuid().ToString("N")+".ps1");
       File.WriteAllText(script,"$ErrorActionPreference = 'Stop'\r\nWait-Process -Id "+Process.GetCurrentProcess().Id+" -ErrorAction SilentlyContinue\r\nStart-Process -FilePath '"+exe.Replace("'","''")+"'\r\n",new System.Text.UTF8Encoding(true));
       AppPaths.SetActiveProfile(id);
       try{Process.Start(new ProcessStartInfo{FileName="powershell.exe",Arguments="-NoProfile -ExecutionPolicy Bypass -File \""+script+"\"",CreateNoWindow=true,UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden});}
       catch{AppPaths.SetActiveProfile(previous);throw;}
       ExitApplication();
      }catch(Exception ex){ShowError("切换资料库失败",ex.Message);}
    }
 }
}
