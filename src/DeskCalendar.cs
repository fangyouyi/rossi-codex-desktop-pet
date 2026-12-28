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
        static string Weekday(DateTime value){return "星期"+"日一二三四五六"[(int)value.DayOfWeek];}
        void ChooseDay(DateTime d){
            if(d.Year<1900 || d.Year>2199)return;
            int sign=d.CompareTo(day);
            day=d.Date;RenderPage(false);
            if(sign!=0)MoveIn(list,Math.Sign(sign)*5,0,126);
        }
        void DayPage(){
            var zone=Put(body,GridOf(tab==2?"326 1 *":"202 1 *","*"));
            var side=Put(zone,new Grid());
            Put(zone,Rule(line,true),1);
            var right=Put(zone,GridOf("*","78 * 13"),2);
            right.Background=tint;
            var head=Put(right,GridOf("* A","*"));head.Margin=M(23,8,19,3);
            var date=Put(head,new StackPanel{VerticalAlignment=VerticalAlignment.Center});
            string name=day.ToString("M 月 d 日",CultureInfo.InvariantCulture);
            string relative=day==DateTime.Today?"今天":day==DateTime.Today.AddDays(1)?"明天":day==DateTime.Today.AddDays(-1)?"昨天":"";
            if(tab==3)name=relative.Length>0?relative:Weekday(day);
            else if(relative.Length>0)name=relative+"   "+name;
            date.Children.Add(Txt(name,18,fg,true));
            var items=Book.ListDay(day);string key=DeskBook.DateKey(day);
            int done=items.FindAll(x=>x.Checked(key)).Count;
            if(tab==2 || relative.Length>0){
                var subline=Txt(Weekday(day)+(tab==2 && items.Count>0?"    "+done+" / "+items.Count:""),12,sub);
                subline.Margin=M(0,3);date.Children.Add(subline);
            }
            Put(head,Btn("create","新建任务",OpenNew,true,"plus",34),1);
            if(tab==2)Month(side);else TodayColumn(side,done,items.Count);
            list=Put(right,Scroll(results=new StackPanel()),0,1);list.Margin=M(13,0,12);
            if(items.Count==0){
                Empty(results,"暂无任务","calendar",null,null,91);return;
            }
            int n=0;
            foreach(var t in items){
                var task=t;bool complete=t.Checked(key);
                var row=GridOf("36 * 33","*");row.MinHeight=64;row.Margin=M(0,2,4,2);
                var circle=TaskMark(complete,false,19);
                var toggle=Put(row,ActionButton("task-done"+n,complete?"标为未完成":"完成任务",circle,()=>{
                    var pos=list.VerticalOffset;
                    if(Save(b=>b.Tasks.Find(x=>x.Id==task.Id).Toggle(key))){RenderPage(false);list.ScrollToVerticalOffset(pos);MoveIn(results,0,2,120);}
                },null,14));
                toggle.Height=36;
                var info=new StackPanel{Margin=M(7,10,6,10),VerticalAlignment=VerticalAlignment.Center};
                var label=Txt(task.Title,14,complete?dim:fg,!complete);
                if(complete)label.TextDecorations=TextDecorations.Strikethrough;
                info.Children.Add(label);
                if(task.Time!="" || task.Daily){
                    var meta=Row();meta.Margin=M(0,5);
                    if(task.Time!=""){
                        meta.Children.Add(Icon("clock",dim,13));
                        var time=Txt(task.Time,11.7,day.Date==DateTime.Today && task.IsDue(DateTime.Now)?warning:sub);time.Margin=M(4,0,11);meta.Children.Add(time);
                    }
                    if(task.Daily){
                        meta.Children.Add(Icon("repeat",dim,13));var d=Txt("每天",11.7,sub);d.Margin=M(4);meta.Children.Add(d);
                    }
                    info.Children.Add(meta);
                }
                if(task.Body!=""){
                    var detail=Txt(task.Body.Replace("\r"," ").Replace("\n"," "),12.2,dim);detail.Margin=M(0,4);info.Children.Add(detail);
                }
                Put(row,ActionButton("task"+n,t.Title,info,()=>EditPlan(task)),1);
                Put(row,Tool("task-edit"+n,"编辑任务","edit",()=>EditPlan(task),dim,29,15),2);
                results.Children.Add(row);
                if(++n<items.Count){var rule=Rule(line);rule.Margin=M(42,0,10);results.Children.Add(rule);}
            }
        }
        void TodayColumn(Grid parent,int done,int count){
            var slot=Put(parent,GridOf("*","56 144 42 * A 8 A"));slot.Margin=M(17,11,17,19);
            var header=Put(slot,GridOf("32 * 32","*"));
            Put(header,Tool("prior","前一天","prev",()=>ChooseDay(day.AddDays(-1))));
            var name=Put(header,Txt(day.ToString("M 月 d 日"),14,fg,true),1);name.HorizontalAlignment=HorizontalAlignment.Center;
            Put(header,Tool("next","后一天","arrow",()=>ChooseDay(day.AddDays(1))),2);
            var ring=Put(slot,new Grid{Width=124,Height=124},0,1);
            var thin=new System.Windows.Shapes.Ellipse{Stroke=ink,StrokeThickness=7};
            ring.Children.Add(thin);
            if(count>0 && done>0){
                double ratio=done/(double)count;double a=Math.PI*2*Math.Min(.99999,ratio);
                var f=new PathFigure{StartPoint=new Point(62,3.5)};
                f.Segments.Add(new ArcSegment(new Point(62+58.5*Math.Sin(a),62-58.5*Math.Cos(a)),new Size(58.5,58.5),0,ratio>.5,SweepDirection.Clockwise,true));
                var path=new System.Windows.Shapes.Path{Data=new PathGeometry(new[]{f}),Stroke=fg,StrokeThickness=7,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
                ring.Children.Add(path);
            }
            var center=Put(ring,new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center});
            var num=Txt(done+" / "+count,21,fg,true);num.HorizontalAlignment=HorizontalAlignment.Center;center.Children.Add(num);
            var small=Txt("已完成",12,dim);small.HorizontalAlignment=HorizontalAlignment.Center;center.Children.Add(small);
            var back=Put(slot,Btn("today","回到今天",()=>ChooseDay(DateTime.Today),false,null,30),0,2);back.HorizontalAlignment=HorizontalAlignment.Center;
            if(day==DateTime.Today)back.Visibility=Visibility.Hidden;
            bool visible=store.Options.ShowToday;
            Put(slot,Btn("showToday",visible?"收起桌面任务":"显示桌面任务",()=>SetToday(!visible),false,"monitor"),0,4);
            Put(slot,Btn("viewCalendar","查看日历",()=>SelectTab(2),false,"calendar"),0,6);
        }
        void Month(Grid parent){
            var calendar=Put(parent,GridOf("*","56 29 * 42"));calendar.Margin=M(17,11,17,15);
            var head=Put(calendar,GridOf("* 33 33","*"));
            var month=Put(head,Txt(day.ToString("yyyy 年 M 月"),16.7,fg,true));month.Margin=M(7);
            Put(head,Tool("prior","上个月","prev",()=>ChooseDay(day.AddMonths(-1))),1);
            Put(head,Tool("next","下个月","arrow",()=>ChooseDay(day.AddMonths(1))),2);
            var week=Put(calendar,new UniformGrid{Columns=7},0,1);
            foreach(char c in "一二三四五六日"){
                var s=Txt(c.ToString(),12.2,dim);s.HorizontalAlignment=HorizontalAlignment.Center;week.Children.Add(s);
            }
            var days=Put(calendar,new UniformGrid{Columns=7,Rows=6},0,2);
            var start=new DateTime(day.Year,day.Month,1);
            start=start.AddDays(-(((int)start.DayOfWeek+6)%7));
            for(int i=0;i<42;i++){
                DateTime d=start.AddDays(i);bool picked=d==day,today=d==DateTime.Today,inside=d.Month==day.Month;
                string k=DeskBook.DateKey(d);
                bool has=Book.Tasks.Exists(t=>t.Occurs(k));
                bool single=has && Book.Tasks.Exists(t=>!t.Daily && t.Occurs(k));
                bool finished=has && !Book.Tasks.Exists(t=>t.Occurs(k) && !t.Checked(k));
                var cell=new Grid();
                var fill=Box(!picked && today?soft:Brushes.Transparent,17);fill.Width=fill.Height=33;
                cell.Children.Add(fill);
                var label=Put(cell,Txt(d.Day.ToString(),13.3,picked?fg:today?warning:inside?fg:dim,picked||today));
                label.HorizontalAlignment=HorizontalAlignment.Center;
                if(!inside)label.Opacity=.53;
                if(has){
                    var dot=Put(cell,Box(picked?fg:finished?dim:warning,2));dot.Width=dot.Height=3.5;
                    dot.HorizontalAlignment=HorizontalAlignment.Center;dot.VerticalAlignment=VerticalAlignment.Center;
                    dot.RenderTransform=new TranslateTransform(0,11.6);
                    if(!single && !today && !picked)dot.Opacity=.46;
                }
                var button=ActionButton("day-"+k,k,cell,()=>ChooseDay(d),picked?chosen:null,16,false,null,true);
                button.Margin=new Thickness(1.5);days.Children.Add(button);
            }
            var bar=Put(calendar,GridOf("A * A","*"),0,3);
            Put(bar,Btn("today","今天",()=>ChooseDay(DateTime.Today),false,null,30));
            Put(bar,Btn("viewTasks","每日任务",()=>SelectTab(3),false,"arrow",30),2);
        }
        void EditPlan(PlanItem item,bool quick=false){
            string id=item!=null?item.Id:DeskBook.Id();
            bool daily=item==null?tab==3 && !quick:item.Daily;
            var title=Field(null,item==null?"":item.Title,"任务名称",160);
            var content=Field(null,item==null?"":item.Body,"备注",32768,true);
            var date=Field(null,item==null?DeskBook.DateKey(day):item.Day,"日期",10);
            var time=Field(null,item==null?"":item.Time,"提醒时间",6);
            Action save=()=>{
                if(String.IsNullOrWhiteSpace(title.Text)){title.Focus();Flash("请输入任务名称");return;}
                DateTime when;string at=DeskBook.ParseTime(time.Text);
                if(!DeskBook.ParseDay(date.Text.Trim(),out when)){Flash("请输入正确日期");date.Focus();date.SelectAll();return;}
                if(at==null){Flash("时间格式为 09:30");time.Focus();time.SelectAll();return;}
                if(!Save(b=>{
                    var row=b.Tasks.Find(x=>x.Id==id);string key=DeskBook.DateKey(when);
                    if(row==null){row=new PlanItem{Id=id};b.Tasks.Add(row);}
                    if(!daily && row.Day!=key && !row.Daily && row.Checked(row.Day)){row.Done.Clear();row.Done.Add(key);}
                    if(row.Time!=at || row.Day!=key)row.LastAlert="";
                    row.Title=title.Text.Trim();row.Body=content.Text;row.Time=at;row.Day=key;row.Daily=daily;
                }))return;
                if(!daily || day<when)day=when;
                RenderPage(true,-1);
            };
            var place=EditorPage(item==null?"新建任务":item.Daily?"编辑每日任务":"编辑任务",item!=null,save,()=>{
                Confirm(item.Daily?"删除这项每日任务及完成记录？":"删除这项任务？","删除",()=>{
                    if(Save(b=>b.Tasks.RemoveAll(x=>x.Id==id)))RenderPage(true,-1);
                });
            });
            actions["title"]=title;actions["content"]=content;actions["date"]=date;actions["time"]=time;
            var pane=Put(place,GridOf("*","36 10 A 36 51 *"));
            Put(pane,Input(title,"任务名称"));
            var labels=Put(pane,GridOf("* 13 * 13 *","30"),0,2);
            var dateLabel=Put(labels,Txt(daily?"开始日期":"日期",12,sub,true));
            Put(labels,Txt("提醒时间",12,sub,true),2);Put(labels,Txt("重复",12,sub,true),4);
            var fields=Put(pane,GridOf("* 13 * 13 *","36"),0,3);
            Put(fields,Input(date,"yyyy-MM-dd"));
            Put(fields,Input(time,"09:30（可留空）"),2);
            var box=Put(fields,new Grid{Background=Brushes.Transparent},4);
            var status=Put(editorFooter,Txt("",12,sub));
            Action feedback=()=>{
                string target=DeskBook.ParseTime(time.Text);
                DateTime start;
                status.Foreground=sub;
                if(target==null){status.Text="时间格式   09:30 或 0930";status.Foreground=warning;return;}
                if(!DeskBook.ParseDay(date.Text.Trim(),out start)){status.Text="日期格式   yyyy-MM-dd";return;}
                if(target==""){status.Text="不提醒";return;}
                var local=DateTime.Now;
                var next=DateTime.ParseExact(target,"HH:mm",CultureInfo.InvariantCulture).TimeOfDay;
                var first=start.Add(next);
                if(daily && start<local.Date)first=local.Date.Add(next);
                bool done=item!=null && item.Checked(DeskBook.DateKey(first));
                if(daily && (first.AddMinutes(1)<=local || done))first=first.AddDays(1);
                else if(done){status.Text="当天已完成";return;}
                if(first.AddMinutes(1)<=local){status.Text="时间已过，任务会留在当天清单";status.Foreground=warning;return;}
                string when=first.Date==local.Date?"今天":first.Date==local.Date.AddDays(1)?"明天":first.ToString("M 月 d 日");
                status.Text=(daily?"下次提醒   ":"提醒   ")+when+"  "+target;
            };
            var shortcuts=Put(pane,Row(),0,4);
            foreach(int minutes in new[]{10,30,60,0}){
                int delta=minutes;
                var quickTime=Btn("after"+delta,delta==0?"清除时间":delta==60?"1 小时后":delta+" 分钟后",()=>{
                    if(delta==0){time.Clear();time.Focus();return;}
                    DateTime due=DateTime.Now.AddMinutes(delta);
                    if(!(daily && item!=null && item.Daily && due.Date==DateTime.Today && String.CompareOrdinal(item.Day,DeskBook.DateKey(due))<=0))
                        date.Text=DeskBook.DateKey(due);
                    time.Text=due.ToString("HH:mm",CultureInfo.InvariantCulture);
                    time.Focus();time.SelectAll();
                },false,null,28);
                quickTime.Margin=M(0,0,7);shortcuts.Children.Add(quickTime);
            }
            time.TextChanged+=(s,e)=>feedback();date.TextChanged+=(s,e)=>feedback();
            var lensPair=Put(box,new ButtonGlass(this,dark,LensKind.Selected,18));
            lensPair.IsHitTestVisible=false;
            lensPair.Pair(box,daily);
            var opts=Put(box,new UniformGrid{Columns=2,Margin=new Thickness(3)});
            var labelsPair=new TextBlock[2];
            Action render=()=>{
                feedback();lensPair.Slide(daily);dateLabel.Text=daily?"开始日期":"日期";
                for(int i=0;i<2;i++){
                    bool active=(i==1)==daily;
                    labelsPair[i].FontWeight=active?FontWeights.Bold:FontWeights.Normal;
                    labelsPair[i].Foreground=active?fg:sub;
                }
            };
            for(int i=0;i<2;i++){
                bool repeat=i==1;string name=repeat?"每天":"仅一次";
                var txt=labelsPair[i]=Txt(name,12.6);
                txt.HorizontalAlignment=HorizontalAlignment.Center;
                opts.Children.Add(ActionButton(repeat?"daily":"once",name,txt,()=>{
                    if(daily==repeat)return;daily=repeat;dirty=true;render();
                },null,16,true));
            }
            render();
            Put(pane,Input(content,"备注（可选）",false,raised),0,5);
            Track(title,content,date,time);title.Focus();
        }
    }
}
