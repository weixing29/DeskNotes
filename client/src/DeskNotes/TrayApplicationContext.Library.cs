using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using System.Runtime.Serialization.Json;
namespace DeskNotes {
 internal sealed partial class TrayApplicationContext {
  private int libraryRevision;
  private DateTime lastBridgeStart=DateTime.MinValue;
  private System.Diagnostics.Process bridgeProcess;
  private void RunSourceBridge() {
   if((DateTime.UtcNow-lastBridgeStart).TotalMinutes<5)return;
   if(!File.Exists(Path.Combine(AppPaths.Root,"import-inbox.json")) && !File.Exists(Path.Combine(AppPaths.Root,"source-bridge-enabled.txt")))return;
   try{
    if(bridgeProcess!=null && !bridgeProcess.HasExited)return;
    if(bridgeProcess!=null)bridgeProcess.Dispose();
    string script=Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"source_bridge.py");
    string python=Environment.GetEnvironmentVariable("DESKNOTES_PYTHONW"); if(string.IsNullOrWhiteSpace(python))python=@"C:\Python313\pythonw.exe";
    if(!File.Exists(script)||!File.Exists(python))return;
    var bridgeInfo=new System.Diagnostics.ProcessStartInfo{FileName=python,Arguments="\""+script+"\"",UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden}; bridgeInfo.EnvironmentVariables["DESKNOTES_DATA_DIR"]=AppPaths.Root;bridgeProcess=System.Diagnostics.Process.Start(bridgeInfo);
    lastBridgeStart=DateTime.UtcNow;
   }catch{}
  }
  private DateTime lastImportWrite = DateTime.MinValue;
  private static string HashText(string text) {
   using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text??""))).Replace("-","").ToLowerInvariant();
  }
  private static bool MatchesSourceHash(string value,string hash) { string body=value??""; string lf=body.Replace("\r\n","\n").Replace("\r","\n"); return HashText(body)==hash || HashText(lf)==hash || HashText(lf.Replace("\n","\r\n"))==hash; }
  private void CheckImportedNotes() {
   if(IsProfileLocked)return;
   RunSourceBridge();
   string path=Path.Combine(AppPaths.Root,"import-inbox.json");
   if(!File.Exists(path))return;
   try {
    DateTime updated=File.GetLastWriteTimeUtc(path);if(updated<=lastImportWrite)return;
    StoredData batch;
    using(var f=File.OpenRead(path))batch=(StoredData)new DataContractJsonSerializer(typeof(StoredData)).ReadObject(f);
    if(batch==null || batch.Notes==null)return;
    bool changed=false;
    foreach(var note in batch.Notes){
     if(note==null || note.Deleted || string.IsNullOrWhiteSpace(note.Id) || string.IsNullOrWhiteSpace(note.SourceHash))continue;
     NoteData existing;
     if(libraryNotes.TryGetValue(note.Id,out existing)){
      if(existing.Deleted || existing.SourceHash==note.SourceHash)continue;
      if(!MatchesSourceHash(existing.Text,existing.SourceHash) || FindNoteWindow(existing.Id)!=null){
       note.Id=HashText(note.Id+"|"+note.SourceHash).Substring(0,32);
       if(libraryNotes.ContainsKey(note.Id))continue;
       note.Title=(note.Title??"导入笔记")+"（来源更新，保留原编辑）";
      }else{
       note.CategoryLocked=existing.CategoryLocked; if(existing.CategoryLocked)note.Category=existing.Category;
      }
     }
     note.ModifiedUtc=DateTime.UtcNow;NoteClassifier.Apply(note);libraryNotes[note.Id]=note;changed=true;
    }
    if(changed){libraryRevision++;SaveAll(false);ShowBalloon("DeskNotes","来源笔记已更新并自动分类。",ToolTipIcon.Info);}
    lastImportWrite=updated;
   } catch {}
  }
  private void ShowLibrary(){
   using(var f=new Form {Text="DeskNotes "+UpdateService.CurrentVersion.ToString(3)+" · 笔记库",Width=1080,Height=720,MinimumSize=new Size(840,480),StartPosition=FormStartPosition.CenterScreen,Font=new Font("Microsoft YaHei UI",10f),BackColor=Color.FromArgb(245,247,250)}){
    var head=new FlowLayoutPanel{Dock=DockStyle.Top,Height=64,Padding=new Padding(10),WrapContents=false,AutoScroll=true};
    var category=new ComboBox{Width=155,DropDownStyle=ComboBoxStyle.DropDownList};category.Items.Add("全部分类");category.Items.AddRange(NoteClassifier.Categories);category.SelectedIndex=0;
    var source=new ComboBox{Width=116,DropDownStyle=ComboBoxStyle.DropDownList};source.Items.AddRange(new object[]{"全部来源","Windows便笺","Obsidian","DeskNotes"});source.SelectedIndex=0;
    var query=new TextBox{Width=170};var count=new Label{AutoSize=true,Padding=new Padding(5,6,0,0)};
    var sync=new Button{Text="立即同步",AutoSize=true};var login=new Button{Text="云账户",AutoSize=true};var add=new Button{Text="新建便笺",AutoSize=true};var upgrade=new Button{Text=UpdateButtonText,AutoSize=true};var admin=new Button{Text="管理后台",AutoSize=true};
    head.Controls.AddRange(new Control[]{category,source,new Label{Text="搜索",AutoSize=true,Padding=new Padding(4,7,0,0)},query,sync,login,add,upgrade,admin});
    var list=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,MultiSelect=false};
    list.Columns.Add("笔记标题",310); list.Columns.Add("分类",135); list.Columns.Add("来源",100);list.Columns.Add("修改时间",125);
    var split=new SplitContainer{Dock=DockStyle.Fill};split.Panel1.Controls.Add(list);
    var preview=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,Font=new Font("Microsoft YaHei UI",11f)};split.Panel2.Controls.Add(preview);
    var bottom=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=56,Padding=new Padding(10),WrapContents=false};
    var open=new Button{Text="打开 / 编辑",AutoSize=true};var overrideCat=new ComboBox{Width=160,DropDownStyle=ComboBoxStyle.DropDownList};overrideCat.Items.Add("自动分类");overrideCat.Items.AddRange(NoteClassifier.Categories);overrideCat.SelectedIndex=0;
    var apply=new Button{Text="应用分类",AutoSize=true};var hideAll=new Button{Text="隐藏全部便笺",AutoSize=true};var info=new Button{Text="设备信息",AutoSize=true};var serverSettings=new Button{Text="服务器设置",AutoSize=true};bottom.Controls.AddRange(new Control[]{open,overrideCat,apply,hideAll,info,serverSettings,count});serverSettings.Click+=delegate{ConfigureCloudServer();};info.Click+=delegate{ShowDeviceInfo();};hideAll.Click+=delegate{HideAllNotes();f.Close();};
    f.Controls.Add(split);f.Controls.Add(bottom);f.Controls.Add(head);
    f.Shown+=delegate{split.SplitterDistance=Math.Min(split.Width-220,670);};
    Func<NoteData> selected=delegate{return list.SelectedItems.Count==0?null:(NoteData)list.SelectedItems[0].Tag;};
    int seenRevision = -1;
    Action refresh=delegate{seenRevision=libraryRevision;
      string old=selected()==null?null:selected().Id;
      string term=query.Text.Trim();int total=libraryNotes.Values.Count(n=>!n.Deleted);
      list.BeginUpdate();list.Items.Clear();
      foreach(var n in libraryNotes.Values.Where(n=>!n.Deleted).OrderByDescending(n=>n.ModifiedUtc)){
       NoteClassifier.Apply(n);
       if(category.SelectedIndex>0 && n.Category!=(string)category.SelectedItem)continue;
       if(source.SelectedIndex>0 && n.Source!=(string)source.SelectedItem)continue;
       if(term.Length>0 && (n.Title??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)<0 && (n.Text??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)<0 && (n.Category??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
       var item=new ListViewItem(new[]{NoteClassifier.DisplayTitle(n),n.Category??"",n.Source??"",n.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm")});item.Tag=n;list.Items.Add(item);if(n.Id==old)item.Selected=true;
      }
      list.EndUpdate();count.Text="v"+UpdateService.CurrentVersion.ToString(3)+" · "+list.Items.Count+" / "+total+" 篇 · "+(cloudSync==null?"未登录":cloudSync.Status);if(selected()==null)preview.Clear();
    };
    list.SelectedIndexChanged+=delegate{var n=selected();preview.Text=n==null?"":NoteClassifier.IsSensitive(n)?"私密笔记，点击“打开 / 编辑”查看。":(n.Text??"");if(n!=null)overrideCat.SelectedItem=n.CategoryLocked?n.Category:"自动分类";};
    Action openSelected=delegate{var n=selected();if(n!=null){f.Close();CreateNoteWindow(n,true);}};
    open.Click+=delegate{openSelected();};list.DoubleClick+=delegate{openSelected();};
    apply.Click+=delegate{var n=selected();if(n==null)return;n.CategoryLocked=overrideCat.SelectedIndex>0;n.Category=n.CategoryLocked?(string)overrideCat.SelectedItem:null;NoteClassifier.Apply(n);n.ModifiedUtc=DateTime.UtcNow;SaveAll(false);refresh();};
    category.SelectedIndexChanged+=delegate{refresh();};source.SelectedIndexChanged+=delegate{refresh();};query.TextChanged+=delegate{refresh();};
    sync.Click+=delegate{SaveAll(false);SyncNow();refresh();};login.Click+=delegate{ShowAccount();refresh();};add.Click+=delegate{f.Close();NewNote();};upgrade.Click+=delegate{CheckForUpdate(false);};admin.Click+=delegate{OpenAdminPage();};
    using(var timer=new Timer{Interval=5000}){timer.Tick+=delegate{if(!f.IsDisposed && !overrideCat.DroppedDown && seenRevision!=libraryRevision)refresh(); if(!f.IsDisposed) upgrade.Text=UpdateButtonText; if(!f.IsDisposed)count.Text="v"+UpdateService.CurrentVersion.ToString(3)+" · "+list.Items.Count+" / "+libraryNotes.Values.Count(n=>!n.Deleted)+" 篇 · "+(cloudSync==null?"未登录":cloudSync.Status);};timer.Start();refresh();f.ShowDialog();timer.Stop();}
   }
  }
 }
}
