using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;

namespace Rossi
{
    internal static class CaptureWindowTest
    {
        static int checks,failures;
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window,int msg,IntPtr w,IntPtr l);
        static void Shortcuts(bool desktop)
        {
            Check(!ShotHotkey.Valid(Keys.A) && !ShotHotkey.Valid(Keys.Shift|Keys.Space) &&
                !ShotHotkey.Valid(Keys.Control|Keys.F12) && !ShotHotkey.Valid(Keys.Control|Keys.C),
                "no accidental typing, copy interception or reserved F12");
            Check(ShotHotkey.Valid(Keys.F8) && ShotHotkey.Valid(Keys.Alt|Keys.A),"function and letter shortcuts");
            Check(!ShotHotkey.Valid(Keys.Alt|Keys.F4) && !ShotHotkey.Valid(Keys.Control|Keys.Shift|Keys.S) &&
                !ShotHotkey.Valid(Keys.Control|Keys.Shift|Keys.C),"global binding cannot consume close, quick save or text copy");
            var a=Keys.Control|Keys.Shift|Keys.F20;
            var b=Keys.Control|Keys.Shift|Keys.F21;
            if(desktop){
            int count=0;
            using(var first=new ShotHotkey(()=>count++))
            using(var second=new ShotHotkey(()=>{})){
                Check(first.Change(a) && second.Change(b),"two global bindings");
                Check(!first.Change(b) && first.Current==a,"conflict preserves previous binding");
                SendMessage(first.Handle,0x312,(IntPtr)first.Id,(IntPtr)((int)Keys.F20*65536+6));
                Check(count==1,"WM_HOTKEY dispatch");
                Check(second.Change(Keys.None) && first.Change(b) && second.Change(a),"release and swap");
            }
            using(var first=new ShotHotkey(()=>{}))Check(first.Change(b),"dispose releases hotkey");
            string path2=Path.GetFullPath("build/translate-"+Guid.NewGuid().ToString("N")+".bin");
            try{
                var config=new TranslationOptions{Address="https://example.org/v1",Model="sample",Token="synthetic-only"};
                config.Save(path2);
                Check(!File.ReadAllText(path2).Contains(config.Token) && TranslationOptions.Load(path2).Token==config.Token,
                    "translation key stored with Windows user protection");
            }finally{File.Delete(path2);}
            }
            string path=Path.GetFullPath("build/shot-"+Guid.NewGuid().ToString("N")+".json");
            try{
                var p=new Prefs{ShotKey=(int)a,ShotLoupe=false,ShotRadius=16,ShotAutoRead=true,ShotMotion=false};
                Check(p.Save(path),"save capture preferences");
                var other=Prefs.Read(path);
                Check(other.ShotKey==(int)a && other.ShotRadius==16 && other.ShotAutoRead && !other.ShotLoupe && !other.ShotMotion,
                    "reload capture preferences");
                File.WriteAllText(path,"{\"ShotKey\":65,\"ShotRadius\":900,\"Size\":240}");
                other=Prefs.Read(path);
                Check(other.ShotKey==0 && other.ShotRadius==0 && other.Size==240,"bad binding disabled without damaging other settings");
            }finally{File.Delete(path);}
        }
        static void Check(bool ok,string name)
        {
            checks++;if(!ok)failures++;
            Console.WriteLine((ok?"PASS ":"FAIL ")+name);
        }
        static void Bars()
        {
            foreach(int width in new[]{420,640,950,1920,3840})
                foreach(float dpi in new[]{1f,1.5f,2.5f}){
                    var screen=new Rectangle(100,60,width,650);
                    var bar=new ShotBar();
                    bar.Place(new Rectangle(115,69,width-20,630),screen,dpi);
                    bool usable=screen.Contains(bar.Bounds);
                    foreach(var btn in bar.Buttons){
                        var r=btn.Value;
                        usable&=screen.Contains(r) && r.Width>=22 && bar.Hit(new Point(r.Left+r.Width/2,r.Top+r.Height/2))==btn.Key;
                    }
                    bar.Open(ShotCommand.Color);
                    usable&=screen.Contains(bar.PopupBox) && !bar.PopupBox.IntersectsWith(bar.Bounds);
                    Check(usable,"tools on "+width+" at "+dpi);
                }
        }
        static void ReadingPanels()
        {
            foreach(float scale in new[]{1f,1.25f,1.5f,2f,2.5f,3f}){
                foreach(var size in new[]{new Size(800,600),new Size(1250,760),new Size(1366,768),new Size(1920,1080),new Size(3840,2160)}){
                    var monitor=new Rectangle(new Point(105,60),size);
                    var small=new Rectangle(monitor.X+size.Width/3,monitor.Y+size.Height*2/5,size.Width/3,size.Height/5);
                    var wide=new Rectangle(monitor.X+20,monitor.Y+20,size.Width-40,size.Height/3);
                    var tall=new Rectangle(monitor.Right-size.Width/3,monitor.Y,size.Width/3,size.Height);
                    bool usable=true;
                    foreach(var crop in new[]{small,wide,tall})
                    using(var pane=new ReadPane(crop,monitor,scale,false)){
                        usable&=monitor.Contains(pane.Bounds) && !crop.IntersectsWith(pane.Bounds) &&
                            pane.Box.Width>240 && pane.Box.Height>40;
                    }
                    Check(usable,"text panel avoids 3 crops at "+size+" x"+scale);
                }
            }
        }
        static void StyleBars()
        {
            foreach(int width in new[]{420,640,950,1250,1920,3840})
            foreach(float dpi in new[]{1f,1.5f,2f,2.5f}){
                var screen=new Rectangle(45,20,width,670);
                var bar=new ShotBar();
                bool ok=true;
                foreach(var area in new[]{new Rectangle(screen.Left+6,86,width/3,152),
                    new Rectangle(screen.Right-width/3-6,86,width/3,152),screen,
                    new Rectangle(screen.Right-52,screen.Bottom-50,45,44)}){
                    bar.Place(area,screen,dpi);
                    ok&=!bar.Buttons.ContainsKey(ShotCommand.Round);
                    if(area.Width==width/3 && width>=640)
                        ok&=area.Left==screen.Left+6?bar.CornerBox.Left>=area.Right:bar.CornerBox.Right<=area.Left;
                    ok&=screen.Contains(bar.CornerBox) && !bar.CornerBox.IntersectsWith(bar.Bounds);
                    foreach(var id in new[]{ShotCommand.Color,ShotCommand.Measure,ShotCommand.Round}){
                        bar.Open(id);
                        ok&=screen.Contains(bar.PopupBox) && !bar.Bounds.IntersectsWith(bar.PopupBox) &&
                            !bar.PopupBox.IntersectsWith(bar.CornerBox);
                        foreach(var pair in bar.Options){
                            var r=pair.Value;
                            ok&=screen.Contains(r) && bar.Hit(new Point(r.Left+r.Width/2,r.Top+r.Height/2))==pair.Key;
                        }
                    }
                }
                Check(ok,"detached corners and tool-specific controls fit "+width+" px at "+dpi);
            }
            foreach(bool right in new[]{true,false}){
                var screen=new Rectangle(0,0,1250,760);
                var area=new Rectangle(right?47:255,106,948,412);
                var bar=new ShotBar();
                bar.Place(area,screen,1.25f);
                bar.Open(ShotCommand.Round);
                Check(!bar.PopupBox.IntersectsWith(area) && bar.PopupBox.Height>bar.PopupBox.Width &&
                    (right?bar.PopupBox.Left>=area.Right:bar.PopupBox.Right<=area.Left),
                    "compact corner menu stays outside the "+(right?"right":"left")+" edge");
            }
            {
                var bar=new ShotBar();
                bar.SizeBadge=new Rectangle(15,18,264,54);
                bar.Place(new Rectangle(15,4,34,29),new Rectangle(0,0,1250,760),2);
                Check(!bar.CornerBox.IntersectsWith(bar.SizeBadge),"tiny top-edge crop shows radius and pixel dimensions separately");
            }
        }
        static void Mouse(Control face,int msg,int x,int y)
        {
            SendMessage(face.Handle,msg,(IntPtr)(msg==0x201?1:0),(IntPtr)((x&65535)|((y&65535)<<16)));
        }
        static void Drag(Control face,int x,int y,int right,int bottom)
        {
            Mouse(face,0x201,x,y);Mouse(face,0x200,right,bottom);Mouse(face,0x202,right,bottom);
        }
        static void Click(ShotEditor editor,ShotCommand cmd)
        {
            var r=cmd==ShotCommand.Round?editor.Bar.CornerBox:editor.Bar.Buttons.ContainsKey(cmd)?
                editor.Bar.Buttons[cmd]:editor.Bar.Options[cmd];
            int x=r.Left+r.Width/2,y=r.Top+r.Height/2;
            Drag(editor,x,y,x,y);
        }
        static void Dwell(int ms)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(4);}
        }
        static bool Warm()
        {
            return typeof(ReaderService).GetField("reader",
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null)!=null;
        }
        sealed class TestClipboard : IShotClipboard
        {
            internal int Images,Texts;
            internal string Last;
            public bool CopyText(string text){Last=text;Texts++;return true;}
            public bool CopyImage(IntPtr owner,ShotOutput.Prepared data){
                if(owner==IntPtr.Zero || data.Legacy==IntPtr.Zero)return false;
                Images++;return true;
            }
        }
        static void CopyKeys(Bitmap page,ShotDesktop desk,Painter artist)
        {
            var target=new TestClipboard();
            foreach(var command in new[]{"image","queued","fast","selected","child","merged","cancel","hex"}){
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),artist.Portrait,target)){
                    editor.Show();Application.DoEvents();
                    Drag(editor,209,249,677,414);
                    int n=target.Texts;
                    if(command=="image")editor.Press(Keys.Control|Keys.C);
                    else if(command=="hex"){Mouse(editor,0x200,330,192);editor.Press(Keys.C);}
                    else{
                        editor.Press(command=="fast"?Keys.Shift|Keys.O:Keys.O);
                        bool fromBox=command=="child" || command=="merged";
                        if(command=="selected" || fromBox){
                            var timeout=System.Diagnostics.Stopwatch.StartNew();
                            while(timeout.ElapsedMilliseconds<5000 && editor.Reader!=null && editor.Reader.Value.Length==0)Dwell(5);
                            if(!fromBox)Drag(editor,250,323,250,323);
                            else{
                                var box=editor.Reader.Box;
                                box.Focus();
                                box.SelectAll();
                                var message=Message.Create(box.Handle,0x100,(IntPtr)67,IntPtr.Zero);
                                var key=Keys.Control|Keys.C|(command=="merged"?Keys.Shift:Keys.None);
                                var method=typeof(TextBox).GetMethod("ProcessCmdKey",
                                    System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                                bool handled=(bool)method.Invoke(box,new object[]{message,key});
                                Check(handled,"copy intercepted from focused OCR edit control "+command);
                            }
                        }
                        if(command!="fast" && !fromBox)editor.Press(Keys.Control|Keys.C);
                        if(command=="cancel"){editor.Press(Keys.Escape);Dwell(180);}
                        else{
                            var sw=System.Diagnostics.Stopwatch.StartNew();
                            while(!editor.IsDisposed && sw.ElapsedMilliseconds<2500)Dwell(4);
                        }
                    }
                    bool ok=editor.IsDisposed && target.Images==1;
                    if(command=="image" || command=="cancel")ok&=target.Texts==n;
                    else{
                        ok&=target.Texts==n+1 && !string.IsNullOrEmpty(target.Last);
                        if(ok && command=="hex")ok&=target.Last.StartsWith("#") && target.Last.Length==7;
                        else if(ok)ok&=target.Last.Contains("Take a walk") && target.Last.Contains("京都")!=(command=="selected");
                        if(ok && command=="merged")ok&=!target.Last.Contains("\n");
                        if(ok && command=="child")ok&=target.Last.Contains("\r\n");
                    }
                    Check(ok,command+" keyboard copy dispatch");
                }
            }
        }
        static Bitmap ScreenSample()
        {
            var page=new Bitmap(1250,760);
            using(var g=Graphics.FromImage(page))
            using(var bg=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0,0,1250,760),
                Color.FromArgb(189,208,218),Color.FromArgb(242,203,185),32f))
            using(var title=new Font("Microsoft YaHei UI",32,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var font=new Font("Microsoft YaHei UI",23,GraphicsUnit.Pixel))
            using(var jp=new Font("Yu Gothic UI",23,GraphicsUnit.Pixel)){
                g.FillRectangle(bg,new Rectangle(0,0,1250,760));
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Glass.Pill(g,Color.White,157,105,922,444,24);
                g.DrawString("洛茜 · 旅行手记",title,Brushes.Black,225,174);
                g.DrawString("在京都的清晨，沿着鸭川慢慢走。",font,Brushes.DimGray,225,257);
                g.DrawString("Take a walk along the river.",font,Brushes.DimGray,225,312);
                g.DrawString("朝の京都、鴨川をゆっくり歩く。",jp,Brushes.DimGray,225,367);
                Glass.Pill(g,Color.FromArgb(251,234,227),745,182,245,266,22);
                Glass.Dot(g,Color.FromArgb(226,96,81),863,264,42);
                g.FillPolygon(Brushes.DarkSlateGray,new[]{new Point(767,408),new Point(825,314),new Point(877,380),new Point(914,339),new Point(968,408)});
            }
            return page;
        }
        static void VerticalSelection(Painter artist)
        {
            using(var card=new Bitmap(1350,840)){
                using(var g=Graphics.FromImage(card))
                using(var f=new Font("Yu Gothic UI",26,GraphicsUnit.Pixel)){
                    g.Clear(Color.White);
                    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    var sample=new[]{"今日は良い天気です","明日は京都に行きます"};
                    for(int i=0;i<2;i++)
                        for(int j=0;j<sample[i].Length;j++)g.DrawString(sample[i][j].ToString(),f,Brushes.Black,280-i*54,170+32*j);
                }
                var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1800,0,card.Width,card.Height));
                using(var editor=new ShotEditor(ShotFrame.From(card),desk,new Prefs(),artist.Portrait,new TestClipboard())){
                    editor.Show();Application.DoEvents();
                    Drag(editor,200,155,328,560);
                    editor.Execute(ShotCommand.Read);
                    var sw=System.Diagnostics.Stopwatch.StartNew();
                    while(editor.Reader.Box.ReadOnly && sw.ElapsedMilliseconds<5000)Dwell(5);
                    Drag(editor,298,230,298,230);
                    Check(editor.Reader.Selected=="今日は良い天気です","single click selects one upright column");
                    Drag(editor,298,171,298,267);
                    Check(editor.Reader.Selected=="今日は","vertical selection stops after three glyphs, got "+editor.Reader.Selected);
                    Drag(editor,244,267,298,171);
                    Check(editor.Reader.Selected=="今日は良い天気です\r\n明日は","reverse selection crosses vertical columns");
                    using(var preview=new Bitmap(card.Width,card.Height)){
                        editor.DrawToBitmap(preview,editor.ClientRectangle);
                        var on=preview.GetPixel(250,245);var off=preview.GetPixel(250,375);
                        Check(on.R>on.G && off.R==off.G,"vertical selection paints only first three cells of left column");
                        preview.Save("build/shot-vertical.png");
                    }
                    editor.Close();
                }
            }
        }
        static void MarkOptions(Painter artist)
        {
            using(var page=ScreenSample()){
                var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1800,0,page.Width,page.Height));
                var p=new Prefs();
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,p,artist.Portrait)){
                    editor.Show();Application.DoEvents();
                    Drag(editor,178,142,1054,504);
                    Click(editor,ShotCommand.Number);
                    Check(editor.Bar.Menu==ShotCommand.Color && editor.Bar.Options.Count>=15,"number tool exposes colors and diameter");
                    if(editor.Bar.Menu!=ShotCommand.Color)return;
                    Check(!editor.Document.Area.IntersectsWith(editor.Bar.PopupBox),"fit style strip below the selection when space allows");
                    Click(editor,ShotCommand.Swatch5);Click(editor,ShotCommand.Measure);
                    Click(editor,ShotCommand.Medium);
                    Drag(editor,270,315,270,315);
                    Check(editor.Document.NextNumber==2,"first click after style change draws immediately");
                    using(var b=editor.Document.Render())Check(b.GetPixel(270-178-18,315-142).ToArgb()==ShotBar.Swatches[5].ToArgb(),
                        "blue 48px badge rendered at click");
                    Click(editor,ShotCommand.Line);Click(editor,ShotCommand.Swatch3);
                    Click(editor,ShotCommand.Measure);Click(editor,ShotCommand.Bold);
                    Drag(editor,335,407,695,407);
                    using(var b=editor.Document.Render())Check(b.GetPixel(432-178,412-142).ToArgb()==ShotBar.Swatches[3].ToArgb(),
                        "line width selectable without wheel");
                    Click(editor,ShotCommand.Number);
                    Drag(editor,700,250,700,250);
                    using(var b=editor.Document.Render())Check(b.GetPixel(700-178-18,250-142).ToArgb()==ShotBar.Swatches[5].ToArgb(),
                        "independent number style survives line change");
                    Click(editor,ShotCommand.Round);
                    var over=editor.Bar.Options[ShotCommand.Corner24];
                    Mouse(editor,0x200,over.X+4,over.Y+5);
                    Check(editor.Document.Radius==0 && editor.Bar.RadiusPreview(0)==24,"hover previews corners without committing");
                    Click(editor,ShotCommand.Corner24);
                    Check(editor.Document.Radius==24 && editor.Bar.Menu==ShotCommand.Color,
                        "click commits rounding and restores number options");
                    Click(editor,ShotCommand.Cover);
                    Check(!editor.Bar.Options.ContainsKey(ShotCommand.Measure),"privacy strip explains drag without size control");
                    Drag(editor,248,271,645,294);
                    using(var b=editor.Document.Render())Check(b.GetPixel(300-178,274-142).ToArgb()==ShotBar.Swatches[9].ToArgb(),
                        "privacy tool defaults to opaque near-black");
                    Click(editor,ShotCommand.Label);
                    Drag(editor,300,348,300,348);
                    var box=editor.Controls[0] as TextBox;
                    Check(box.Region!=null && !box.Region.IsVisible(1,1),"native label editor does not cover screenshot pixels");
                    box.Text="测试  ABC  旅行";box.SelectionStart=box.TextLength;
                    Click(editor,ShotCommand.Swatch6);Click(editor,ShotCommand.Measure);Click(editor,ShotCommand.Medium);
                    Check(!box.IsDisposed && box.Text=="测试  ABC  旅行" && box.Font.Size==32 &&
                        box.ForeColor.ToArgb()==ShotBar.Swatches[6].ToArgb(),"apply color and 32px while typing");
                    using(var sample=new Bitmap(page.Width,page.Height)){
                        editor.DrawToBitmap(sample,editor.ClientRectangle);
                        sample.Save("build/shot-label.png");
                        editor.Press(Keys.Enter);
                        using(var png=editor.Document.Render()){
                            int difference=0,changed=0;
                            for(int y=344;y<394;y++)for(int x=292;x<498;x++){
                                int live=sample.GetPixel(x,y).ToArgb()&0xffffff;
                                if(live!=(png.GetPixel(x-178,y-142).ToArgb()&0xffffff))difference++;
                                if(live!=(page.GetPixel(x,y).ToArgb()&0xffffff))changed++;
                            }
                            Check(difference==0 && changed>100,"live transparent glyphs match flattened image exactly, diff="+difference);
                        }
                    }
                    Check(box.IsDisposed,"Enter still commits transparent text after changing style");
                    Click(editor,ShotCommand.Number);
                    Drag(editor,270,315,350,195);
                    Check(editor.Document.NextNumber==3,"dragging an existing number never adds another step");
                    Click(editor,ShotCommand.Swatch1);
                    Click(editor,ShotCommand.Measure);Click(editor,ShotCommand.Normal);
                    using(var b=editor.Document.Render())
                        Check(b.GetPixel(350-178-12,195-142).ToArgb()==ShotBar.Swatches[1].ToArgb() &&
                            b.GetPixel(270-178-18,315-142).ToArgb()==page.GetPixel(252,315).ToArgb(),
                            "reposition and restyle a number without leaving a ghost");
                    editor.Press(Keys.Delete);
                    using(var b=editor.Document.Render())
                        Check(b.GetPixel(350-178-12,195-142).ToArgb()==page.GetPixel(338,195).ToArgb(),
                            "Delete removes only the chosen mark");
                    editor.Press(Keys.Control|Keys.Z);
                    using(var b=editor.Document.Render())
                        Check(b.GetPixel(350-178-12,195-142).ToArgb()==ShotBar.Swatches[1].ToArgb(),
                            "undo restores a removed mark without renumbering");
                    editor.Press(Keys.V);Drag(editor,500,407,500,407);
                    if(editor.Bar.Options.ContainsKey(ShotCommand.Swatch0))Click(editor,ShotCommand.Swatch0);
                    using(var b=editor.Document.Render())
                        Check(b.GetPixel(432-178,408-142).ToArgb()==ShotBar.Swatches[0].ToArgb(),"V selects an existing line to recolor");
                    editor.Press(Keys.V);
                    Mouse(editor,0x203,320,360);Mouse(editor,0x202,320,360);
                    var reopened=editor.Controls.Count==0?null:editor.Controls[0] as TextBox;
                    Check(reopened!=null && reopened.Text=="测试  ABC  旅行","double click edits an existing label in place");
                    if(reopened!=null){
                        reopened.Text="改过的标题";editor.Press(Keys.Escape);
                        Check(reopened.IsDisposed,"canceling an edit preserves original annotation");
                    }
                    editor.Close();
                }
            }
        }
        static void DirectEdit(Painter artist)
        {
            using(var page=ScreenSample()){
                var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1800,0,page.Width,page.Height));
                var target=new TestClipboard();
                var prefs=new Prefs();
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,prefs,artist.Portrait,target)){
                    editor.Show();Application.DoEvents();
                    Drag(editor,178,142,1054,504);
                    Click(editor,ShotCommand.Label);
                    Drag(editor,817,410,817,410);
                    var edit=(TextBox)editor.Controls[0];
                    Click(editor,ShotCommand.Swatch9);Click(editor,ShotCommand.Measure);Click(editor,ShotCommand.Normal);
                    edit.Text="京都 · 晴";edit.SelectionStart=edit.TextLength;
                    editor.Press(Keys.Enter);
                    Drag(editor,228,419,228,419);
                    edit=(TextBox)editor.Controls[0];
                    Click(editor,ShotCommand.Swatch5);Click(editor,ShotCommand.Measure);Click(editor,ShotCommand.Medium);
                    foreach(char ch in "明早 6 点，河边见")SendMessage(edit.Handle,0x102,(IntPtr)ch,IntPtr.Zero);
                    Check(edit.Text=="明早 6 点，河边见" && edit.SelectionLength==0,"native text input on transparent annotation");
                    using(var preview=new Bitmap(page.Width,page.Height)){
                        editor.DrawToBitmap(preview,editor.ClientRectangle);preview.Save("build/shot-typing.png");
                    }
                    var message=Message.Create(edit.Handle,0x100,(IntPtr)Keys.C,IntPtr.Zero);
                    var method=typeof(TextBox).GetMethod("ProcessCmdKey",
                        System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                    bool handled=(bool)method.Invoke(edit,new object[]{message,Keys.Control|Keys.C});
                    Check(handled && editor.IsDisposed && target.Images==1 && target.Texts==0,
                        "Ctrl+C from label with no text selected commits and copies the picture");
                }
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,prefs,artist.Portrait,target)){
                    editor.Show();Application.DoEvents();
                    Drag(editor,178,142,1054,504);
                    editor.Press(Keys.T);Drag(editor,470,355,470,355);
                    var edit=(TextBox)editor.Controls[0];
                    Check(edit.Font.Size==32 && edit.ForeColor.ToArgb()==ShotBar.Swatches[5].ToArgb(),
                        "same session remembers text size and color across captures");
                    editor.Press(Keys.Escape);
                    editor.Press(Keys.N);
                    Click(editor,ShotCommand.Measure);Click(editor,ShotCommand.Normal);
                    Drag(editor,205,271,205,271);
                    Click(editor,ShotCommand.Swatch5);Drag(editor,205,327,205,327);
                    Click(editor,ShotCommand.Swatch3);
                    Mouse(editor,0x200,205,382);
                    using(var preview=new Bitmap(page.Width,page.Height))
                    using(var output=editor.Document.Render()){
                        editor.DrawToBitmap(preview,editor.ClientRectangle);
                        var sample=preview.GetPixel(193,382);
                        Check(sample.G>sample.R && editor.Document.NextNumber==3 &&
                            output.GetPixel(193-178,382-142).ToArgb()==page.GetPixel(193,382).ToArgb(),
                            "upcoming number follows the cursor but stays out of the export");
                    }
                    Drag(editor,205,382,205,382);
                    using(var preview=new Bitmap(page.Width,page.Height)){
                        editor.DrawToBitmap(preview,editor.ClientRectangle);preview.Save("build/shot-numbers.png");
                    }
                    Click(editor,ShotCommand.Round);Click(editor,ShotCommand.Circle);
                    Drag(editor,1052,502,1052,502);
                    var near=editor.Document.At(new Point(982,429),ShotTool.Number,3);
                    Check(near!=null && near.Number==4 && near.ObjectBox.Right<=1054,"number near a curved edge stays on the image");
                    editor.Close();
                }
                var small=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1800,0,1070,page.Height));
                using(var card=page.Clone(new Rectangle(0,0,1070,page.Height),page.PixelFormat))
                using(var editor=new ShotEditor(ShotFrame.From(card),small,new Prefs(),artist.Portrait,target)){
                    editor.Show();Application.DoEvents();
                    Drag(editor,720,166,1016,466);
                    Click(editor,ShotCommand.Round);Click(editor,ShotCommand.Corner24);
                    Click(editor,ShotCommand.Round);
                    Check(editor.Bar.CornerBox.Right<=720 && editor.Document.Radius==24,
                        "corner control follows selection at right screen edge");
                    using(var preview=new Bitmap(card.Width,card.Height)){
                        editor.DrawToBitmap(preview,editor.ClientRectangle);preview.Save("build/shot-radius.png");
                    }
                    editor.WheelAt(editor.Bar.CornerBox.Left+3,editor.Bar.CornerBox.Top+3,120);
                    Check(editor.Document.Radius==25,"wheel over chip increments actual radius");
                    editor.Press(Keys.A);Drag(editor,766,378,882,249);
                    Drag(editor,882,249,970,211);
                    var moved=editor.Document.At(new Point(970,211),ShotTool.Arrow,3);
                    Check(moved!=null && moved.Start==new Point(766,378) && moved.End==new Point(970,211),
                        "retarget a tapered arrow with the head grip");
                    Drag(editor,766,378,811,414);
                    var tail=editor.Document.At(new Point(811,414),ShotTool.Arrow,3);
                    Check(tail!=null && tail.Start==new Point(811,414) && tail.End==new Point(970,211),
                        "moving the tail preserves arrow direction");
                    editor.Press(Keys.Control|Keys.Z);
                    Check(moved!=null && editor.Document.At(new Point(766,378),ShotTool.Arrow,3)==moved,
                        "a complete endpoint drag is one undo step");
                    editor.Close();
                }
            }
        }
        static void SmartHover(Painter artist)
        {
            var outer=new Rectangle(45,34,1128,608);
            var card=new Rectangle(171,100,742,413);
            var button=new Rectangle(320,203,213,69);
            var second=new Rectangle(602,334,184,50);
            using(var page=new Bitmap(1240,720)){
                using(var g=Graphics.FromImage(page))
                using(var font=new Font("Segoe UI",20,FontStyle.Bold,GraphicsUnit.Pixel)){
                    g.Clear(Color.DimGray);
                    g.FillRectangle(Brushes.LightGray,outer);
                    g.FillRectangle(Brushes.White,card);
                    g.FillRectangle(Brushes.RoyalBlue,button);
                    g.FillRectangle(Brushes.DarkCyan,second);
                    g.DrawString("Capture",font,Brushes.White,373,221);
                }
                var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1800,0,page.Width,page.Height),includeWindows:false);
                desk.Windows.Add(outer);
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),artist.Portrait)){
                    editor.Show();Application.DoEvents();
                    Mouse(editor,0x200,409,239);Dwell(260);
                    Check(editor.Document.Area==button,"hover over button text finds button "+editor.Document.Area);
                    editor.ForceTestAnimation();
                    editor.WheelAt(409,239,120);
                    Check(editor.Document.Area==card,"wheel up finds the containing card "+editor.Document.Area);
                    Check(editor.AnimatingNow,"animation begins without deferring logical area");
                    Dwell(132);
                    Check(!editor.AnimatingNow,"animation stops at the destination");
                    editor.WheelAt(409,239,120);
                    Check(editor.Document.Area==outer,"wheel up reaches whole window "+editor.Document.Area);
                    editor.WheelAt(409,239,-120);
                    Mouse(editor,0x200,412,240);Dwell(140);
                    Check(editor.Document.Area==card,"chosen parent survives pointer jitter");
                    Mouse(editor,0x200,642,360);Dwell(110);
                    editor.WheelAt(642,360,-120);
                    Check(editor.Document.Area==second,"wheel down selects the child under the pointer, never a previous sibling");
                    Mouse(editor,0x200,412,240);Dwell(120);
                    editor.Press(Keys.Tab);
                    Check(editor.Document.Area==outer,"Tab before selecting switches to windows");
                    editor.Press(Keys.Tab);Dwell(220);
                    Check(editor.Document.Area==button,"Tab restores element targeting");
                    Drag(editor,412,240,412,240);Dwell(130);
                    Check(editor.Document.Area==button,"single click locks the detected button");
                    editor.Press(Keys.Space);Mouse(editor,0x200,240,185);Dwell(210);
                    Check(editor.Document.Area==card,"reselect a larger card after leaving button");
                    Drag(editor,250,210,850,510);Dwell(160);
                    Check(editor.Document.Area==new Rectangle(250,210,600,300),"manual drag cancels delayed element detection");
                    editor.Close();
                }
            }
        }
        static void Editor(Painter artist)
        {
            using(var page=ScreenSample()){
                var desk=new ShotDesktop(new Rectangle(SystemInformation.VirtualScreen.Left-1800,0,page.Width,page.Height),includeWindows:false);
                desk.Windows.Add(new Rectangle(157,105,922,444));
                var prefs=new Prefs{ShotRadius=16};
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,prefs,artist.Portrait)){
                    editor.Show();Application.DoEvents();
                    Mouse(editor,0x200,240,216);
                    Check(editor.Document.Area==desk.Windows[0],"hover snaps to window");
                    Drag(editor,178,142,1054,504);
                    Check(editor.Document.Area==new Rectangle(178,142,876,362),"manual drag replaces automatic selection");
                    bool help=editor.Press(Keys.F1);
                    using(var guide=new Bitmap(page.Width,page.Height)){
                        editor.DrawToBitmap(guide,editor.ClientRectangle);guide.Save("build/shot-help.png");
                    }
                    Check(editor.Press(Keys.F1) && help && editor.Document.Area==new Rectangle(178,142,876,362),
                        "F1 opens and closes a shortcut guide without replacing the crop");
                    Drag(editor,1054,504,1051,510);
                    Check(editor.Document.Area==new Rectangle(178,142,873,368),"resize at bottom-right grip");
                    Click(editor,ShotCommand.Ellipse);Drag(editor,217,159,493,234);
                    Check(editor.Document.CanUndo,"annotation gesture");
                    Click(editor,ShotCommand.Number);Click(editor,ShotCommand.Measure);Click(editor,ShotCommand.Normal);
                    Drag(editor,205,272,205,272);
                    Check(editor.Document.NextNumber==2,"number tool");
                    Click(editor,ShotCommand.Arrow);Drag(editor,599,207,755,256);
                    Mouse(editor,0x200,670,320);
                    using(var preview=new Bitmap(page.Width,page.Height)){
                        editor.DrawToBitmap(preview,editor.ClientRectangle);
                        preview.Save("build/shot-preview.png");
                    }
                    using(var output=editor.Document.Render()){
                        Check(output.GetPixel(0,0).A==0 && output.Size==new Size(873,368),"rounded export has no toolbar or watermark");
                        output.Save("build/shot-result.png");
                    }
                    Click(editor,ShotCommand.Undo);Click(editor,ShotCommand.Undo);
                    Check(editor.Document.NextNumber==1 && editor.Document.CanRedo,"undo two actions from palette");
                    editor.Press(Keys.Control|Keys.Y);
                    Check(editor.Document.NextNumber==2,"keyboard redo");
                    editor.Press(Keys.Control|Keys.Z);editor.Press(Keys.Control|Keys.Z);
                    editor.Press(Keys.T);Drag(editor,335,270,335,270);
                    var label=editor.Controls[0] as TextBox;
                    label.Text="旅行日记 2026";editor.Press(Keys.Enter);
                    Check(editor.Document.CanUndo && !editor.Document.CanRedo && label.IsDisposed,"commit text on Enter");
                    editor.Press(Keys.V);
                    editor.Press(Keys.Right);editor.Press(Keys.Shift|Keys.Down);
                    editor.Press(Keys.Control|Keys.Left);
                    Check(editor.Document.Area==new Rectangle(179,152,872,368),"keyboard nudge, 10 px step and resize");
                    editor.Press(Keys.Control|Keys.A);
                    Check(editor.Document.Area==new Rectangle(Point.Empty,page.Size),"Ctrl+A selects current display");
                    Mouse(editor,0x204,729,220);Mouse(editor,0x205,729,220);
                    Application.DoEvents();
                    Check(!editor.Visible,"right click exits");
                }
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,new Prefs{Dark=true},artist.Portrait)){
                    editor.Show();Application.DoEvents();
                    Drag(editor,196,135,1020,493);
                    Click(editor,ShotCommand.Pen);
                    var menu=editor.Bar.PopupBox;
                    using(var preview=new Bitmap(page.Width,page.Height)){
                        editor.DrawToBitmap(preview,editor.ClientRectangle);preview.Save("build/shot-ink.png");
                    }
                    Check(editor.Bar.Menu==ShotCommand.Color && !menu.IntersectsWith(editor.Bar.Bounds) &&
                        editor.ClientRectangle.Contains(menu),"dark theme color swatches and pen widths stay onscreen");
                    editor.Close();
                }
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,new Prefs(),artist.Portrait)){
                    editor.Show();Application.DoEvents();
                    Drag(editor,209,249,677,414);
                    var btn=editor.Bar.Buttons[ShotCommand.Read];
                    Mouse(editor,0x200,btn.Left+5,btn.Top+5);Mouse(editor,0x200,290,325);
                    Dwell(380);
                    Check(!Warm(),"moving across OCR doesn't load its model");
                    Mouse(editor,0x200,btn.Left+5,btn.Top+5);
                    Dwell(560);
                    Check(Warm(),"deliberate hover starts on-demand local warmup");
                    Click(editor,ShotCommand.Read);
                    var timeout=System.Diagnostics.Stopwatch.StartNew();
                    while(timeout.ElapsedMilliseconds<6000 && (editor.Reader==null || editor.Reader.Value.Length==0)){
                        Application.DoEvents();Thread.Sleep(3);
                    }
                    var control=editor.Reader;
                    Check(control!=null && control.Value.Contains("Take a walk") && control.Value.Contains("京都"),"OCR inside editor");
                    if(control!=null){
                        Check(!control.Bounds.IntersectsWith(editor.Document.Area),
                            "text pane avoids covering a small crop at high DPI "+control.Bounds+" vs "+editor.Document.Area);
                        Drag(editor,250,323,250,323);
                        Check(control.Selected.Contains("Take a walk") && !control.Selected.Contains("京都"),"click selects one OCR line");
                        int invalid=0,big=0;
                        InvalidateEventHandler dirty=(s,e)=>{
                            invalid++;
                            if(e.InvalidRect.Width*e.InvalidRect.Height>page.Width*page.Height/2)big++;
                        };
                        Mouse(editor,0x201,227,270);
                        editor.Invalidated+=dirty;
                        Mouse(editor,0x200,390,329);Mouse(editor,0x200,430,329);
                        Check(invalid>0 && big==0,"OCR drag updates only the changed rows");
                        int prior=invalid;
                        Mouse(editor,0x200,430,329);Mouse(editor,0x200,430,329);
                        Check(invalid==prior,"unchanged selection does not repaint");
                        editor.Invalidated-=dirty;
                        Mouse(editor,0x202,430,329);
                        Check(control.Selected.Contains("京都") && control.Selected.Contains("Take"),"drag selects across lines");
                        using(var preview=new Bitmap(page.Width,page.Height)){
                            editor.DrawToBitmap(preview,editor.ClientRectangle);preview.Save("build/shot-text.png");
                        }
                        editor.Press(Keys.Control|Keys.A);
                        Check(control.Selected==control.Value,"Ctrl+A in text mode selects the OCR result");
                        control.Box.SelectedText="edited";
                        Drag(editor,250,323,250,323);
                        Check(control.Value=="edited","direct correction is preserved");
                    }
                    editor.Press(Keys.Escape);
                    Check(editor.IsDisposed,"Esc exits while editing recognized text");
                }
                using(var editor=new ShotEditor(ShotFrame.From(page),desk,new Prefs{ShotAutoRead=true},artist.Portrait)){
                    editor.Show();Application.DoEvents();
                    var stamp=typeof(ReaderService).GetField("used",
                        System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
                    Dwell(90);
                    int prior=(int)stamp.GetValue(null);
                    Mouse(editor,0x201,209,249);Mouse(editor,0x200,677,414);
                    var wait=System.Diagnostics.Stopwatch.StartNew();
                    while((int)stamp.GetValue(null)==prior && wait.ElapsedMilliseconds<700)Dwell(4);
                    Check((int)stamp.GetValue(null)!=prior && editor.Reader==null,"auto-read prepares while the pointer is down");
                    Mouse(editor,0x202,677,414);
                    Check(editor.Reader!=null,"optional release-to-read");
                    editor.Close();Dwell(100);
                    Check(editor.IsDisposed,"safe cancel while the recognizer owns the crop");
                }
                CopyKeys(page,desk,artist);
                VerticalSelection(artist);
            }
        }
        [STAThread]
        static int Main(string[] args)
        {
            Win.Init();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=(s,e)=>{Console.WriteLine("FAIL event handling "+e.Exception);failures++;};
            Control.CheckForIllegalCrossThreadCalls=true;
            using(var loop=new ApplicationContext()){
                EventHandler run=null;
                run=(s,e)=>{
                    Application.Idle-=run;
                    try{Run(args);}catch(Exception ex){Console.WriteLine(ex);failures++;}
                    finally{loop.ExitThread();}
                };
                Application.Idle+=run;
                Application.Run(loop);
            }
            Console.WriteLine("Capture window checks={0} failures={1}",checks,failures);
            return failures>0?1:0;
        }
        static void Run(string[] args)
        {
            var p=new Prefs();
            using(var artist=new Painter())
            using(var ui=new SettingsView(p,new Inbox(),new ClockState(p),artist))
            using(var b=new Bitmap(764,1100))
            using(var g=Graphics.FromImage(b)){
                ui.Paint(g,2,false);
                Check(ui.Hit(303,91)==Key.Screenshot,"capture page visible in settings");
                g.Clear(Color.Transparent);ui.SetTab(3,true);ui.Paint(g,2,false);
                Check(ui.Hit(114,146)==Key.CaptureNow && ui.Hit(258,201)==Key.CaptureShortcut,"capture can start without a hotkey");
                foreach(var key in ui.Targets){
                    var r=key.Value;
                    Check(ui.Hit(r.X+r.Width/2,r.Y+r.Height/2)==key.Key,"settings hit "+key.Key);
                }
                b.Save("build/shot-settings.png");
                Editor(artist);
                MarkOptions(artist);
                DirectEdit(artist);
                SmartHover(artist);
            }
            Shortcuts(Array.IndexOf(args,"native")>=0);
            Bars();
            StyleBars();
            ReadingPanels();
            string root=Path.GetFullPath("build/Capture-"+Guid.NewGuid().ToString("N").Substring(0,8));
            using(var host=new Host(Path.Combine(root,"prefs.json"),Path.Combine(root,"offline"),true)){
                Check(host.CapturePreferencesRespond(),"settings clicks update the companion and preferences");
                using(var page=ScreenSample()){
                    Check(host.PinRecognition(page.Clone(new Rectangle(209,249,468,165),page.PixelFormat)),
                        "O on a translucent scaled pin reads full resolution without changing the pin");
                }
            }
            foreach(int size in new[]{36,480}){
                using(var clickable=new ShotPin(new Bitmap(size,size),new Point(10,10),size==36?32768:12,false)){
                    clickable.Location=new Point(SystemInformation.VirtualScreen.Left-size-800,0);
                    clickable.Show();Application.DoEvents();
                    int c=size/2;
                    Drag(clickable,c,c,c,c);
                    Application.DoEvents();
                    var actions=clickable.OwnedForms;
                    Check(actions.Length==1 && actions[0].Visible,"click on "+size+" px pin exposes delete action");
                    if(actions.Length==1){
                        var menu=actions[0];
                        Check(menu.Width>=200 && menu.Height>=30,"pin actions are not clipped by the image");
                        using(var sample=new Bitmap(menu.Width,menu.Height)){
                            menu.DrawToBitmap(sample,menu.ClientRectangle);
                            sample.Save("build/shot-pin-actions.png");
                        }
                        Drag(menu,menu.Width*9/10,menu.Height/2,menu.Width*9/10,menu.Height/2);
                        Application.DoEvents();
                        Check(!clickable.Visible && !menu.Visible,"delete action closes only this pin and its tools");
                    }
                }
            }
            using(var byKey=new ShotPin(new Bitmap(350,100),new Point(10,10),0,true)){
                byKey.Location=new Point(SystemInformation.VirtualScreen.Left-999,0);
                byKey.Show();Application.DoEvents();
                var process=typeof(ShotPin).GetMethod("ProcessCmdKey",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                var input=Message.Create(byKey.Handle,0x100,(IntPtr)Keys.Delete,IntPtr.Zero);
                process.Invoke(byKey,new object[]{input,Keys.Delete});
                Check(!byKey.Visible,"Delete key dismisses an active pin");
            }
            using(var pin=new ShotPin(ScreenSample(),new Point(10,10),16,true)){
                pin.Location=new Point(SystemInformation.VirtualScreen.Left-pin.Width-800,0);
                pin.Show();Application.DoEvents();
                Check(pin.TopMost && !pin.ShowInTaskbar,"pin floats above desktop");
                float before=pin.Factor;
                pin.Zoom(new Point(60,42),.75f);
                Check(pin.Factor<before,"pin scale changes");
                using(var preview=new Bitmap(pin.Width,pin.Height)){
                    pin.DrawToBitmap(preview,pin.ClientRectangle);
                    preview.Save("build/shot-pin.png");
                }
                Mouse(pin,0x204,40,50);Mouse(pin,0x205,40,50);
                Check(!pin.Visible,"right click closes pinned image");
            }
        }
    }
    internal sealed partial class ShotEditor
    {
        internal void WheelAt(int x,int y,int delta)
        {
            OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,x,y,delta));
        }
        internal void ForceTestAnimation(){effects=true;}
        internal bool AnimatingNow {get{return animating && View!=Document.Area;}}
        internal bool NavigateRecognizedImage()
        {
            var prior=View;
            var sample=new Point(prior.X+prior.Width/2,prior.Y+prior.Height/2);
            var point=SourceAt(sample);
            OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,sample.X,sample.Y,120));
            if(View.Width<=prior.Width || Math.Abs(SourceAt(sample).X-point.X)>1)return false;
            var from=View;
            OnMouseDown(new MouseEventArgs(MouseButtons.Middle,1,sample.X,sample.Y,0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Middle,0,sample.X+20,sample.Y-32,0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Middle,1,sample.X+20,sample.Y-32,0));
            if(View.X!=from.X+20 || View.Y!=from.Y-32 || Reader==null)return false;
            var line=page.Lines[1].Bounds;
            var at=new Point(View.X+(int)((line.X+15)*viewScale),View.Y+(int)((line.Top+line.Height/2)*viewScale));
            OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,at.X,at.Y,0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left,1,at.X,at.Y,0));
            if(!Reader.Selected.Contains("Take a walk"))return false;
            ReadAction(0);
            return !reading && (Bar.CornerBox.Right<=View.Left || Bar.CornerBox.Left>=View.Right);
        }
        internal bool Press(Keys key)
        {
            var msg=Message.Create(Handle,0x100,(IntPtr)(key&Keys.KeyCode),IntPtr.Zero);
            return ProcessCmdKey(ref msg,key);
        }
    }
    internal sealed partial class Host
    {
        partial void CaptureTestBounds(ref Rectangle area)
        {
            area=new Rectangle(SystemInformation.VirtualScreen.Left-1850,0,1550,810);
        }
        internal bool PinRecognition(Bitmap image)
        {
            if(menu!=null)menu.CloseNow();
            var box=ShotBounds();
            MakePin(image,new Point(15,15),0);
            var pin=pins[0];
            try{
                pin.Zoom(new Point(8,14),.5f);pin.Opacity=.5;pin.Location=box.Location;
                var message=Message.Create(pin.Handle,0x100,(IntPtr)79,IntPtr.Zero);
                var method=typeof(ShotPin).GetMethod("ProcessCmdKey",
                    System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                if(!(bool)method.Invoke(pin,new object[]{message,Keys.O}))return false;
                if(editor==null || editor.Reader==null || editor.Document.Area.Size!=image.Size)return false;
                var sw=System.Diagnostics.Stopwatch.StartNew();
                while(editor.Reader.Box.ReadOnly && sw.ElapsedMilliseconds<5000){
                    Application.DoEvents();Thread.Sleep(2);
                }
                bool ok=editor.Reader.Value.Contains("Take a walk") && editor.Reader.Value.Contains("京都");
                if(ok && !editor.NavigateRecognizedImage())throw new Exception("Cannot zoom, pan and select a line while reading an image");
                editor.Close();
                return ok && pin.Visible && pin.Factor<1 && !pin.IsDisposed && editor==null;
            }
            finally{CancelShots();ClosePins();}
        }
        internal bool CapturePreferencesRespond()
        {
            Menu();menu.View.SetTab(3,true);
            PickSetting(Key.OmitPet,0);PickSetting(Key.AutoRead,0);
            PickSetting(Key.ShotMotion,0);
            PickSetting(Key.Loupe,0);PickSetting(Key.Rounded,0);
            Save();
            var p=Prefs.Read(saveTo);
            return !p.ShotHide && p.ShotAutoRead && !p.ShotLoupe && !p.ShotMotion && p.ShotRadius==16;
        }
    }
}
