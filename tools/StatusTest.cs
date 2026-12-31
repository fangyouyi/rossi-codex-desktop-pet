using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace Rossi
{
    // Render the same transparent layer as Island, using only synthetic conversations.
    internal static class StatusTest
    {
        const int Column=Glass.ExpandedW+44;

        static Entry[] Samples(){
            long stamp=DateTime.Today.AddHours(14).AddMinutes(30).ToUniversalTime().Ticks/TimeSpan.TicksPerMillisecond;
            var rows=new[]{
                new Entry{Mode=ActionKind.Waiting,Title="选择复测范围"},
                new Entry{Mode=ActionKind.Waiting,Approval=true,Title="更新本地依赖"},
                new Entry{Mode=ActionKind.Failed,Title="导出测试报告"},
                new Entry{Mode=ActionKind.Finished,Title="整理答辩演示稿"},
                new Entry{Mode=ActionKind.Reviewing,Title="核对界面布局"},
                new Entry{Mode=ActionKind.Working,Title="复测视频样本",Step="编辑文件",Changes=11,Commands=45}
            };
            for(int i=0;i<rows.Length;i++){
                var row=rows[i];
                row.Order=i;row.Id="demo-"+i;
                row.Changed=stamp-i*60000;
                row.Started=(i<4?row.Changed:WorkTracker.Now)-(i+1)*60000-17000;
            }
            return rows;
        }

        static Inbox InboxFor(params Entry[] entries){
            var info=new WorkInfo{Online=true,Entries=entries,Mode=entries[0].Mode};
            foreach(var e in entries){
                if(e.Mode==ActionKind.Failed)info.Failures++;
                else if(e.Mode==ActionKind.Finished)info.Successes++;
                else info.Active++;
                if(e.Mode==ActionKind.Waiting)info.Waiting++;
                if(e.Mode==ActionKind.Reviewing)info.Reviews++;
            }
            var inbox=new Inbox();inbox.Update(info);return inbox;
        }

        static Bitmap Render(Glass view,int scale,bool expanded){
            int w=expanded?Glass.ExpandedW:view.Width;
            int h=expanded?view.FullHeight:view.ClosedHeight;
            var image=new Bitmap((w+2*Glass.Pad)*scale,(h+2*Glass.Pad+4)*scale,PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(image))
                view.Paint(g,w,h,expanded?1:0,scale,0,Glass.Nothing,true,0);
            return image;
        }

        // Compare local luminance edges inside the leading symbol, excluding captions.
        // A different flat tint or different status text cannot replace the symbol.
        static int[] Edges(Bitmap image,int height,int center){
            var values=new int[24*22];int index=0;
            int cy=Glass.Pad+4+height/2;
            for(int y=cy-11;y<cy+11;y++)
            for(int x=Glass.Pad+center-12;x<Glass.Pad+center+12;x++){
                var a=image.GetPixel(x,y);var b=image.GetPixel(x+1,y);
                values[index++]=(3*(a.R-b.R)+6*(a.G-b.G)+a.B-b.B)/10;
            }
            return values;
        }
        static void CheckSymbols(Prefs prefs,Entry[] entries,bool expanded){
            var marks=new int[entries.Length][];
            for(int i=0;i<entries.Length;i++){
                using(var view=new Glass(prefs,InboxFor(entries[i]),new ClockState(prefs)))
                using(var image=Render(view,1,expanded)){
                    if(!view.ShowClosed || view.Hint)throw new Exception("Missing detailed strip");
                    marks[i]=Edges(image,expanded?view.FirstHeight:view.ClosedHeight,expanded?26:17);
                }
                for(int j=0;j<i;j++){
                    int distinct=0;
                    for(int k=0;k<marks[i].Length;k++)
                        if(Math.Abs(marks[i][k]-marks[j][k])>20)distinct++;
                    if(distinct<12)throw new Exception(String.Format(
                        "Indistinct status marks {0}/{1}, dark={2}, expanded={3}, differing edges={4}",
                        entries[i].Title,entries[j].Title,prefs.Dark,expanded,distinct));
                }
            }
        }

        static void Put(Graphics g,Glass view,int scale,int center,int top,bool expanded){
            using(var layer=Render(view,scale,expanded))
                g.DrawImageUnscaled(layer,center*scale-layer.Width/2,(top-Glass.Pad-4)*scale);
        }

        static void Preview(Entry[] rows,int scale,bool compact,string name){
            int height=compact?rows.Length*46+66:rows.Length*Glass.RowH+98;
            using(var image=new Bitmap(2*Column*scale,height*scale,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(image)){
                for(int col=0;col<2;col++){
                    bool dark=col==0;
                    int center=col*Column+Column/2;
                    var area=new Rectangle(col*Column*scale,0,Column*scale,height*scale);
                    using(var background=new LinearGradientBrush(area,
                        dark?Color.FromArgb(86,80,78):Color.FromArgb(249,244,238),
                        dark?Color.FromArgb(33,33,33):Color.FromArgb(197,195,191),65f))
                        g.FillRectangle(background,area);
                    var prefs=new Prefs{Dark=dark,ActivityDisplay=1};
                    if(compact){
                        for(int i=0;i<rows.Length;i++)
                            using(var single=new Glass(prefs,InboxFor(rows[i]),new ClockState(prefs)))
                                Put(g,single,scale,center,19+i*46,false);
                    }else{
                        using(var view=new Glass(prefs,InboxFor(rows),new ClockState(prefs))){
                            Put(g,view,scale,center,21,true);
                            Put(g,view,scale,center,21+view.FullHeight+18,false);
                        }
                    }
                    if(compact){
                        prefs.ActivityDisplay=0;
                        using(var hint=new Glass(prefs,InboxFor(rows[5]),new ClockState(prefs)))
                        using(var pair=new Glass(prefs,InboxFor(rows[5],rows[4]),new ClockState(prefs))){
                            if(!hint.Hint || !pair.Hint)throw new Exception("Missing discreet activity hint");
                            Put(g,hint,scale,center-Column/5,height-44,false);
                            Put(g,pair,scale,center+Column/5,height-44,false);
                        }
                    }
                }
                image.Save(Path.Combine("build",name+".png"),ImageFormat.Png);
            }
        }
        [STAThread] static int Main(){
            Directory.CreateDirectory("build");
            var rows=Samples();
            Preview(rows,2,false,"status");
            Preview(rows,1,false,"status-100");
            Preview(rows,2,true,"status-compact");
            try{
                foreach(bool dark in new[]{true,false})
                foreach(bool expanded in new[]{true,false})
                    CheckSymbols(new Prefs{Dark=dark,ActivityDisplay=1},rows,expanded);
            }catch(Exception ex){
                Console.Error.WriteLine("FAIL "+ex.Message);
                return 1;
            }
            Console.WriteLine("PASS distinct conversation symbols in both themes, cards and strips");
            return 0;
        }
    }
}
