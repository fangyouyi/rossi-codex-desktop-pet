using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
using InKey=System.Windows.Input.Key;
namespace Rossi
{
    internal sealed partial class DeskWindow
    {
        Grid notesGrid;
        void NotePage(){
            var page=Put(body,GridOf("*","65 * 12"));
            Put(page,FindBar("搜索便签","新建便签",noteQuery,s=>{noteQuery=s;FillNotes();},OpenNew));
            notesGrid=GridOf("* 12 * 12 *","*");
            list=Put(page,Scroll(notesGrid),0,1);list.Margin=M(21,2,21);
            FillNotes();
        }
        static string RecentTime(long ticks){
            if(ticks<=0 || ticks>=DateTime.MaxValue.Ticks)return "";
            var dt=new DateTime(ticks);
            if(dt.Date==DateTime.Today)return dt.ToString("HH:mm");
            return dt.ToString(dt.Year==DateTime.Today.Year?"M月d日":"yyyy年M月d日");
        }
        void FillNotes(){
            RemoveListActions();notesGrid.Children.Clear();notesGrid.RowDefinitions.Clear();
            var items=Book.Notes.FindAll(n=>DeskBook.Contains(n.Title,noteQuery) || DeskBook.Contains(n.Body,noteQuery));
            items.Sort((a,b)=>a.Pinned==b.Pinned?b.Modified.CompareTo(a.Modified):b.Pinned.CompareTo(a.Pinned));
            if(items.Count==0){
                var slot=Put(notesGrid,new Grid());Grid.SetColumnSpan(slot,5);
                Empty(slot,noteQuery.Length==0?"还没有便签":"没有匹配的便签","note",null,null,99);
                return;
            }
            int i=0;
            foreach(var note in items){
                NoteItem item=note;
                int c=i%3,r=i/3;
                if(c==0)notesGrid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(170)});
                var card=GridOf("*","* 35");
                var outer=Put(notesGrid,new ButtonGlass(this,dark,LensKind.Card,16,card),2*c,r);
                outer.BorderThickness=new Thickness(.8);outer.BorderBrush=line;outer.Margin=M(1,0,1,12);
                var label=GridOf("*","27 *");label.Margin=M(14,10,14);
                string title,summary;DeskBook.Summary(item.Title,item.Body,out title,out summary);
                Put(label,Txt(title,14.1,fg,true));
                var content=Put(label,Txt(summary,12.8,sub),0,1);
                content.VerticalAlignment=VerticalAlignment.Top;content.TextWrapping=TextWrapping.Wrap;content.LineHeight=19;content.Margin=M(0,4);
                Put(card,ActionButton("card-"+i,title,label,()=>EditNote(item),null,15,false,LensKind.Inset));
                var tools=Put(card,GridOf("* 30 30","*"),0,1);tools.Margin=M(14,0,7,4);
                Put(tools,Txt(RecentTime(item.Modified),11.5,dim));
                Put(tools,Tool("card-copy"+i,"复制便签","copy",()=>{
                    if(copy((item.Title.Length>0?item.Title+Environment.NewLine:"")+item.Body))Flash("已复制");else Flash("复制失败",true);
                },dim,28,15),1);
                Put(tools,Tool("card-pin"+i,item.Pinned?"从桌面收起":"贴到桌面",item.Pinned?"unpin":"pin",()=>{
                    if(Save(b=>b.Notes.Find(x=>x.Id==item.Id).Pinned=!item.Pinned)){
                        FillNotes();Flash(item.Pinned?"已从桌面收起":"已贴到桌面");
                    }
                },item.Pinned?warning:sub,28,16,item.Pinned?soft:null),2);
                i++;
            }
        }
        internal void EditPinnedNote(string id){
            var item=Book.Notes.Find(n=>n.Id==id);
            if(item==null || modal!=null)return;
            Request(()=>{if(tab!=1)SelectTab(1);EditNote(item);});
        }
        void EditNote(NoteItem item){
            string id=item!=null?item.Id:DeskBook.Id();
            bool pin=item!=null && item.Pinned;
            var title=Field(null,item==null?"":item.Title,"便签标题",100);
            var text=Field(null,item==null?"":item.Body,"便签内容",262144,true);
            Action save=()=>{
                if(String.IsNullOrWhiteSpace(text.Text) && String.IsNullOrWhiteSpace(title.Text)){text.Focus();return;}
                if(!Save(b=>{
                    var n=b.Notes.Find(x=>x.Id==id);
                    if(n==null){n=new NoteItem{Id=id};b.Notes.Add(n);}
                    n.Title=title.Text.Trim();n.Body=text.Text;n.Pinned=pin;n.Modified=DateTime.Now.Ticks;
                }))return;
                noteQuery="";RenderPage(true,-1);
            };
            var editor=EditorPage(item==null?"新建便签":"编辑便签",item!=null,save,()=>Confirm("删除这张便签？","删除",()=>{
                if(Save(b=>b.Notes.RemoveAll(x=>x.Id==id)))RenderPage(true,-1);
            }));
            var grid=Put(editor,GridOf("* 12 122","36 12 *"));
            actions["title"]=title;actions["content"]=text;
            Put(grid,Input(title,"标题（可选）"));
            var toggle=Put(grid,new Grid(),2);
            Action refresh=null;
            refresh=()=>{
                toggle.Children.Clear();
                var row=Row();row.HorizontalAlignment=HorizontalAlignment.Center;
                row.Children.Add(Icon(pin?"check":"pin",pin?warning:sub,15));
                var label=Txt(pin?"已贴到桌面":"贴到桌面",12.6,pin?warning:fg,true);label.Margin=M(6);row.Children.Add(label);
                Put(toggle,ActionButton("pinNote","贴到桌面",row,()=>{pin=!pin;dirty=true;refresh();},pin?soft:ink,12));
            };
            refresh();
            var area=Put(grid,Input(text,"便签内容",false,raised),0,2);Grid.SetColumnSpan(area,3);
            Track(title,text);text.Focus();
        }
    }
    internal sealed class Sticky:DeskSurface
    {
        internal const int W=246,H=184;
        readonly Action<string> edit,unpin;
        readonly Action<string,int,int> position;
        readonly DispatcherTimer moved=new DispatcherTimer();
        NoteItem note;
        bool live;
        int spotX,spotY;
        internal Sticky(NoteItem item,bool black,bool test,bool eco,Action<string> editNote,Action<string> remove,Action<string,int,int> move)
            :base(black,test,eco,null){
            Title="洛茜 · 便签";Topmost=true;ShowActivated=false;Width=W;Height=H;
            edit=editNote;unpin=remove;position=move;
            Update(item,black,eco);
            moved.Interval=TimeSpan.FromMilliseconds(350);
            moved.Tick+=(s,e)=>SaveSpot();
            LocationChanged+=(s,e)=>{if(live && IsVisible && !fixture){moved.Stop();moved.Start();}};
            Closing+=(s,e)=>{if(live && moved.IsEnabled)SaveSpot();moved.Stop();live=false;};
        }
        void SaveSpot(){
            moved.Stop();
            if(!live || fixture)return;
            Win.Bounds b;
            if(!Win.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(this).Handle,out b))return;
            if(b.left==spotX && b.top==spotY)return;
            spotX=b.left;spotY=b.top;position(note.Id,spotX,spotY);
        }
        internal void ShowAt(System.Drawing.Rectangle bounds,System.Drawing.Point point,float dpi,int index){
            int w=(int)Math.Round(W*dpi),h=(int)Math.Round(H*dpi);
            int gap=(int)(16*dpi);
            int col=(index/Math.Max(1,(bounds.Height-gap)/(h+gap)))%Math.Max(1,(bounds.Width-gap)/(w+gap));
            int row=index%Math.Max(1,(bounds.Height-gap)/(h+gap));
            spotX=note.Left??(bounds.Right-(w+gap)*(col+1));
            spotY=note.Top??(bounds.Top+gap+row*(h+gap));
            if(!fixture && note.Left.HasValue && note.Top.HasValue){
                var screen=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(spotX,spotY));
                if(screen.Bounds.Contains(spotX,spotY))bounds=screen.WorkingArea;
            }
            PresentNear(bounds,point,dpi,W,H,0,spotX,spotY);
            live=true;MoveIn(Root,0,4,145);
        }
        internal void Update(NoteItem item,bool black,bool eco){
            if(note!=null && note.Body==item.Body && note.Title==item.Title && dark==black){note=item;ApplyMaterial(eco);return;}
            note=item;PaintTheme(black);ApplyMaterial(eco);
            Root.Children.Clear();actions.Clear();
            var grid=Put(Root,GridOf("*","44 * 14"));
            var head=Put(grid,GridOf("19 * 27 27","*"));
            head.Margin=M(12,2,8);head.Background=Brushes.Transparent;
            Put(head,(FrameworkElement)Icon("pin",warning,14));
            var label=Put(head,Txt(item.Title==""?"便签":item.Title,13.5,fg,true),1);label.Margin=M(5,0,5);
            Put(head,Tool("edit","编辑便签","edit",()=>edit(note.Id),sub,26,14),2);
            Put(head,Tool("unpin","收起便签","x",()=>unpin(note.Id),sub,26,15),3);
            DragRegion(head);
            var t=Txt(note.Body,13.2,fg);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;t.LineHeight=21;t.Margin=M(0,2,3);
            var view=Put(grid,Scroll(t),0,1);view.Margin=M(16,1,11);
            view.MouseDoubleClick+=(s,e)=>edit(note.Id);
        }
    }
}
