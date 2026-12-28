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
        const int PromptBatch=18;
        List<PromptItem> matches;
        int shown,initialRows;
        void FromClipboard(){
            string text=paste();
            if(String.IsNullOrWhiteSpace(text))Flash("剪贴板里没有文字");
            else if(text.Length>PromptItem.ContentLimit)Flash("文字过长，请分段保存");
            else EditPrompt(null,text);
        }
        Grid TwoPanes(out Grid left,int width=174){
            var all=Put(body,GridOf(width+" 1 *","*"));
            left=Put(all,new Grid{Background=Tone("07A08D75","0C000000")});
            Put(all,Rule(line,true),1);
            return Put(all,new Grid{Background=tint},2);
        }
        FrameworkElement FindBar(string placeholder,string add,string value,Action<string> update,Action action,bool fromClipboard=false){
            var row=GridOf(fromClipboard?"* 10 36 8 A":"* 10 A","*");
            row.Margin=M(21,15,21,13);
            search=Field("search",value,placeholder,160);
            var box=Input(search,placeholder,true);Put(row,box,0);
            search.TextChanged+=(s,e)=>{if(search!=null)update(search.Text);};
            search.KeyDown+=(s,e)=>{
                if(e.Key==InKey.Enter && tab==0 && results!=null && results.Children.Count>0 && !String.IsNullOrEmpty(query)){
                    FrameworkElement element;
                    if(actions.TryGetValue("prompt0",out element) && element.IsVisible){
                        ((Button)element).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;
                    }
                }
            };
            if(fromClipboard)Put(row,Tool("clipboard","从剪贴板新建","paste",FromClipboard,sub,36,17,ink),2);
            Put(row,Btn("create",add,action,true,"plus",36),fromClipboard?4:2);
            return row;
        }
        void PromptPage(){
            Grid rail;var right=TwoPanes(out rail);
            if(tag!="" && !Book.Tags.Contains(tag))tag="";
            var left=Put(rail,GridOf("*","82 36 * 47 48"));left.Margin=M(12,13,12);
            var major=Put(left,new StackPanel());
            major.Children.Add(Filter("all","全部提示词","all",Book.Prompts.Count,tag=="" && !stars,()=>ChooseTag("",false)));
            major.Children.Add(Filter("stars","收藏","star",Book.Prompts.FindAll(p=>p.Star).Count,stars,()=>ChooseTag("",true)));
            var group=Put(left,GridOf("* 30","*"),0,1);
            var title=Put(group,Txt("标签",12,dim,true));title.Margin=M(11);
            Put(group,Tool("addTag","新建标签","plus",()=>EditTag(null),sub,28,15),1);
            var tags=new StackPanel();
            var selected=tag;
            int index=0;
            foreach(string value in Book.Tags){
                string label=value;int n=index++;
                var g=GridOf("* 28","37");
                g.Margin=M(0,0,0,3);
                if(value==selected)g.Background=Brushes.Transparent;
                var groupButton=Filter("tag"+n,label,"hash",Book.Prompts.FindAll(p=>p.Tags.Contains(label)).Count,value==selected,()=>ChooseTag(label,false),true);
                Put(g,groupButton);
                var edit=Put(g,Tool("tag-edit"+n,"编辑标签","edit",()=>EditTag(label),dim,27,13),1);
                edit.Opacity=value==selected?1:0;
                g.MouseEnter+=(s,e)=>edit.Opacity=1;
                g.MouseLeave+=(s,e)=>edit.Opacity=value==selected?1:0;
                tags.Children.Add(g);
            }
            Put(left,Scroll(tags),0,2);
            var today=Put(left,GridOf("* 30","*"),0,3);
            var taskLine=GridOf("26 * A","*");taskLine.Margin=M(10,0,7);
            Put(taskLine,(FrameworkElement)Icon("calendar",sub,16));
            Put(taskLine,Txt("今天",13,fg,true),1);
            counter=Put(taskLine,Txt("",11.8,sub),2);RefreshCounter();
            Put(today,ActionButton("toToday","今天的任务",taskLine,()=>GoToday(false,null)));
            var show=store.Options.ShowToday;
            Put(today,Tool("desktopToday",show?"收起桌面任务":"显示桌面任务","monitor",()=>SetToday(!show),show?fg:dim,29,16,show?chosen:null),1);
            var launch=Put(left,GridOf("65 4 *","*"),0,4);
            Put(launch,Launcher("newCodex","Codex",()=>LaunchChat(DeskAction.NewCodex),true));
            Put(launch,Launcher("newWeb","ChatGPT",()=>LaunchChat(DeskAction.NewWeb),true),2);
            if(Book.Prompts.Count==0 && !stars && tag.Length==0){
                var start=Put(right,Place(new StackPanel(),HorizontalAlignment.Center,VerticalAlignment.Center));
                start.Margin=M(0,0,0,24);
                var art=Face(89,104);art.Margin=M(0,0,0,18);start.Children.Add(art);
                var create=Btn("create","新建提示词",OpenNew,true,"plus",37);
                create.Width=147;start.Children.Add(create);
                var import=Btn("clipboard","从剪贴板新建",FromClipboard,false,"paste",37);
                import.Margin=M(0,9);import.Width=147;start.Children.Add(import);
                return;
            }
            var zone=Put(right,GridOf("*","65 * 10"));
            Put(zone,FindBar("搜索标题、正文或 #标签","新建",query,q=>{query=q;FillPrompts();},OpenNew,true));
            list=Put(zone,Scroll(results=new StackPanel()),0,1);list.Margin=M(15,0,11);
            list.ScrollChanged+=(s,e)=>{
                if(s==list && matches!=null && shown<matches.Count &&
                    ((e.VerticalChange>0 && e.ExtentHeightChange==0 && list.ScrollableHeight-list.VerticalOffset<340) ||
                    (list.ViewportHeight>0 && list.ExtentHeight>0 && list.ScrollableHeight<1))){
                    // ScrollViewer can remember End as +infinity. Anchor it to
                    // the previous pixel, otherwise each layout requests End again.
                    double offset=list.VerticalOffset;
                    AppendPrompts(PromptBatch);
                    list.ScrollToVerticalOffset(offset);
                }
            };
            FillPrompts();
        }
        Button Filter(string id,string title,string icon,int count,bool current,Action go,bool little=false){
            var g=GridOf("23 * A","*");g.Margin=M(9,0,little?6:10);
            Put(g,Place((FrameworkElement)Icon(icon,current?fg:sub,little?14:16),HorizontalAlignment.Left,VerticalAlignment.Center));
            Put(g,Txt(title,13,current?fg:sub,current),1);
            if(count>0){
                var label=Put(g,Txt(count.ToString(),11.5,current?sub:dim),2);label.Margin=M(4);
            }
            var b=ActionButton(id,title,g,go,current?chosen:null,10);b.Height=36;b.Margin=M(0,0,0,little?0:4);return b;
        }
        void ChooseTag(string name,bool star){
            tag=name;stars=star;query="";RenderPage(false);if(list!=null)MoveIn(list,0,3,117);
        }
        void EditTag(string original){
            bool add=original==null;var area=new StackPanel();
            area.Children.Add(Txt(add?"新建标签":"编辑标签",15,fg,true));
            var value=Field("tagName",original,"标签名称",32);
            var input=Input(value,"标签名称");input.Margin=M(0,16,0,17);area.Children.Add(input);
            var bar=GridOf("* A 8 A","35");
            if(!add)Put(bar,Place(Tool("removeTag","删除标签","trash",()=>{
                DropOverlay();
                Confirm("删除标签并保留提示词？","删除",()=>{
                    if(Save(b=>b.ChangeTag(original,null))){if(tag==original)tag="";RenderPage(false);}
                });
            },warning),HorizontalAlignment.Left,VerticalAlignment.Center));
            Action commit=()=>{
                string s=value.Text.Trim().TrimStart('#').Trim();
                if(s==""){value.Focus();return;}
                if(Book.Tags.Exists(v=>DeskBook.Same(v,s) && v!=original)){Flash("标签已存在");return;}
                if(!Save(b=>{if(add)b.Tag(s);else b.ChangeTag(original,s);}))return;
                DropOverlay();ChooseTag(s,false);
            };
            Put(bar,Btn("cancelTag","取消",DropOverlay),1);
            Put(bar,Btn("saveTag","保存",commit,true),3);
            area.Children.Add(bar);Overlay(Pop(area));
            value.KeyDown+=(s,e)=>{if(e.Key==InKey.Enter){e.Handled=true;commit();}};
            value.Focus();value.SelectAll();
        }
        void RemoveListActions(){
            var keys=new List<string>();
            foreach(var k in actions.Keys)if(k.StartsWith("prompt") || k.StartsWith("fav-") || k.StartsWith("mod-") || k.StartsWith("card-"))keys.Add(k);
            foreach(var k in keys)actions.Remove(k);
        }
        void Empty(Panel panel,string title,string icon,string button,Action action,double padding){
            var block=Put(panel,new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=M(0,padding)});
            if(icon=="copy" && portrait!=null){
                var mark=Face(66,78);mark.Margin=M(0,0,0,12);block.Children.Add(mark);
            }else{
                var mark=Box(ink,20,Icon(icon,sub,25));mark.Width=52;mark.Height=52;mark.Margin=M(0,0,0,12);block.Children.Add(mark);
            }
            var name=Txt(title,14,sub,true);name.HorizontalAlignment=HorizontalAlignment.Center;block.Children.Add(name);
            if(button!=null){
                var add=Btn("emptyAdd",button,action,true,"plus");add.HorizontalAlignment=HorizontalAlignment.Center;add.Margin=M(0,18);block.Children.Add(add);
            }
        }
        void FillPrompts(){
            if(results==null || tab!=0 || editing)return;
            ResetFeedback();light.Clear();RemoveListActions();
            results.Children.Clear();
            matches=Book.Prompts.FindAll(p=>p.Match(tag,stars,query));shown=0;
            int count=Math.Max(PromptBatch,initialRows);initialRows=0;
            list.ScrollToHome();
            if(matches.Count==0){
                if(!String.IsNullOrWhiteSpace(query))Empty(results,"没有匹配的提示词","search",null,null,102);
                else if(stars)Empty(results,"暂无收藏","star",null,null,102);
                else Empty(results,"还没有提示词","copy",null,null,86);
                return;
            }
            cards=Put(results,new UniformGrid{Columns=ColumnsFor(list.ViewportWidth)});
            cards.SizeChanged+=(s,e)=>{if(s==cards)cards.Columns=ColumnsFor(e.NewSize.Width);};
            AppendPrompts(count);
        }
        Grid EditorPage(string title,bool exists,Action save,Action delete){
            ResetBody();editing=true;
            abandon=()=>RenderPage(true,-1);
            primary=save;
            var pane=Put(body,GridOf("*","60 * 67"));pane.Margin=M(26,0,26);
            var bar=Put(pane,GridOf("32 * A","*"));
            Put(bar,Tool("back","返回","prev",()=>Request(abandon),sub,30,18));
            var heading=Put(bar,Txt(title,16,fg,true),1);heading.Margin=M(6);
            if(exists)Put(bar,Tool("delete","删除","trash",delete,warning),2);
            var buttons=editorFooter=Put(pane,GridOf("* A 9 A","*"),0,2);

            Put(buttons,Btn("cancel","取消",abandon),1);
            Put(buttons,Btn("save","保存",save,true),3).ToolTip="Ctrl + Enter";
            MoveIn(pane,9,0);
            return Put(pane,new Grid(),0,1);
        }
        void Track(params TextBox[] inputs){
            foreach(var f in inputs)f.TextChanged+=(s,e)=>dirty=true;
        }
        void EditPrompt(PromptItem item,string clip){
            string id=item!=null?item.Id:DeskBook.Id();
            var selected=item!=null?new List<string>(item.Tags):tag==""?new List<string>():new List<string>{tag};
            var title=Field(null,item==null?"":item.Title,"标题",100);
            var text=Field(null,item==null?clip:item.Body,"提示词内容",0,true);
            var fresh=Field(null,"","新标签",32);
            Action commit=()=>{
                if(String.IsNullOrWhiteSpace(text.Text)){text.Focus();Flash("请输入提示词");return;}
                if(text.Text.Length>PromptItem.ContentLimit){Flash("正文超出上限，请分段保存",true);return;}
                string add=fresh.Text.Trim().TrimStart('#').Trim();
                if(add.Length>0 && !selected.Exists(x=>DeskBook.Same(x,add)))selected.Add(add);
                if(!Save(b=>{
                    var p=b.Prompts.Find(x=>x.Id==id);
                    if(p==null){p=new PromptItem{Id=id,Star=stars};b.Prompts.Insert(0,p);}
                    p.Title=title.Text.Trim();p.Body=text.Text;p.Tags.Clear();
                    foreach(string v in selected){string t=b.Tag(v);if(!p.Tags.Contains(t))p.Tags.Add(t);}
                }))return;
                if(tag!="" && !selected.Contains(tag))tag="";
                query="";RenderPage(true,-1);
            };
            var place=EditorPage(item==null?"新建提示词":"编辑提示词",item!=null,commit,()=>Confirm("删除这条提示词？","删除",()=>{
                if(Save(b=>b.Prompts.RemoveAll(p=>p.Id==id)))RenderPage(true,-1);
            }));
            var length=Put(editorFooter,Txt("",11.6,dim));
            length.ToolTip="按 UTF-16 计数，换行和表情可能占两位";
            Action count=()=>{
                int n=text.Text.Length;
                length.Text=n.ToString("N0")+"  /  "+PromptItem.ContentLimit.ToString("N0");
                length.Foreground=n>PromptItem.ContentLimit?warning:dim;
            };
            text.TextChanged+=(s,e)=>count();count();
            actions["title"]=title;actions["content"]=text;actions["newTag"]=fresh;
            var layout=Put(place,GridOf("148 23 *","*"));
            var right=Put(layout,GridOf("*","36 12 *"),2);
            Put(right,Input(title,"标题（可选）"));Put(right,Input(text,"提示词内容"),0,2);
            var rail=Put(layout,GridOf("*","29 * 10 36"));
            Put(rail,Txt("标签",12.5,sub,true));
            var choices=new StackPanel();
            Put(rail,Scroll(choices),0,1);
            var addBox=GridOf("* 34","*");
            Action show=null;
            show=()=>{
                choices.Children.Clear();
                var available=new List<string>(Book.Tags);
                foreach(string added in selected)if(!available.Contains(added))available.Add(added);
                int i=0;
                foreach(var option in available){
                    string group=option;bool on=selected.Contains(group);
                    var g=GridOf("22 * 23","*");g.Margin=M(8,0,4);
                    Put(g,(FrameworkElement)Icon("hash",sub,14));
                    Put(g,Txt(group,12.8,on?fg:sub,on),1);
                    if(on)Put(g,(FrameworkElement)Icon("check",fg,15),2);
                    var b=ActionButton("select-"+i,group,g,()=>{
                        if(!selected.Remove(group))selected.Add(group);dirty=true;show();
                    },on?chosen:null,9);
                    b.Height=33;b.Margin=M(0,1,2,1);choices.Children.Add(b);i++;
                }
            };
            Action addTag=()=>{
                string v=fresh.Text.Trim().TrimStart('#').Trim();
                if(v=="")return;
                string prior=Book.Tags.Find(x=>DeskBook.Same(x,v));
                if(!selected.Exists(x=>DeskBook.Same(x,v)))selected.Add(prior??v);
                fresh.Clear();dirty=true;show();fresh.Focus();
            };
            Put(addBox,Input(fresh,"新标签"));
            Put(addBox,Tool("attachTag","添加标签","plus",addTag,fg),1);
            Put(rail,addBox,0,3);
            fresh.KeyDown+=(s,e)=>{if(e.Key==InKey.Enter){e.Handled=true;addTag();}};
            show();Track(title,text,fresh);dirty=clip.Length>0;
            if(item==null && clip=="")text.Focus();else title.Focus();
        }
    }
}
