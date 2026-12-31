using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Icon=System.Drawing.Icon;

namespace Rossi.Recording
{
    internal sealed class DesktopRecorder : IDisposable
    {
        readonly Config cfg;
        readonly string settingsFile;
        readonly bool fixture;
        readonly Func<string,long> free;
        readonly Dispatcher ui;
        readonly DispatcherTimer timer;
        readonly RecordWindow view;
        readonly Shortcuts shortcuts;
        readonly Indicator indicator;
        readonly Forms.NotifyIcon tray;
        readonly Forms.ContextMenuStrip menu;
        readonly Icon normal,recording,paused;
        volatile RecorderSession current;
        bool closing,disposed,saveUnavailable;
        long indicatorUntil;
        long feedbackUntil,retryUntil;
        string feedback;
        internal string Feedback {get{return feedback;}}
        string audioState="";
        ReplayResult reported;
        Stage? previous;
        internal bool Active {get{return current!=null;}}
        internal RecorderSession Session {get{return current;}}
        internal RecordWindow View {get{return view;}}
        internal DesktopRecorder(Config config,string path,bool test,Func<string,long> available=null)
        {
            cfg=config;settingsFile=path;fixture=test;free=available;
            ui=Dispatcher.CurrentDispatcher;
            timer=new DispatcherTimer(DispatcherPriority.Background,ui){Interval=TimeSpan.FromMilliseconds(350)};
            timer.Tick+=(s,e)=>Refresh();
            view=new RecordWindow(cfg,test);
            view.Command+=Dispatch;
            view.Closing+=(s,e)=>{
                if(disposed || closing || fixture) return;
                e.Cancel=true;
                if(Active) view.Hide(); else Exit();
            };
            if(fixture) return;
            var hwnd=new WindowInteropHelper(view).EnsureHandle();
            Indicator.Exclude(hwnd);
            shortcuts=new Shortcuts(hwnd,isPause=>{
                if(view.EditingKey || view.DialogOpen) return;
                if(isPause) Pause();else Toggle();
            },KeepClip);
            view.ToggleBusy=!shortcuts.Set(false,cfg.ToggleKey);
            view.PauseBusy=!shortcuts.Set(true,cfg.PauseKey);
            view.BindKey=(i,value)=>{
                bool ok=shortcuts.SetKey(i,value);
                if(i==2 && ok) shortcuts.SetKey(2,0);
                return ok;
            };
            indicator=new Indicator {Text="洛茜 · 录屏状态"};
            normal=Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
            recording=Indicator.Dot(false);paused=Indicator.Dot(true);
            menu=new Forms.ContextMenuStrip {ShowImageMargin=false};
            menu.Items.Add("打开洛茜录屏",null,(s,e)=>ShowPanel());
            menu.Items.Add("开始录制",null,(s,e)=>Toggle());
            menu.Items.Add("暂停",null,(s,e)=>Pause());
            menu.Items.Add("保存回录片段",null,(s,e)=>KeepClip());
            menu.Items.Add("打开保存目录",null,(s,e)=>Dispatch(UiCommand.OpenFolder));
            menu.Items.Add(new Forms.ToolStripSeparator());
            var launch=menu.Items.Add("启动与更新",null,(s,e)=>LaunchSettings());
            var quit=menu.Items.Add("退出录屏",null,(s,e)=>Exit());
            menu.Opening+=(s,e)=>{
                var a=current;
                bool live=a!=null && (a.Status==Stage.Recording || a.Status==Stage.Paused);
                bool clip=a!=null && a.Replaying;
                menu.Items[1].Text=a==null?"开始录制":clip?"结束回录":live?"停止并保存":"取消录制";
                menu.Items[1].Enabled=!view.DialogOpen && (a==null?view.StartGuard(false)==null:a.Status!=Stage.Saving);
                menu.Items[2].Visible=live;
                menu.Items[2].Text=live && a.Status==Stage.Paused?"继续录制":"暂停";
                menu.Items[3].Visible=live && clip;
                menu.Items[3].Enabled=clip && !a.Exporting;
                launch.Enabled=a==null && !view.DialogOpen;
                quit.Text=a==null?"退出录屏":clip?"结束回录并退出":"保存并退出录屏";
            };
            tray=new Forms.NotifyIcon { Icon=normal,Text="洛茜 · 录屏",ContextMenuStrip=menu,Visible=true };
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left) ShowPanel();};
            SystemEvents.SessionSwitch+=SessionSwitch;
            SystemEvents.PowerModeChanged+=Power;
        }
        void LaunchSettings()
        {
            if(fixture || Active || view.DialogOpen) return;
            view.DialogOpen=true;
            try {LaunchOptions.Show();} finally {view.DialogOpen=false;}
        }
        void SessionSwitch(object sender,SessionSwitchEventArgs e)
        {
            if(e.Reason==SessionSwitchReason.SessionLock || e.Reason==SessionSwitchReason.RemoteDisconnect ||
               e.Reason==SessionSwitchReason.ConsoleDisconnect || e.Reason==SessionSwitchReason.SessionLogoff) Interrupt();
        }
        void Power(object sender,PowerModeChangedEventArgs e)
        {
            if(e.Mode==PowerModes.Suspend) Interrupt();
        }
        void Interrupt()
        {
            if(!ui.HasShutdownStarted) ui.BeginInvoke(DispatcherPriority.Send,new Action(()=>{var s=current;if(s!=null) s.Stop();}));
        }
        internal void ShowPanel()
        {
            if(disposed || closing || view.DialogOpen) return;
            if(current!=null) view.DisplayStatus(Notice.From(current));
            if(indicator!=null) indicator.Hide();
            view.Open();
        }
        void Save()
        {
            try {cfg.Save(settingsFile);}
            catch(Exception){view.Say("暂时无法保存设置，本次仍可使用");}
        }
        internal void Toggle()
        {
            Start(false);
        }
        void Start(bool replay)
        {
            if(disposed || closing || view.DialogOpen || view.EditingKey) return;
            if(current!=null) {if(!replay)current.Stop();return;}
            string reason=view.StartGuard(replay);
            if(reason!=null || !view.SourceTarget.Valid || view.SourceTarget.Minimized) {
                if(reason==null) reason=view.SourceTarget.Minimized?"请先还原要录的窗口":"请先在录屏面板重新选择录制来源";
                if(view.IsVisible) view.Say(reason);
                else if(!fixture) tray.ShowBalloonTip(3000,"洛茜 · 未开始录制",reason,Forms.ToolTipIcon.Info);
                return;
            }
            if(replay && !fixture && !shortcuts.SetKey(2,cfg.ReplayKey)) {
                view.Say("保存片段的快捷键已被占用，请换一个或点停用");return;
            }
            previous=null;reported=null;retryUntil=feedbackUntil=0;feedback=null;audioState="";saveUnavailable=false;
            if(indicator!=null) indicator.Hide();
            view.Hide();
            // Ensure that a click-started recording never includes our panel.
            Win.DwmFlush();
            current=new RecorderSession(cfg,view.SourceTarget,null,Changed,replay,free);
            current.Start();
            timer.Start();
            Refresh();
        }
        void Pause(){var s=current;if(s!=null) s.Pause();}
        void KeepClip()
        {
            var s=current;
            if(s==null || !s.Replaying || disposed || closing) return;
            if(s.SaveClip()) {retryUntil=0;return;}
            bool busy=s.Exporting;
            feedback=busy?"上一段保存中，请稍后再按":"回录准备中，请稍后再按";
            feedbackUntil=indicatorUntil=FrameTimer.Now+VideoPlan.Second*3;
            if(busy) retryUntil=feedbackUntil;
            if(view.IsVisible) view.Say(feedback);
            Refresh();
        }
        void Changed()
        {
            if(!ui.HasShutdownStarted) ui.BeginInvoke(new Action(Refresh));
        }
        static string Label(Notice n)
        {
            switch(n.State) {
                case Stage.Countdown:return n.Countdown+" 秒后开始";
                case Stage.Recording:return (n.Replaying?"回录中  ":"录制中  ")+Clips.Duration(n.Elapsed/VideoPlan.Second);
                case Stage.Paused:return "已暂停  "+Clips.Duration(n.Elapsed/VideoPlan.Second);
                case Stage.Saved:return n.Replaying?"回录已结束":"已保存  "+Clips.Duration(n.Elapsed/VideoPlan.Second);
                case Stage.Cancelled:return n.Replaying?"回录已关闭":"已取消录制";
                case Stage.Error:return "录制异常，请打开面板";
                case Stage.Saving:return "正在保存";
                default:return "准备录制";
            }
        }
        void Refresh()
        {
            if(disposed) return;
            var s=current;
            if(s==null) {
                if(FrameTimer.Now>=indicatorUntil) {
                    timer.Stop();
                    if(indicator!=null) indicator.Hide();
                }
                return;
            }
            var n=Notice.From(s);
            bool done=n.State==Stage.Saved || n.State==Stage.Cancelled || n.State==Stage.Error;
            var clip=s.LastClip;
            if(!done && s.Replaying && saveUnavailable!=s.SaveUnavailable) {
                saveUnavailable=s.SaveUnavailable;
                feedback=saveUnavailable?"空间不足，回录仍在缓存":"现在可以保存回录了";
                feedbackUntil=indicatorUntil=FrameTimer.Now+VideoPlan.Second*3;
            }
            if(!done && n.State==Stage.Recording && audioState!=s.AudioWarning) {
                audioState=s.AudioWarning;
                feedback=audioState==""?"音频已恢复":"音源断开，正在重连";
                feedbackUntil=indicatorUntil=FrameTimer.Now+VideoPlan.Second*3;
            }
            if(clip!=null && clip!=reported) {
                reported=clip;
                feedback=clip.Error!=null?"回录保存失败":FrameTimer.Now<retryUntil?"上一段已保存，请再按一次":
                    "已保存 "+Math.Max(1,clip.Duration/VideoPlan.Second)+" 秒回录";
                retryUntil=0;
                feedbackUntil=indicatorUntil=FrameTimer.Now+VideoPlan.Second*3;
                if(view.IsVisible) view.Say(clip.Error??feedback);
                else if(!fixture && clip.Error!=null && !done)
                    tray.ShowBalloonTip(3500,"洛茜 · 回录",clip.Error,Forms.ToolTipIcon.Warning);
            }
            if(n.State!=previous) {
                previous=n.State;
                indicatorUntil=FrameTimer.Now+VideoPlan.Second*(done?3:2);
            }
            if(!fixture) {
                string text=!done && FrameTimer.Now<feedbackUntil?feedback:Label(n);
                var icon=n.State==Stage.Paused?paused:done?normal:recording;
                if(tray.Icon!=icon) tray.Icon=icon;
                var tip="洛茜 · "+text;
                if(tray.Text!=tip) tray.Text=tip;
                if(cfg.Indicator!=2 && !view.IsVisible && n.State!=Stage.Preparing && n.State!=Stage.Saving &&
                    (cfg.Indicator==1 || n.State==Stage.Countdown || FrameTimer.Now<indicatorUntil))
                    indicator.ShowText(text,view.SourceTarget,n.State==Stage.Paused);
                else indicator.Hide();
            }
            if(view.IsVisible || done) view.DisplayStatus(n);
            if(!done) return;
            if(s.Replaying && shortcuts!=null) shortcuts.SetKey(2,0);
            current=null;
            s.Dispose();
            if(closing){Shutdown();return;}
            if(n.State==Stage.Error && !view.IsVisible && !fixture)
                tray.ShowBalloonTip(3500,"洛茜 · 录屏",n.Hint,Forms.ToolTipIcon.Warning);
            if(done && (fixture || cfg.Indicator==2)) timer.Stop();
        }
        void Dispatch(UiCommand command)
        {
            if(disposed) return;
            try {
                switch(command) {
                    case UiCommand.Save: Save();break;
                    case UiCommand.Toggle: Toggle();break;
                    case UiCommand.Arm: Start(true);break;
                    case UiCommand.Clip: KeepClip();break;
                    case UiCommand.Pause: Pause();break;
                    case UiCommand.Launch: LaunchSettings();break;
                    case UiCommand.Exit: Exit();break;
                    case UiCommand.Hide: view.Hide();break;
                    case UiCommand.Folder: if(!Active) ChooseFolder();break;
                    case UiCommand.Region: if(!Active) SelectArea();break;
                    case UiCommand.OpenFolder:
                        Directory.CreateDirectory(cfg.Folder);
                        Process.Start(new ProcessStartInfo(cfg.Folder){UseShellExecute=true});break;
                    case UiCommand.Play: case UiCommand.Reveal:
                        var file=view.ActiveFile;
                        if(string.IsNullOrWhiteSpace(file) || !File.Exists(file) || !string.Equals(Path.GetExtension(file),".mp4",StringComparison.OrdinalIgnoreCase)) {
                            view.Say("找不到录像，文件可能已移动");break;
                        }
                        if(command==UiCommand.Reveal)
                            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                                "/select,\""+file+"\""){UseShellExecute=false});
                        else Process.Start(new ProcessStartInfo(file){UseShellExecute=true});
                        break;
                }
            } catch(Exception ex) {
                view.Say("操作未完成，"+ex.Message);
            }
        }
        void ChooseFolder()
        {
            view.DialogOpen=true;
            try {
                string folder=FolderPicker.Show(new WindowInteropHelper(view).Handle,cfg.Folder);
                if(string.IsNullOrEmpty(folder)) return;
                if(folder.Length>207){view.Say("请选一个路径较短的文件夹");return;}
                cfg.Folder=folder;view.FolderChanged();
            } finally {view.DialogOpen=false;}
        }
        void SelectArea()
        {
            var target=view.SourceTarget;
            var screens=Target.Displays();
            var screen=target.Display?screens.Find(s=>s.Device==target.Device):
                screens.Find(s=>s.Device==Forms.Screen.FromHandle(target.Handle).DeviceName);
            view.DialogOpen=true;
            try {
                view.Hide();
                var picker=new RegionPicker(screen??screens[0]);
                picker.ShowDialog();
                if(picker.Selection!=null) view.SetTarget(picker.Selection);
            } finally {view.DialogOpen=false;view.Open();}
        }
        void Exit()
        {
            if(closing || disposed) return;
            closing=true;
            if(current!=null) {current.Stop();return;}
            ui.BeginInvoke(new Action(Shutdown));
        }
        void Shutdown()
        {
            if(!fixture && Application.Current!=null) Application.Current.Shutdown();
        }
        internal void FinishBeforeExit()
        {
            var s=current;
            if(s==null) return;
            s.Stop();s.Join(4500);
        }
        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            timer.Stop();
            if(!fixture) {
                SystemEvents.SessionSwitch-=SessionSwitch;
                SystemEvents.PowerModeChanged-=Power;
                if(tray!=null){tray.Visible=false;tray.Dispose();}
                if(menu!=null)menu.Dispose();
                if(shortcuts!=null) shortcuts.Dispose();
                if(indicator!=null) indicator.Dispose();
                if(normal!=null) normal.Dispose();
                if(recording!=null) recording.Dispose();
                if(paused!=null) paused.Dispose();
            }
            if(current!=null){current.Dispose();current=null;}
            if(!ui.HasShutdownStarted) view.Close();
        }
    }
}
