using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed partial class ShotEditor
    {
        void Tell(string message)
        {
            notice=message;
            if(noticeTime==null){
                noticeTime=new Timer{Interval=1900};
                noticeTime.Tick+=(s,e)=>{noticeTime.Stop();notice=null;Invalidate();};
            }
            noticeTime.Stop();noticeTime.Start();Invalidate();
        }
        internal void Execute(ShotCommand command)
        {
            if(outputBusy || IsDisposed)return;
            if(command==ShotCommand.Panel || command==ShotCommand.None)return;
            if(command==ShotCommand.Close){Close();return;}
            if(!HasArea)return;
            if(!selected)Selected();
            if(StyleCommand(command))return;
            FinishLabel(true);
            chosen=null;
            if(command<=ShotCommand.Cover){SetTool((ShotTool)command);return;}
            switch(command){
                case ShotCommand.Undo:Document.Undo();break;
                case ShotCommand.Redo:Document.Redo();break;
                case ShotCommand.Read:ReadText(false);return;
                case ShotCommand.Scroll:
                    if(longImage!=null){Tell("已完成长截图");return;}
                    if(Document.HasMarks){Tell("先撤销标注，拼接完成后再标注");return;}
                    BeginScroll();return;
                case ShotCommand.Save:Export(true,(ModifierKeys&Keys.Shift)!=0);return;
                case ShotCommand.Copy:Export(false,false);return;
                case ShotCommand.Pin:
                    if(Pinned==null)return;
                    try{
                        var at=View.Location;
                        at.Offset(desktop.Bounds.Location);
                        var image=Document.Render();
                        try{Pinned(image,at,Document.Radius);}catch{image.Dispose();throw;}
                        Close();
                    }catch(Exception ex){Single.Log(ex);Tell("贴图失败，可先保存图片");}
                    return;
            }
            Invalidate();
        }
        async void Export(bool save,bool quick)
        {
            if(outputBusy || !HasArea || IsDisposed)return;
            outputBusy=true;
            try{
                string path=save && !quick?ShotOutput.Choose(this):null;
                if(save && !quick && path==null)return;
                if(IsDisposed)return;
                if(save){
                    using(var result=Document.Render()){
                        Cursor=Cursors.WaitCursor;
                        await Task.Run(()=>{
                            if(quick)ShotOutput.SaveNew(result,ShotOutput.Downloads());
                            else ShotOutput.Save(result,path);
                        });
                    }
                }
                else{
                    bool large=Document.Radius>0 && ShotOutput.LargeAlpha(Document.Area.Size);
                    if(large)Cursor=Cursors.AppStarting;
                    using(var data=large?await ShotOutput.PrepareAlpha(Document.Render()):ShotOutput.Prepare(Document)){
                        if(IsDisposed)return;
                        if(!clipboard.CopyImage(Handle,data)){Tell("剪贴板忙，请再按 Ctrl+C");return;}
                    }
                }
                if(!IsDisposed)Close();
            }
            catch(Exception ex){
                Single.Log(ex);
                if(!IsDisposed)Tell(save?"无法保存，请检查目标文件夹":"无法复制，请重试或另存为");
            }
            finally{outputBusy=false;if(!IsDisposed)Cursor=Cursors.Default;}
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keys)
        {
            if(label!=null){
                if(label.Composition.Length!=0)return base.ProcessCmdKey(ref msg,keys);
                if(keys==Keys.Enter || keys==Keys.Escape){FinishLabel(keys==Keys.Enter);Focus();return true;}
                bool imageCopy=keys==(Keys.Control|Keys.C) && label.SelectionLength==0;
                if(!imageCopy && keys!=(Keys.Control|Keys.S) && keys!=(Keys.Control|Keys.Shift|Keys.S) &&
                   keys!=(Keys.Control|Keys.T) && keys!=Keys.F3)return base.ProcessCmdKey(ref msg,keys);
                FinishLabel(true);Focus();
            }
            if(keys==Keys.Escape || keys==(Keys.Alt|Keys.F4)){Close();return true;}
            if(reading)return TextKey(ref msg,keys);
            if(outputBusy)return true;
            if(keys==Keys.F1 && gesture==Gesture.None){
                ToggleGuide();return true;
            }
            if(help)ToggleGuide();
            if(keys==Keys.C && longImage==null){
                if(clipboard.CopyText(Hex(ColorAt(pointer))))Close();
                else Tell("剪贴板忙，请重试");
                return true;
            }
            if(gesture!=Gesture.None)return true;
            if(MarkKey(keys))return true;
            if(!selected && (keys==Keys.Home || keys==Keys.End || keys==Keys.PageUp || keys==Keys.PageDown)){
                BrowseTargets(pointer,keys==Keys.Home || keys==Keys.PageUp?120:-120,keys==Keys.Home || keys==Keys.End);
                return true;
            }
            if(keys==(Keys.Control|Keys.A) && longImage==null){
                chosen=null;
                Document.Area=MonitorAt(pointer);Selected();return true;
            }
            if(keys==(Keys.Control|Keys.Shift|Keys.S)){Export(true,true);return true;}
            if(keys==Keys.Tab){
                if(!selected)ToggleTargets();
                else{hideBar=!hideBar;Invalidate();}
                return true;
            }
            if(keys==Keys.Space && longImage==null){
                chosen=null;selected=false;hideBar=false;picking=false;SetHover(pointer,true);tool=ShotTool.Select;Invalidate();return true;
            }
            var key=keys&Keys.KeyCode;
            if(key>=Keys.Left && key<=Keys.Down && longImage==null){
                if(!selected)Selected();
                int step=(keys&Keys.Shift)!=0?10:1;
                int dx=key==Keys.Left?-step:key==Keys.Right?step:0,dy=key==Keys.Up?-step:key==Keys.Down?step:0;
                if((keys&Keys.Control)!=0)
                    Document.Area=ShotGeometry.Resize(Document.Area,Edge.Right|Edge.Bottom,dx,dy,canvas);
                else Document.Area=ShotGeometry.Move(Document.Area,dx,dy,canvas);
                Selected();return true;
            }
            ShotCommand cmd;
            switch(keys){
                case Keys.V:cmd=ShotCommand.Select;break;
                case Keys.R:cmd=ShotCommand.Box;break;
                case Keys.E:cmd=ShotCommand.Ellipse;break;
                case Keys.A:cmd=ShotCommand.Arrow;break;
                case Keys.L:cmd=ShotCommand.Line;break;
                case Keys.P:cmd=ShotCommand.Pen;break;
                case Keys.N:cmd=ShotCommand.Number;break;
                case Keys.T:cmd=ShotCommand.Label;break;
                case Keys.B:cmd=ShotCommand.Cover;break;
                case Keys.K:cmd=ShotCommand.Color;break;
                case Keys.O:cmd=ShotCommand.Read;break;
                case Keys.Shift|Keys.O:
                    if(HasArea){if(!selected)Selected();ReadText(true);}
                    return true;
                case Keys.G:cmd=ShotCommand.Scroll;break;
                case Keys.Control|Keys.T:case Keys.F3:cmd=ShotCommand.Pin;break;
                case Keys.Control|Keys.C:case Keys.Enter:cmd=ShotCommand.Copy;break;
                case Keys.Control|Keys.S:cmd=ShotCommand.Save;break;
                case Keys.Control|Keys.Z:case Keys.Back:cmd=ShotCommand.Undo;break;
                case Keys.Control|Keys.Y:case Keys.Control|Keys.Shift|Keys.Z:cmd=ShotCommand.Redo;break;
                default:return base.ProcessCmdKey(ref msg,keys);
            }
            Execute(cmd);return true;
        }
    }
}
