using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed partial class Host
    {
        ShotHotkey shortcut;
        ShotEditor editor;
        Form shotDialog;
        Timer delayShot;
        readonly List<ShotPin> pins=new List<ShotPin>();
        bool shortcutBusy;
        int heldBeforeShot=-1;

        void InitShots()
        {
            if(testing)return;
            shortcut=new ShotHotkey(StartCapture);
            shortcutBusy=!shortcut.Change((Keys)prefs.ShotKey);
        }
        void RefreshShotMenu()
        {
            if(menu==null)return;
            menu.View.ShortcutBusy=shortcutBusy;
            menu.View.PinCount=pins.Count;menu.Dirty=true;
        }
        void EditShortcut()
        {
            if(shotDialog!=null || editor!=null || shortcut==null)return;
            menu.CloseNow();
            using(var dialog=new ShortcutDialog((Keys)prefs.ShotKey,prefs.Dark,Cursor.Position,dpi,key=>{
                if(!shortcut.Change(key))return false;
                prefs.ShotKey=(int)key;shortcutBusy=false;
                UpdateTip();SettingsChanged();return true;
            })){
                shotDialog=dialog;
                try{dialog.ShowDialog();}
                finally{shotDialog=null;}
            }
            if(!closing && !locked && !suspended)Menu();
        }
        void Translation(string text)
        {
            if(shotDialog!=null || closing || locked || suspended)return;
            var path=Path.Combine(Path.GetDirectoryName(saveTo),"translation.dat");
            if(text==null || TranslationOptions.Load(path)==null){
                if(TranslationDialogFor(path,null)!=DialogResult.OK || text==null ||
                    TranslationOptions.Load(path)==null || closing || locked || suspended)return;
            }
            TranslationDialogFor(path,text);
        }
        DialogResult TranslationDialogFor(string path,string text)
        {
            using(var dialog=new TranslationDialog(path,prefs.Dark,Cursor.Position,dpi,text)){
                shotDialog=dialog;
                try{return editor!=null?dialog.ShowDialog(editor):dialog.ShowDialog();}
                finally{shotDialog=null;}
            }
        }
        void DelayCapture()
        {
            if(closing || locked || suspended || editor!=null || shotDialog!=null || testing && ShotBounds().IsEmpty)return;
            if(menu!=null)menu.CloseNow();
            CancelDelay();
            delayShot=new Timer{Interval=3000};
            delayShot.Tick+=(s,e)=>{CancelDelay();StartCapture();};
            delayShot.Start();
        }
        void CancelDelay()
        {
            if(delayShot!=null){delayShot.Stop();delayShot.Dispose();delayShot=null;}
        }
        partial void CaptureTestBounds(ref Rectangle area);
        Rectangle ShotBounds()
        {
            if(!testing)return SystemInformation.VirtualScreen;
            Rectangle area=Rectangle.Empty;
            CaptureTestBounds(ref area);
            return area;
        }
        void StartCapture()
        {
            if(closing || locked || suspended || shotDialog!=null)return;
            if(editor!=null){editor.CancelCapture();return;}
            if(delayShot!=null){CancelDelay();return;}
            if(pressed || drag) return;
            var area=ShotBounds();
            if(area.IsEmpty)return;
            bool changed=PreferencesOpen;
            if(menu!=null)menu.CloseNow();
            if(prefs.ShotHide){
                changed|=pet.Visible || panel.Face.Visible;
                if(panel.Held)heldBeforeShot=panel.Scroll;
                if(pet.Visible)pet.Hide();
                panel.Reset();
            }
            try{
                var desk=new ShotDesktop(area);
                if(changed)Win.DwmFlush();
                PresentCapture(ShotFrame.Grab(area),desk);
            }
            catch(Exception ex){
                Single.Log(ex);
                if(editor!=null)editor.Dispose();
                FinishCapture();
                if(!closing)MessageBox.Show("无法读取当前桌面，请确认屏幕未锁定后重试。","洛茜 · 截图",
                    MessageBoxButtons.OK,MessageBoxIcon.Information);
            }
        }
        void PresentCapture(ShotFrame frame,ShotDesktop desk)
        {
            try{editor=new ShotEditor(frame,desk,prefs,artist.Portrait);}
            catch{frame.Dispose();throw;}
            PresentEditor();
        }
        void PresentEditor()
        {
            editor.Pinned+=MakePin;
            editor.Translate+=Translation;
            editor.FormClosed+=(s,e)=>FinishCapture();
            editor.Show();
            if(editor!=null)editor.Update();
        }
        void FinishCapture()
        {
            editor=null;
            if(closing)return;
            if(heldBeforeShot>=0 && !hidden && !locked && !suspended && !pass && !full){
                panel.Pin(true);panel.ScrollBy(heldBeforeShot);
            }
            heldBeforeShot=-1;
            dirty=true;nextCoverage=nextInspect=0;forecast=-1;lastTouch=Now;Wake();
        }
        void MakePin(Bitmap image,Point at,int radius)
        {
            var pin=new ShotPin(image,at,radius,prefs.Dark);
            pin.ReadOriginal+=ReadPin;
            pin.FormClosed+=(s,e)=>{pins.Remove(pin);RefreshShotMenu();};
            try{pin.Show();pins.Add(pin);RefreshShotMenu();}
            catch{pin.Dispose();throw;}
        }
        void ReadPin(ShotPin pin,Bitmap image,int radius,bool quick)
        {
            if(closing || locked || suspended || editor!=null || shotDialog!=null)return;
            CancelDelay();
            if(menu!=null)menu.CloseNow();
            var area=testing?ShotBounds():Screen.FromControl(pin).Bounds;
            if(area.IsEmpty)return;
            try{
                editor=ShotEditor.FromPin(new ShotDesktop(area),prefs,artist.Portrait,image,radius);
                PresentEditor();
                if(editor!=null)editor.ReadText(quick);
            }
            catch{
                if(editor!=null){editor.Dispose();FinishCapture();}
                throw;
            }
        }
        void RecoverPins(){foreach(var pin in pins)pin.Recover();}
        void ClosePins()
        {
            foreach(var pin in pins.ToArray())pin.Close();
            RefreshShotMenu();
        }
        bool ShotTick()
        {
            if(locked || suspended || screensChanged)CancelShots();
            if(editor==null)return false;
            // The freeze frame already covers the desktop. Avoid rendering
            // animations, raising alerts or classifying our own fullscreen form.
            if(!testing && Single.Commands(this))return true;
            if(!closing)clock.Next(235);
            return true;
        }
        void CancelShots()
        {
            CancelDelay();
            if(shotDialog!=null && !shotDialog.IsDisposed)shotDialog.Close();
            if(editor!=null && !editor.IsDisposed)editor.CancelCapture();
        }
        void DisposeShots()
        {
            CancelShots();ClosePins();
            if(shortcut!=null)shortcut.Dispose();
        }
    }
}
