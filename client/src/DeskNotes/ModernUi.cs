using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace DeskNotes
{
 internal sealed class ModernTheme {
  internal string Name;
  internal Color Canvas, Surface, Rail, Ink, Muted, Accent, AccentInk, Soft, Border;
  private static Color C(string s){return ColorTranslator.FromHtml("#"+s);}
  private ModernTheme(string name,string canvas,string surface,string rail,string ink,string muted,string accent,string accentInk,string soft,string border){
   Name=name;Canvas=C(canvas);Surface=C(surface);Rail=C(rail);Ink=C(ink);Muted=C(muted);Accent=C(accent);AccentInk=C(accentInk);Soft=C(soft);Border=C(border);
  }
  internal static readonly ModernTheme[] Themes={
   new ModernTheme("鼠尾草绿","EDF2EA","FFFFFF","E5ECE0","20352F","536B61","547963","FFFFFF","D4E4D1","CEDACB"),
   new ModernTheme("奶油琥珀","F7F2E8","FFFEFA","F1E9D7","372F23","74654D","9A691F","FFFFFF","F5DF9D","E9DDC5"),
   new ModernTheme("都市玫瑰","F8EFF2","FFFCFD","F2E2E9","3A2932","775665","A45376","FFFFFF","F0D7E3","E9D4DF"),
   new ModernTheme("暮色香芋","F2EFF8","FEFDFF","E9E2F4","342D45","6D627D","766294","FFFFFF","E3D9F6","DDD4EA"),
   new ModernTheme("雾霭晴蓝","EBF2F7","FAFDFF","E0EAF2","263D4B","526C7D","427394","FFFFFF","D6E8F4","D1E0EA"),
   new ModernTheme("星夜深色","20282C","293339","263137","F1F5F5","B9C8CB","8EC6AE","172B24","3C5148","3B4B52")
  };
  public override string ToString(){return Name;}
  internal static ModernTheme Load(){
   try {string s=File.ReadAllText(Path.Combine(AppPaths.Root,"ui-theme.txt")).Trim(); foreach(var t in Themes)if(t.Name==s)return t;} catch{}
   return Themes[0];
  }
  internal void Save(){try{Directory.CreateDirectory(AppPaths.Root);File.WriteAllText(Path.Combine(AppPaths.Root,"ui-theme.txt"),Name);}catch{}}
 }
 internal static class ModernUi {
  internal static GraphicsPath Round(Rectangle r,int radius){
   GraphicsPath p=new GraphicsPath();int d=Math.Max(1,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
   if(r.Width<=0||r.Height<=0)return p;
   p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
  }
  internal static void RegionFor(Control c,int r){if(c.Width<3||c.Height<3)return;using(var path=Round(new Rectangle(0,0,c.Width,c.Height),r)){Region old=c.Region;c.Region=new Region(path);if(old!=null)old.Dispose();}}
  internal static void Fill(Graphics g,Color color,Rectangle r,int radius){if(r.Width<1||r.Height<1)return;using(var p=Round(r,radius))using(var b=new SolidBrush(color))g.FillPath(b,p);}
  internal static Font Font(float size,bool bold){return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Point);}
  internal static void Text(Graphics g,string txt,Font font,Color color,Rectangle r,TextFormatFlags extra){TextRenderer.DrawText(g,txt??"",font,r,color,TextFormatFlags.NoPrefix|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|extra);}
  internal static Color Blend(Color a,Color b,int percent){return Color.FromArgb((a.R*(100-percent)+b.R*percent)/100,(a.G*(100-percent)+b.G*percent)/100,(a.B*(100-percent)+b.B*percent)/100);}
 }
 internal sealed class ModernCard:Panel {
  internal ModernCard(){SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Margin=new Padding(6);Padding=new Padding(13);}
  protected override void OnSizeChanged(EventArgs e){base.OnSizeChanged(e);ModernUi.RegionFor(this,14);}
  protected override void OnPaintBackground(PaintEventArgs e){e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.Clear(Parent==null?BackColor:Parent.BackColor);ModernUi.Fill(e.Graphics,BackColor,ClientRectangle,14);}
 }
 internal sealed class ModernButton:Button {
  internal ModernTheme Theme=ModernTheme.Themes[0];
  internal bool Primary;
  private bool hover;
  internal ModernButton(string text,int width,bool primary){Text=text;AccessibleName=text;Primary=primary;Width=width;Height=34;Margin=new Padding(3,4,3,4);FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);Cursor=Cursors.Hand;}
  protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
  protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
  protected override void OnPaint(PaintEventArgs e){
   e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.Clear(Parent==null?Theme.Canvas:Parent.BackColor);
   Color bg=Primary?Theme.Accent:Theme.Soft, fg=Primary?Theme.AccentInk:Theme.Ink;
   if(hover)bg=ModernUi.Blend(bg,Primary?Theme.Ink:Theme.Accent,12);
   if(!Enabled){bg=Theme.Rail;fg=Theme.Muted;}
   ModernUi.Fill(e.Graphics,bg,new Rectangle(1,1,Width-2,Height-2),9);
   ModernUi.Text(e.Graphics,Text,Font,fg,ClientRectangle,TextFormatFlags.HorizontalCenter);
   if(Focused){using(var p=ModernUi.Round(new Rectangle(2,2,Width-4,Height-4),8))using(var pen=new Pen(Primary?Theme.AccentInk:Theme.Accent))e.Graphics.DrawPath(pen,p);}
  }
 }
 internal sealed class ModernMark:Label {
  protected override void OnPaintBackground(PaintEventArgs e){e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;e.Graphics.Clear(Parent==null?BackColor:Parent.BackColor);ModernUi.Fill(e.Graphics,BackColor,ClientRectangle,12);}
 }
 internal sealed class ModernNoteRow {
  internal readonly NoteData Note;
  internal ModernNoteRow(NoteData note){Note=note;}
  public override string ToString(){return NoteClassifier.DisplayTitle(Note);}
 }
 internal sealed class ModernCombo:ComboBox {
  internal ModernTheme Theme=ModernTheme.Themes[0];
  internal ModernCombo(){DrawMode=DrawMode.OwnerDrawFixed;ItemHeight=22;FlatStyle=FlatStyle.Flat;}
  protected override void OnDrawItem(DrawItemEventArgs e){
   if(e.Index<0)return;
   bool chosen=(e.State&DrawItemState.Selected)!=0;
   using(var b=new SolidBrush(chosen?Theme.Soft:Theme.Rail))e.Graphics.FillRectangle(b,e.Bounds);
   ModernUi.Text(e.Graphics,Items[e.Index].ToString(),Font,Theme.Ink,e.Bounds,TextFormatFlags.Left);
   if((e.State&DrawItemState.Focus)!=0)e.DrawFocusRectangle();
  }
 }
 internal sealed class ModernList : ListBox {
  internal ModernList(){DrawMode=DrawMode.OwnerDrawFixed;BorderStyle=BorderStyle.None;IntegralHeight=false;Dock=DockStyle.Fill;HorizontalScrollbar=false;}
 }
}

