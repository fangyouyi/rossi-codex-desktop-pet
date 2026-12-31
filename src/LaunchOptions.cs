using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace Rossi
{
    // Only the two named applications participate. Never register a test binary.
    internal sealed class AppLink
    {
        internal readonly string Exe, Name, Product;
        readonly string desktop, startup, marker;
        internal AppLink(string folder,bool recorder,string desk,string login,string data)
        {
            Name=recorder?"洛茜 · 录屏":"洛茜 · Rossi";
            Product=recorder?"Rossi Recorder":"Rossi Companion";
            Exe=Path.Combine(folder,recorder?"Rossi.Recorder.exe":"Rossi.exe");
            desktop=String.IsNullOrEmpty(desk)?null:Path.Combine(desk,Name+".lnk");
            startup=String.IsNullOrEmpty(login)?null:Path.Combine(login,Name+".lnk");
            marker=Path.Combine(data,Path.GetFileName(Exe)+".desktop-choice");
        }
        internal bool Valid(string path)
        {
            return File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0 &&
                FileVersionInfo.GetVersionInfo(path).ProductName==Product;
        }
        internal Version Version {get{return new Version(FileVersionInfo.GetVersionInfo(Exe).FileVersion);}}
        internal string Title {get{return Product=="Rossi Recorder"?"洛茜录屏":"洛茜桌宠";}}
        internal static List<AppLink> Installed(string folder,string desk,string login,string data)
        {
            var apps=new List<AppLink>();
            foreach(bool rec in new[]{false,true}){
                var app=new AppLink(folder,rec,desk,login,data);
                if(app.Valid(app.Exe))apps.Add(app);
            }
            return apps;
        }
        internal static List<AppLink> Current()
        {
            return Installed(AppDomain.CurrentDomain.BaseDirectory,
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.Startup),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RossiCompanion"));
        }
        internal string Target(bool login)
        {
            string path=login?startup:desktop;
            if(!File.Exists(path))return null;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("已有同名链接，未更改。");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link=shell.CreateShortcut(path);
            string target=link.TargetPath;
            if(!String.Equals(Path.GetFileName(target),Path.GetFileName(Exe),StringComparison.OrdinalIgnoreCase) ||
                (!Valid(target) && (File.Exists(target) || (string)link.Description!=Name)))
                throw new IOException("发现其他同名快捷方式，请先将它改名。");
            return target;
        }
        internal void Set(bool login,bool enabled)
        {
            string path=login?startup:desktop;
            if(path==null || !Directory.Exists(Path.GetDirectoryName(path)))throw new IOException("Windows 快捷方式目录不可用。");
            string old=Target(login);
            if(enabled){
                if(!Valid(Exe))throw new IOException("找不到洛茜程序。");
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                dynamic link=shell.CreateShortcut(path);
                link.TargetPath=Exe;
                link.WorkingDirectory=Path.GetDirectoryName(Exe);
                link.IconLocation=Exe+",0";
                link.Arguments=login && Product=="Rossi Recorder"?"/startup":"";
                link.Description=Name;
                link.Save();
                if(!String.Equals(Target(login),Exe,StringComparison.OrdinalIgnoreCase))throw new IOException("快捷方式未保存。");
            }else if(old!=null)File.Delete(path);
            if(!login)Mark();
        }
        void Mark()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(marker));
            if(!File.Exists(marker))using(new FileStream(marker,FileMode.CreateNew,FileAccess.Write)){}
        }
        internal void FirstRun(bool skip)
        {
            if(skip){Mark();return;}
            string old=Target(false);
            if(old==null && File.Exists(marker))return; // Respect deletion, including manual deletion.
            if(old==null || !String.Equals(old,Exe,StringComparison.OrdinalIgnoreCase)){
                if(old!=null && Valid(old) && new Version(FileVersionInfo.GetVersionInfo(old).FileVersion)>Version)return;
                Set(false,true);
            }else Mark();
        }
    }

    internal sealed class LaunchOptions : Form
    {
        readonly List<AppLink> apps;
        readonly Label status;
        readonly Button update;
        readonly ProgressBar progress;
        bool busy;
        internal static void Initialize(bool skip)
        {
            try{
                foreach(var app in AppLink.Current()){
                    try{app.FirstRun(skip);}catch(Exception){ /* A restricted desktop must not block startup. */ }
                }
            }catch(Exception){}
        }
        internal static new void Show()
        {
            try{using(var form=new LaunchOptions(AppLink.Current()))form.ShowDialog();}
            catch(Exception e){MessageBox.Show(e.Message,"洛茜 · 启动与更新");}
        }
        internal LaunchOptions(List<AppLink> installed)
        {
            apps=installed;
            Text="洛茜 · 启动与更新";
            Font=new Font("Microsoft YaHei UI",9.5f);
            BackColor=Color.FromArgb(250,249,247);
            ForeColor=Color.FromArgb(45,42,40);
            AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=FormStartPosition.CenterScreen;
            MaximizeBox=MinimizeBox=false;
            ShowInTaskbar=true;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            int y=18;
            AddLabel("桌面与登录",y,440,30,true);y+=38;
            foreach(var app in apps){
                AddLabel(app.Title+"  "+app.Version.ToString(3),y,180,32,true);
                Option(app,false,211,y);Option(app,true,337,y);
                y+=42;
            }
            AddLabel("仅对当前 Windows 用户生效。录屏自启时只显示托盘图标。",y,457,40,false);
            y+=48;
            AddLabel("版本更新",y,435,29,true); y+=32;
            status=AddLabel("点击后连接 GitHub 检查本目录的程序。确认后才会下载更新。",y,455,62,false);
            y+=66;
            progress=new ProgressBar{Left=24,Top=y,Width=447,Height=6,Visible=false};
            Controls.Add(progress);y+=18;
            update=new Button{Text="检查更新",Left=343,Top=y,Width=128,Height=37,BackColor=Color.FromArgb(184,58,48),
                ForeColor=Color.White,FlatStyle=FlatStyle.Flat};
            update.FlatAppearance.BorderSize=0;
            update.Click+=async (s,e)=>await Check();
            Controls.Add(update);
            var manual=new LinkLabel{Text="打开 GitHub 下载页",Left=24,Top=y+8,AutoSize=true,LinkColor=Color.FromArgb(147,56,47)};
            manual.LinkClicked+=(s,e)=>{
                try{Process.Start(new ProcessStartInfo(RossiUpdate.Latest){UseShellExecute=true});}
                catch(Exception){MessageBox.Show(this,RossiUpdate.Latest);}
            };
            Controls.Add(manual);
            ClientSize=new Size(495,y+59);
            FormClosing+=(s,e)=>{if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        }
        Label AddLabel(string caption,int y,int width,int height,bool bold)
        {
            var l=new Label{Text=caption,Left=24,Top=y,Width=width,Height=height,TextAlign=ContentAlignment.MiddleLeft};
            if(bold)l.Font=new Font(Font,FontStyle.Bold);
            else l.ForeColor=Color.FromArgb(91,87,83);
            Controls.Add(l);return l;
        }
        void Option(AppLink app,bool login,int x,int y)
        {
            var box=new CheckBox{Text=login?"开机自启动":"桌面图标",Left=x,Top=y,Width=133,Height=32,AutoCheck=false};
            try{
                string target=app.Target(login);
                box.Checked=String.Equals(target,app.Exe,StringComparison.OrdinalIgnoreCase);
                if(target!=null && !box.Checked)box.Text=login?"自启在旧目录":"图标在旧目录";
            }catch(Exception){box.Text=login?"自启不可用":"图标不可用";box.Enabled=false;}
            box.Click+=(s,e)=>{
                try{
                    app.Set(login,!box.Checked);
                    box.Checked=!box.Checked;box.Text=login?"开机自启动":"桌面图标";
                }catch(Exception ex){MessageBox.Show(this,ex.Message,"无法更改设置");}
            };
            Controls.Add(box);
        }
        async Task Check()
        {
            if(busy)return;
            busy=true;update.Enabled=false;
            try{
                status.Text="正在检查最新正式版…";
                var plan=await Task.Run(()=>RossiUpdate.Check(apps));
                if(plan==null){status.Text="本目录中的程序已是最新版本。";return;}
                if(MessageBox.Show(this,plan.Summary+"\n\n下载并更新到当前目录？会备份旧程序，正在运行的版本在退出后才会切换。",
                    "发现新版本",MessageBoxButtons.YesNo,MessageBoxIcon.Information)!=DialogResult.Yes){
                    status.Text="已取消，当前版本保持不变。";return;
                }
                status.Text="正在下载并校验，完成前请勿退出程序。";
                progress.Visible=true;
                IProgress<int> report=new Progress<int>(n=>{if(!IsDisposed)progress.Value=n;});
                string backup=await Task.Run(()=>plan.Install(report));
                status.Text="已更新。请保存工作，从托盘退出相关程序，再双击桌面图标启动新版。旧版备份在 "+Path.GetFileName(backup)+"。";
                update.Text="更新完成";
            }catch(Exception e){
                status.Text="更新未完成。可重试，或打开下方 GitHub 下载页手动更新。\n"+e.Message;
            }finally{busy=false;progress.Visible=false;update.Enabled=update.Text!="更新完成";}
        }
    }
}
