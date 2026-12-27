using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;
[assembly: AssemblyTitle("DeskNotes 安装升级工具")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Ffreeword. MIT License.")]
[assembly: AssemblyVersion("1.4.2.0")]
[assembly: AssemblyFileVersion("1.4.2.0")]
namespace DeskNotesInstall {
 static class Setup {
  [STAThread] static int Main(string[] args) {
   Application.EnableVisualStyles();
   try {
    while(Process.GetProcessesByName("DeskNotes").Length>0) {
      if(MessageBox.Show("为了保存您正在编辑的内容，请在右下角 DeskNotes 托盘图标上点右键，选择“退出”。\r\n不需要逐个关闭便笺，也不要点击删除。\r\n退出后点击“重试”，程序将自动升级，保留原来的笔记和云登录。","DeskNotes 1.4.2 安装升级",MessageBoxButtons.RetryCancel,MessageBoxIcon.Information)!=DialogResult.Retry)return 1;
    }
    string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    string dir=Path.Combine(local,@"Programs\DeskNotes");
    Directory.CreateDirectory(dir);
    string target=Path.Combine(dir,"DeskNotes.exe"),stage=target+".setup-"+Guid.NewGuid().ToString("N")+".tmp";
    using(Stream src=Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskNotesPayload"))
    using(FileStream dst=File.Create(stage)){if(src==null)throw new InvalidOperationException("升级包内容不存在");src.CopyTo(dst);dst.Flush(true);}
    Version built=AssemblyName.GetAssemblyName(stage).Version;if(built!=new Version(1,4,2,0))throw new InvalidOperationException("程序版本不一致。");
    if(File.Exists(target))File.Replace(stage,target,target+".previous-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));else File.Move(stage,target);
    using(RegistryKey k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
      k.SetValue("DeskNotes","\""+target+"\" --minimized",RegistryValueKind.String);
    string desktop=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    File.WriteAllText(Path.Combine(desktop,"DeskNotes 官网.url"),"[InternetShortcut]\r\nURL=https://www.roxilingt.com/desknotes/\r\n");
    try {
     object shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
     object link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{Path.Combine(desktop,"DeskNotes 笔记库.lnk")});
     link.GetType().InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{target});
     link.GetType().InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{dir});
     link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
    } catch {}
    Process.Start(new ProcessStartInfo{FileName=target,WorkingDirectory=dir,UseShellExecute=true});
    return 0;
   }catch(Exception ex){MessageBox.Show("安装升级未完成： "+ex.Message+"\r\n原笔记文件未被删除。","DeskNotes",MessageBoxButtons.OK,MessageBoxIcon.Warning);return 2;}
  }
 }
}


