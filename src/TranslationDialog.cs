using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    // Settings and the per-request preview are separate. Saving credentials
    // never starts a translation, even when launched from an OCR selection.
    internal sealed class TranslationDialog : Form
    {
        readonly bool dark,settings;
        readonly string path;
        readonly float zoom;
        readonly Font input;
        readonly TextBox address,model,token,source,result;
        readonly Button primary,secondary,cancel;
        TranslationOptions config;
        string status;
        CancellationTokenSource pending;
        Point grabbed;
        bool moving;
        int Px(int n){return (int)Math.Round(n*zoom);}
        Rectangle Box(int x,int y,int w,int h){return new Rectangle(Px(x),Px(y),Px(w),Px(h));}
        internal TranslationDialog(string store,bool ink,Point at,float dpi,string sample)
        {
            settings=sample==null;dark=ink;path=store;
            var screen=Screen.FromPoint(at).WorkingArea;
            int height=settings?398:484;
            zoom=Math.Min(dpi,Math.Min((screen.Width-12f)/498,(screen.Height-12f)/height));
            StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
            ShowInTaskbar=false;TopMost=true;AutoScaleMode=AutoScaleMode.None;
            ClientSize=new Size(Px(498),Px(height));DoubleBuffered=true;
            Location=new Point(screen.X+(screen.Width-Width)/2,screen.Y+(screen.Height-Height)/2);
            BackColor=dark?ShotUi.Night:Color.FromArgb(247,246,244);
            ForeColor=Ink.Text(dark);
            input=new Font("Microsoft YaHei UI",14*zoom,GraphicsUnit.Pixel);
            Text=settings?"洛茜 · 翻译设置":"洛茜 · 翻译成中文";
            config=TranslationOptions.Load(store);
            if(settings){
                address=Field(85,31,false);address.MaxLength=1024;
                model=Field(159,31,false);model.MaxLength=180;
                token=Field(233,31,false);token.MaxLength=4096;
                token.UseSystemPasswordChar=true;
                if(config!=null){address.Text=config.Address;model.Text=config.Model;token.Text=config.Token;}
                // A saved token must never be inherited by a different service.
                address.TextChanged+=(s,e)=>{if(!Disposing && !token.IsDisposed)token.Clear();};
                status="仅保存到本机，使用当前 Windows 账户保护。保存不会发送请求。";
                primary=Btn("保存",352,339,121,true);primary.Click+=(s,e)=>SaveSettings();
                secondary=Btn("清除配置",24,339,122,false);secondary.Enabled=File.Exists(path);
                secondary.Click+=(s,e)=>{
                    try{File.Delete(path);DialogResult=DialogResult.OK;}
                    catch(Exception){SetStatus("无法清除配置，请检查文件权限。");}
                };
            }else{
                source=Field(101,119,true);source.Text=sample;source.MaxLength=Math.Max(12000,sample.Length);
                result=Field(267,89,true);result.ReadOnly=true;
                status="只发送上框中的文字，不发送图片。服务商可能收取费用。";
                primary=Btn("发送并翻译",326,425,147,true);primary.Click+=Submit;
                secondary=Btn("复制译文",24,425,122,false);secondary.Enabled=false;
                secondary.Click+=(s,e)=>SetStatus(ShotOutput.CopyText(result.Text)?"已复制译文":"剪贴板忙，请重试");
                source.TextChanged+=(s,e)=>{
                    if(Disposing || result.IsDisposed || pending!=null)return;
                    result.Clear();secondary.Enabled=false;
                    SetStatus("只发送上框中的文字，不发送图片。服务商可能收取费用。");
                };
            }
            cancel=Btn("关闭",209,height-59,108,false);
            cancel.Click+=(s,e)=>Close();
        }
        TextBox Field(int top,int height,bool multi)
        {
            var b=new TextBox{Multiline=multi,BorderStyle=BorderStyle.None,Font=input,ForeColor=ForeColor,
                BackColor=dark?Color.FromArgb(53,53,55):Color.White,
                ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None,
                Bounds=Box(35,top,428,height),AutoSize=false};
            Controls.Add(b);return b;
        }
        Button Btn(string name,int x,int y,int w,bool strong)
        {
            var b=new Button{Text=name,Font=input,FlatStyle=FlatStyle.Flat,UseVisualStyleBackColor=false,
                BackColor=strong?Ink.Signal(false):dark?Color.FromArgb(60,59,62):Color.FromArgb(232,231,229),
                ForeColor=strong?Color.White:ForeColor,Bounds=Box(x,y,w,38),Cursor=Cursors.Hand};
            b.FlatAppearance.BorderSize=0;
            using(var r=Glass.Rounded(b.ClientRectangle,Px(14)))b.Region=new Region(r);
            Controls.Add(b);return b;
        }
        void SetStatus(string text){status=text;Invalidate();}
        void SaveSettings()
        {
            var options=new TranslationOptions{Address=address.Text.Trim(),Model=model.Text.Trim(),Token=token.Text.Trim()};
            if(!options.Valid()){SetStatus("请填 HTTPS 接口和模型名。本机回环地址也可用 HTTP。");return;}
            try{options.Save(path);DialogResult=DialogResult.OK;}
            catch(Exception){SetStatus("保存失败，请检查当前用户对设置目录的写入权限。");}
        }
        async void Submit(object sender,EventArgs e)
        {
            if(config==null || pending!=null)return;
            if(String.IsNullOrWhiteSpace(source.Text) || source.TextLength>12000){
                SetStatus("请选择 1–12000 个字符。");return;
            }
            pending=new CancellationTokenSource();
            primary.Enabled=false;secondary.Enabled=false;source.ReadOnly=true;result.Clear();
            SetStatus("正在翻译…  关闭窗口可取消等待");
            try{
                string translated=await config.Send(source.Text,pending.Token);
                if(!IsDisposed){
                    result.Text=translated.Replace("\r\n","\n").Replace("\n","\r\n");
                    secondary.Enabled=true;SetStatus("翻译完成，请核对译文。");
                }
            }
            catch(OperationCanceledException){if(!IsDisposed)SetStatus("翻译已取消或超时。");}
            catch(HttpRequestException ex){
                int code;
                if(!IsDisposed)SetStatus(int.TryParse(ex.Message,out code)?"服务返回 HTTP "+code+"，请检查接口、密钥与额度。":"连接失败，请检查地址与网络。");
            }
            catch(Exception){if(!IsDisposed)SetStatus("返回内容无法读取，请确认接口兼容 Chat Completions。");}
            finally{
                pending.Dispose();pending=null;
                if(!IsDisposed){primary.Enabled=true;source.ReadOnly=false;}
            }
        }
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);int round=2;
            Win.DwmSetWindowAttribute(Handle,33,ref round,4);
            Activate();
        }
        void Caption(Graphics g,string value,int y,bool title=false)
        {
            using(var ft=new Font("Microsoft YaHei UI",(title?19:12.5f)*zoom,title?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            using(var b=new SolidBrush(title?ForeColor:Ink.Sub(dark)))
            using(var fmt=new StringFormat{FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter,
                LineAlignment=StringAlignment.Center})
                g.DrawString(value,ft,b,Box(23,y,452,30),fmt);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            Caption(g,settings?"翻译设置":"翻译成中文",17,true);
            foreach(var b in settings?new[]{address,model,token}:new[]{source,result}){
                var r=b.Bounds;r.Inflate(Px(11),Px(8));
                Glass.Pill(g,b.BackColor,r.X,r.Y,r.Width,r.Height,Px(11));
            }
            if(settings){
                Caption(g,"接口地址   ·   兼容 Chat Completions，可填到 /v1",46);
                Caption(g,"模型名称",120);Caption(g,"API 密钥   ·   本机服务可留空，更换地址会清空密钥",194);
            }
            else{
                Uri endpoint;
                string target=config!=null && TranslationOptions.Endpoint(config.Address,out endpoint)?endpoint.AbsoluteUri:"未配置";
                Caption(g,"发送至  "+target,55);Caption(g,"中文译文",231);
            }
            Caption(g,status,settings?290:378);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            moving=e.Y<Px(44) && e.Button==MouseButtons.Left;grabbed=e.Location;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if(moving)Location=new Point(Left+e.X-grabbed.X,Top+e.Y-grabbed.Y);
        }
        protected override void OnMouseUp(MouseEventArgs e){moving=false;if(e.Button==MouseButtons.Right)Close();}
        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if(key==Keys.Escape){Close();return true;}
            return base.ProcessCmdKey(ref msg,key);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && pending!=null)pending.Cancel();
            base.Dispose(disposing);
            if(disposing)input.Dispose();
        }
    }
}
