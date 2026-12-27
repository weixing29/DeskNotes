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
   if(IsProfileLocked){ShowAccount();if(IsProfileLocked)return;}
   if(activeLibraryForm!=null && !activeLibraryForm.IsDisposed){activeLibraryForm.Activate();return;}
   var theme=ModernTheme.Load();
   using(var f=new Form{Text="DeskNotes "+UpdateService.CurrentVersion.ToString(3)+" · 笔记工作台",Width=1160,Height=750,MinimumSize=new Size(920,530),StartPosition=FormStartPosition.CenterScreen,Font=ModernUi.Font(10,false),AutoScaleMode=AutoScaleMode.Dpi}){
    activeLibraryForm=f;f.FormClosed+=delegate{if(activeLibraryForm==f)activeLibraryForm=null;};
    var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(14,8,14,8)};
    shell.RowStyles.Add(new RowStyle(SizeType.Absolute,63));shell.RowStyles.Add(new RowStyle(SizeType.Absolute,46));shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
    f.Controls.Add(shell);
    var brandRow=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(6,0,6,0)};
    brandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));brandRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,345));shell.Controls.Add(brandRow,0,0);
    var brand=new Panel{Dock=DockStyle.Fill};brandRow.Controls.Add(brand,0,0);
    var mark=new ModernMark{Text="D",Font=ModernUi.Font(20,true),TextAlign=ContentAlignment.MiddleCenter,Size=new Size(44,44),Location=new Point(0,7)};ModernUi.RegionFor(mark,13);brand.Controls.Add(mark);
    var title=new Label{Text="DeskNotes",Font=ModernUi.Font(17,true),AutoSize=true,Location=new Point(57,5)};brand.Controls.Add(title);
    var subtitle=new Label{Text="你的灵感与生活，由你整理。",Font=ModernUi.Font(9,false),AutoSize=true,Location=new Point(59,36)};brand.Controls.Add(subtitle);
    var topActions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Padding=new Padding(0,5,0,0)};
    brandRow.Controls.Add(topActions,1,0);
    var add=new ModernButton("＋ 新建便笺",116,true);
    var themes=new ModernCombo{Width=145,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,Margin=new Padding(6,7,6,3),AccessibleName="界面主题"};themes.Items.AddRange(ModernTheme.Themes);themes.SelectedItem=theme;
    topActions.Controls.Add(add);topActions.Controls.Add(themes);
    var toolbar=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true,Margin=new Padding(3,0,3,0)};
    shell.Controls.Add(toolbar,0,1);
    var sync=new ModernButton("立即同步",100,false);var login=new ModernButton("云账户",90,false);
    var profiles=new ModernButton("切换资料库",110,false);
    var upgrade=new ModernButton(UpdateButtonText,122,false);var admin=new ModernButton("管理后台",94,false);var device=new ModernButton("设备信息",94,false);var serverSettings=new ModernButton("服务器设置",108,false);var hideAll=new ModernButton("隐藏全部便笺",122,false);
    toolbar.Controls.AddRange(new Control[]{sync,login,upgrade,device,serverSettings,profiles,admin,hideAll});
    var columns=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty};
    columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,236));columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,51));columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,49));shell.Controls.Add(columns,0,2);
    var side=new ModernCard{Dock=DockStyle.Fill,Padding=new Padding(12,13,12,12)};
    var middle=new ModernCard{Dock=DockStyle.Fill,Padding=new Padding(14)};
    var right=new ModernCard{Dock=DockStyle.Fill,Padding=new Padding(14)};
    columns.Controls.Add(side,0,0);columns.Controls.Add(middle,1,0);columns.Controls.Add(right,2,0);
    var sideHead=new Label{Text="我的笔记  /  分类",Dock=DockStyle.Top,Height=38,Font=ModernUi.Font(10,true),TextAlign=ContentAlignment.MiddleLeft};
    var category=new ModernList{ItemHeight=37,AccessibleName="分类"}; var catTip=new ToolTip(); int lastCat=-2; category.MouseMove+=delegate(object sender,MouseEventArgs e){int i=category.IndexFromPoint(e.Location);if(i!=lastCat){lastCat=i;catTip.SetToolTip(category,i>=0?category.Items[i].ToString():null);}};f.Disposed+=delegate{catTip.Dispose();};category.Items.Add("全部分类");category.Items.AddRange(NoteClassifier.Categories);category.SelectedIndex=0;
    var localLabel=new Label{Text="●  本地记录 · 自动分类",Dock=DockStyle.Bottom,Height=31,Font=ModernUi.Font(9,false),TextAlign=ContentAlignment.MiddleLeft};
    side.Controls.Add(category);side.Controls.Add(localLabel);side.Controls.Add(sideHead);
    var midGrid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=Padding.Empty};
    midGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,42));midGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,46));midGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,38));midGrid.RowStyles.Add(new RowStyle(SizeType.Percent,100));middle.Controls.Add(midGrid);
    var listTitle=new Label{Text="所有笔记",Dock=DockStyle.Fill,Font=ModernUi.Font(15,true),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};midGrid.Controls.Add(listTitle,0,0);
    var searchBox=new ModernCard{Dock=DockStyle.Fill,Margin=new Padding(0,2,0,3),Padding=new Padding(12,8,10,5)};
    var query=new TextBox{BorderStyle=BorderStyle.None,Dock=DockStyle.Fill,AccessibleName="搜索笔记关键词",Font=ModernUi.Font(10,false)};
    var searchLabel=new Label{Dock=DockStyle.Left,Width=36,Text="搜索",TextAlign=ContentAlignment.TopLeft,Font=ModernUi.Font(9,false),Margin=Padding.Empty};searchBox.Controls.Add(query);searchBox.Controls.Add(searchLabel);midGrid.Controls.Add(searchBox,0,1);
    var filters=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty};
    var source=new ModernCombo{Width=143,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,Location=new Point(0,4),AccessibleName="笔记来源"};
    source.Items.AddRange(new object[]{"全部来源","Windows便笺","Obsidian","DeskNotes"});source.SelectedIndex=0;filters.Controls.Add(source);
    var metaCount=new Label{Text="0 篇",AutoEllipsis=true,TextAlign=ContentAlignment.MiddleRight,Anchor=AnchorStyles.Right|AnchorStyles.Top,Location=new Point(180,3),Width=90,Height=30};filters.Controls.Add(metaCount);filters.Resize+=delegate{metaCount.Left=Math.Max(147,filters.ClientSize.Width-metaCount.Width);};midGrid.Controls.Add(filters,0,2);
    var list=new ModernList{ItemHeight=68,AccessibleName="笔记列表"};midGrid.Controls.Add(list,0,3);
    var previewGrid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Margin=Padding.Empty};
    previewGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,28));previewGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));previewGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,46));previewGrid.RowStyles.Add(new RowStyle(SizeType.Percent,100));previewGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,83));right.Controls.Add(previewGrid);
    var eyebrow=new Label{Dock=DockStyle.Fill,Text="NOTE  /  阅读预览",Font=ModernUi.Font(9,true),TextAlign=ContentAlignment.MiddleLeft};previewGrid.Controls.Add(eyebrow,0,0);
    var previewTitle=new Label{Dock=DockStyle.Fill,Text="选择一篇笔记",Font=ModernUi.Font(16,true),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};previewGrid.Controls.Add(previewTitle,0,1);
    var previewMeta=new Label{Dock=DockStyle.Fill,Text="你的创意灵感都在这里。",Font=ModernUi.Font(9,false),AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};previewGrid.Controls.Add(previewMeta,0,2);
    var preview=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,Font=ModernUi.Font(11,false),AccessibleName="笔记预览"};previewGrid.Controls.Add(preview,0,3);
    var previewActions=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true,AutoScroll=true,Margin=new Padding(0,4,0,0)};
    var open=new ModernButton("打开 / 编辑",118,true);var overrideCat=new ModernCombo{Width=144,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,Margin=new Padding(3,7,3,0),AccessibleName="手动设置分类"};overrideCat.Items.Add("自动分类");overrideCat.Items.AddRange(NoteClassifier.Categories);overrideCat.SelectedIndex=0;
    var apply=new ModernButton("应用分类",94,false);previewActions.Controls.AddRange(new Control[]{open,overrideCat,apply});previewGrid.Controls.Add(previewActions,0,4);
    var count=new Label{Dock=DockStyle.Fill,AutoEllipsis=true,Padding=new Padding(8,0,0,0),TextAlign=ContentAlignment.MiddleLeft,Font=ModernUi.Font(9,false)};shell.Controls.Add(count,0,3);
    var categoryCounts=new System.Collections.Generic.Dictionary<string,int>();
    using(var strong=ModernUi.Font(10,true))using(var small=ModernUi.Font(9,false))using(var regular=ModernUi.Font(10,false))using(var iconFont=ModernUi.Font(12,true)){
    category.DrawItem+=delegate(object sender,DrawItemEventArgs e){
     if(e.Index<0)return;var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;using(var b=new SolidBrush(theme.Rail))g.FillRectangle(b,e.Bounds);bool chosen=(e.State&DrawItemState.Selected)!=0;var box=e.Bounds;box.Inflate(-1,-2);if(chosen)ModernUi.Fill(g,theme.Soft,box,9);
     string name=category.Items[e.Index].ToString();int n;categoryCounts.TryGetValue(name,out n);
     ModernUi.Text(g,e.Index==0?"▤":"○",iconFont,chosen?theme.Accent:theme.Muted,new Rectangle(box.Left+6,box.Top,22,box.Height),TextFormatFlags.Left);
     ModernUi.Text(g,name,chosen?strong:regular,theme.Ink,new Rectangle(box.Left+28,box.Top,Math.Max(1,box.Width-54),box.Height),TextFormatFlags.Left);
     ModernUi.Text(g,n.ToString(),small,theme.Muted,new Rectangle(box.Right-26,box.Top,22,box.Height),TextFormatFlags.Right);
     if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
    };
    list.DrawItem+=delegate(object sender,DrawItemEventArgs e){
     if(e.Index<0)return;var g=e.Graphics;g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;var box=e.Bounds;using(var b=new SolidBrush(theme.Surface))g.FillRectangle(b,box);box.Inflate(-1,-3);var n=((ModernNoteRow)list.Items[e.Index]).Note;bool chosen=(e.State&DrawItemState.Selected)!=0;
     if(chosen)ModernUi.Fill(g,theme.Soft,box,11);else using(var pen=new Pen(theme.Border))g.DrawLine(pen,box.Left+8,box.Bottom,box.Right-8,box.Bottom);
     var tile=new Rectangle(box.Left+9,box.Top+10,38,38);
     var color=NotePalette.Find(n.Color);ModernUi.Fill(g,color.Header,tile,10);ModernUi.Text(g,NoteClassifier.IsSensitive(n)?"密":"≡",iconFont,Color.FromArgb(55,62,49),tile,TextFormatFlags.HorizontalCenter);
     var width=Math.Max(1,box.Width-65);
     ModernUi.Text(g,NoteClassifier.DisplayTitle(n),strong,theme.Ink,new Rectangle(box.Left+56,box.Top+5,width,24),TextFormatFlags.Left);
     ModernUi.Text(g,(n.Category??"")+"  ·  "+(n.Source??"")+"  ·  "+n.ModifiedUtc.ToLocalTime().ToString("MM-dd HH:mm"),small,theme.Muted,new Rectangle(box.Left+56,box.Top+30,width,24),TextFormatFlags.Left);
     if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
    };
    Action applyTheme=delegate{
     f.BackColor=shell.BackColor=brandRow.BackColor=brand.BackColor=topActions.BackColor=toolbar.BackColor=columns.BackColor=count.BackColor=theme.Canvas;
     title.ForeColor=theme.Ink;subtitle.ForeColor=count.ForeColor=theme.Muted;mark.BackColor=theme.Accent;mark.ForeColor=theme.AccentInk;
     side.BackColor=category.BackColor=sideHead.BackColor=localLabel.BackColor=theme.Rail;sideHead.ForeColor=theme.Ink;localLabel.ForeColor=theme.Muted;
     middle.BackColor=midGrid.BackColor=filters.BackColor=listTitle.BackColor=metaCount.BackColor=list.BackColor=theme.Surface;
     right.BackColor=previewGrid.BackColor=previewActions.BackColor=previewTitle.BackColor=previewMeta.BackColor=eyebrow.BackColor=preview.BackColor=theme.Surface;
     listTitle.ForeColor=previewTitle.ForeColor=preview.ForeColor=theme.Ink;metaCount.ForeColor=previewMeta.ForeColor=eyebrow.ForeColor=theme.Muted;
     searchBox.BackColor=query.BackColor=searchLabel.BackColor=theme.Rail;searchLabel.ForeColor=theme.Muted;query.ForeColor=theme.Ink;
     foreach(var c in new ComboBox[]{themes,source,overrideCat}){c.BackColor=theme.Rail;c.ForeColor=theme.Ink;((ModernCombo)c).Theme=theme;c.Invalidate();}
     foreach(var c in new ModernButton[]{add,sync,login,upgrade,admin,device,serverSettings,profiles,hideAll,open,apply}){c.Theme=theme;c.Invalidate();}
     category.Invalidate();list.Invalidate();f.Invalidate(true);
    };
    themes.SelectedIndexChanged+=delegate{theme=(ModernTheme)themes.SelectedItem;theme.Save();applyTheme();};
    Func<NoteData> selected=delegate{var item=list.SelectedItem as ModernNoteRow;return item==null?null:item.Note;};
    int seenRevision=-1;
    Action showPreview=delegate{
     var n=selected();previewTitle.Text=n==null?"选择一篇笔记":NoteClassifier.DisplayTitle(n);
     previewMeta.Text=n==null?"你的创意灵感都在这里。":(n.Category??"")+"  ·  "+(n.Source??"")+Environment.NewLine+n.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
     preview.Text=n==null?"":NoteClassifier.IsSensitive(n)?"私密笔记，点击“打开 / 编辑”查看。":(n.Text??"");
     open.Enabled=apply.Enabled=overrideCat.Enabled=n!=null;if(n!=null){overrideCat.SelectedItem=n.CategoryLocked?n.Category:"自动分类";if(overrideCat.SelectedIndex<0)overrideCat.SelectedIndex=0;}
    };
    Action status=delegate{count.Text="●  DeskNotes v"+UpdateService.CurrentVersion.ToString(3)+"     /     "+list.Items.Count+" / "+libraryNotes.Values.Count(n=>!n.Deleted)+" 篇     /     "+(cloudSync==null?"未登录":cloudSync.Status);};
    Action refresh=delegate{
     seenRevision=libraryRevision;string old=selected()==null?null:selected().Id;string term=query.Text.Trim();categoryCounts.Clear();int total=0;
     list.BeginUpdate();list.Items.Clear();int restore=-1;
     foreach(var n in libraryNotes.Values.Where(n=>!n.Deleted).OrderByDescending(n=>n.ModifiedUtc)){
      NoteClassifier.Apply(n);total++;string key=n.Category??"";int oldCount;categoryCounts.TryGetValue(key,out oldCount);categoryCounts[key]=oldCount+1;
      if(category.SelectedIndex>0&&n.Category!=(string)category.SelectedItem)continue;
      if(source.SelectedIndex>0&&n.Source!=(string)source.SelectedItem)continue;
      if(term.Length>0&&(n.Title??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)<0&&(n.Text??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)<0&&(n.Category??"").IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
      int i=list.Items.Add(new ModernNoteRow(n));if(n.Id==old)restore=i;
     }
     categoryCounts["全部分类"]=total;category.Invalidate();list.EndUpdate();if(restore>=0)list.SelectedIndex=restore;else if(list.Items.Count>0)list.SelectedIndex=0;listTitle.Text=category.SelectedIndex<=0?"所有笔记":category.SelectedItem.ToString();metaCount.Text=list.Items.Count+" 篇";showPreview();status();
    };
    list.SelectedIndexChanged+=delegate{showPreview();};
    Action openSelected=delegate{var n=selected();if(n!=null){f.Close();CreateNoteWindow(n,true);}};
    open.Click+=delegate{openSelected();};list.DoubleClick+=delegate{openSelected();};list.KeyDown+=delegate(object s,KeyEventArgs e){if(e.KeyCode==Keys.Enter){openSelected();e.Handled=true;}};
    apply.Click+=delegate{var n=selected();if(n==null)return;n.CategoryLocked=overrideCat.SelectedIndex>0;n.Category=n.CategoryLocked?(string)overrideCat.SelectedItem:null;NoteClassifier.Apply(n);n.ModifiedUtc=DateTime.UtcNow;SaveAll(false);refresh();};
    category.SelectedIndexChanged+=delegate{refresh();};source.SelectedIndexChanged+=delegate{refresh();};query.TextChanged+=delegate{refresh();};
    sync.Click+=delegate{SaveAll(false);SyncNow();refresh();};login.Click+=delegate{ShowAccount();refresh();};add.Click+=delegate{f.Close();NewNote();};upgrade.Click+=delegate{CheckForUpdate(false);};admin.Click+=delegate{OpenAdminPage();};device.Click+=delegate{ShowDeviceInfo();};serverSettings.Click+=delegate{ConfigureCloudServer();};profiles.Click+=delegate{ShowProfileManager();};hideAll.Click+=delegate{HideAllNotes();f.Close();};
    applyTheme();
    using(var timer=new Timer{Interval=5000}){timer.Tick+=delegate{if(!f.IsDisposed&&!overrideCat.DroppedDown&&seenRevision!=libraryRevision)refresh();if(!f.IsDisposed){upgrade.Text=UpdateButtonText;status();}};timer.Start();refresh();f.ShowDialog();timer.Stop();}
    }
   }
  }
 }
}

