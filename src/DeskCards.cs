using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

namespace Rossi
{
    internal sealed partial class DeskWindow
    {
        UniformGrid cards;
        Grid editorFooter;
        TextBlock counter;
        Grid confirmation;
        Action hideFeedback;
        readonly System.Windows.Threading.DispatcherTimer copiedDelay=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1260)};
        void ResetFeedback(){
            copiedDelay.Stop();
            if(hideFeedback!=null)hideFeedback();
            hideFeedback=null;confirmation=null;
        }
        void CopyCard(PromptItem item,FrameworkElement card,Grid check,Action change){
            if(!copy(item.Body)){Flash("复制失败，请重试",true);return;}
            ResetFeedback();
            confirmation=check;
            check.Visibility=Visibility.Visible;
            hideFeedback=()=>{check.Visibility=Visibility.Hidden;confirmation=null;change();};
            change();MoveIn(check,0,2,125);
            if(!card.IsMouseOver)card.BringIntoView();
            copiedDelay.Start();
        }
        void RefreshCounter(){
            if(counter==null)return;
            var date=DateTime.Today;
            var key=DeskBook.DateKey(date);
            var tasks=Book.ListDay(date);
            counter.Text=tasks.FindAll(t=>t.Checked(key)).Count+" / "+tasks.Count;
        }
        static int ColumnsFor(double width){
            return width>=1060?4:width>=767?3:2;
        }
        void AppendPrompts(int count){
            int end=Math.Min(shown+count,matches.Count);
            while(shown<end){
                int n=shown++;
                var item=matches[n];
                var card=GridOf("*","*");
                card.Margin=M(5,1,5,9);card.Height=93;
                string title,summary;
                DeskBook.Summary(item.Title,item.Body,out title,out summary);
                var content=GridOf("*","20 37 20");
                content.Margin=M(13,7,11,7);
                var heading=Put(content,Txt(title,14.2,fg,true));
                heading.Margin=M(0,0,46);
                if(title.Length>10)heading.ToolTip=title;
                // Only the preview is shortened. The copy action always uses the saved text.
                summary=summary.Replace("\r\n"," ").Replace('\r',' ').Replace('\n',' ');
                var words=Put(content,Txt(summary,12.4,sub),0,1);
                words.TextWrapping=TextWrapping.Wrap;
                words.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
                words.LineHeight=17;words.MaxHeight=34;words.Margin=M(0,1,1);
                words.VerticalAlignment=VerticalAlignment.Top;
                var footer=Put(content,GridOf("* 20","*"),0,2);
                var labels=Put(footer,Txt(String.Join("    ",item.Tags.ConvertAll(x=>"#"+x)),11.1,dim));
                labels.Margin=M(0,2,0,0);
                var copyHint=Put(footer,(FrameworkElement)Icon("copy",sub,14),1);copyHint.Opacity=0;
                var check=Put(footer,GridOf("18 A","*"));
                Grid.SetColumnSpan(check,2);
                check.Visibility=Visibility.Hidden;
                check.HorizontalAlignment=HorizontalAlignment.Right;
                Put(check,(FrameworkElement)Icon("check",fg,14));
                Put(check,Txt("已复制",11.3,fg,true),1);
                Action tone=null;
                var hit=Put(card,ActionButton("prompt"+n,"复制 "+title,content,()=>CopyCard(item,card,check,tone),ink,15,false,LensKind.Card));
                hit.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;EditPrompt(item,"");};
                var plate=(ButtonGlass)hit.Content;
                Lip(plate);
                var tools=Put(card,Place(Row(),HorizontalAlignment.Right,VerticalAlignment.Top));
                tools.Margin=M(0,4,5);
                var star=Tool("fav-"+n,item.Star?"取消收藏":"收藏","star",()=>{
                    double offset=list.VerticalOffset;
                    if(Save(b=>b.Prompts.Find(x=>x.Id==item.Id).Star=!item.Star)){
                        initialRows=shown;RenderPage(false);list.ScrollToVerticalOffset(offset);
                    }
                },item.Star?warning:sub,26,14.5);
                var edit=Tool("mod-"+n,"编辑","edit",()=>EditPrompt(item,""),sub,26,14);
                tools.Children.Add(star);tools.Children.Add(edit);
                tone=()=>{
                    bool active=card.IsMouseOver || card.IsKeyboardFocusWithin;
                    plate.Related(active);
                    bool copied=confirmation==check;
                    copyHint.Opacity=active && !copied?.96:0;
                    labels.Margin=M(0,2,copied?46:0);
                    star.Opacity=item.Star || active?1:0;
                    edit.Opacity=active?1:.57;
                };
                card.MouseEnter+=(s,e)=>tone();card.MouseLeave+=(s,e)=>tone();
                hit.MouseEnter+=(s,e)=>tone();hit.MouseLeave+=(s,e)=>tone();
                card.IsKeyboardFocusWithinChanged+=(s,e)=>tone();
                tone();cards.Children.Add(card);
            }
        }
    }
}
