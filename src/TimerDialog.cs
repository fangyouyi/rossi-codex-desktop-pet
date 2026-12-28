using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using InKey=System.Windows.Input.Key;
using Pnt=System.Drawing.Point;

namespace Rossi
{
    // Only the explicit editor accepts keyboard focus. The desktop widget
    // and the settings flyout remain passive while reading or typing.
    internal sealed class TimerDialog:DeskSurface
    {
        const int W=396,H=358;
        readonly DeskCommand command;
        readonly TextBox work,rest,longRest,every;
        readonly TextBlock hint,summary;
        readonly Button save,start,pause,longPause,manual,automatic;
        bool running,cycle;

        internal TimerDialog(DeskBridge.Config state,bool test,DeskCommand submit)
            :base(state.Black,test,state.Economy,null){
            command=submit;
            Title="洛茜 · 自定义番茄钟";Topmost=true;
            var panel=Put(Root,GridOf("*","36 9 34 30 25 38 9 25 38 * 36"));
            panel.Margin=M(18,12,18,18);
            var header=Put(panel,GridOf("24 * A 4 28","*"));
            header.Background=Brushes.Transparent;
            DragRegion(header);
            Put(header,(FrameworkElement)Icon("clock",fg,18));
            Put(header,Txt("自定义番茄钟",16,fg,true),1).Margin=M(4);
            Put(header,Btn("resetTimer","恢复默认",ResetDraft,false,null,28),2);
            Put(header,Tool("closeTimer","取消","x",Close,sub,28,16),4);

            var modes=Put(panel,GridOf("* *","*"),0,2);
            var rail=Put(modes,new ButtonGlass(this,dark,LensKind.Rail,17));
            Grid.SetColumnSpan(rail,2);rail.IsHitTestVisible=false;rail.Bind(modes);
            manual=ModeButton(modes,0,"manualCycle","手动",false);
            automatic=ModeButton(modes,1,"autoCycle","自动轮换",true);
            summary=Put(panel,Txt("",12,sub),0,3);summary.Margin=M(3);
            var plan=state.Plan;
            var labels=Put(panel,GridOf("* 18 *","*"),0,4);
            Put(labels,Txt("专注（分钟）",12.5,fg,true)).Margin=M(3);
            Put(labels,Txt("短休息（分钟）",12.5,fg,true),2).Margin=M(3);
            var fields=Put(panel,GridOf("* 18 *","*"),0,5);
            work=Number(fields,0,"focusMinutes","专注",plan.Focus);
            rest=Number(fields,2,"breakMinutes","短休息",plan.Rest);
            labels=Put(panel,GridOf("* 18 *","*"),0,7);
            Put(labels,Txt("长休息（分钟）",12.5,fg,true)).Margin=M(3);
            Put(labels,Txt("长休息间隔（轮）",12.5,fg,true),2).Margin=M(3);
            fields=Put(panel,GridOf("* 18 *","*"),0,8);
            longRest=Number(fields,0,"longBreakMinutes","长休息",plan.LongRest);
            every=Number(fields,2,"longBreakEvery","长休息间隔",plan.Every,true);
            hint=Put(panel,Txt("",12,sub),0,9);hint.Margin=M(3);
            var footer=Put(panel,GridOf("* 7 * 7 * 7 98","*"),0,10);
            save=Put(footer,Btn("saveTimer","仅保存",()=>Submit(DeskAction.SaveTimer),false,null,36));
            pause=Put(footer,Btn("startBreak","短休息",()=>Submit(DeskAction.StartBreak),false,null,36),2);
            longPause=Put(footer,Btn("startLongBreak","长休息",()=>Submit(DeskAction.StartLongBreak),false,null,36),4);
            start=Put(footer,Btn("startFocus","开始专注",()=>Submit(DeskAction.StartFocus),true,null,36),6);
            SetCycle(plan.Auto);
            SetRunning(state.FocusUntil>0 || state.PausedMs>0);
            PreviewKeyDown+=(s,e)=>{
                if(e.Key==InKey.Escape){e.Handled=true;Close();}
                else if(e.Key==InKey.Enter && Keyboard.FocusedElement is TextBox){
                    e.Handled=true;Submit(DeskAction.SaveTimer);
                }
            };
        }
        Button ModeButton(Grid row,int col,string key,string name,bool auto){
            var label=Txt(name,12.7,fg,true);label.HorizontalAlignment=HorizontalAlignment.Center;
            var button=Put(row,ActionButton(key,name,label,()=>SetCycle(auto),null,14),col);
            button.Margin=new Thickness(3);
            return button;
        }
        void SetCycle(bool auto){
            cycle=auto;
            foreach(var button in new[]{manual,automatic}){
                bool selected=button==(auto?automatic:manual);
                var glass=(ButtonGlass)button.Content;
                glass.Kind=selected?LensKind.Selected:LensKind.Inset;
                ((TextBlock)glass.Child).Foreground=selected?fg:sub;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button,selected?"已选中":"未选中");
            }
            ShowHint();
        }
        TextBox Number(Grid parent,int col,string id,string name,int initial,bool rounds=false){
            var row=Put(parent,GridOf("30 4 * 4 30","*"),col);
            int maximum=rounds?ClockState.MaxEvery:ClockState.MaxMinutes;
            string unit=rounds?"轮":"分钟";
            // Do not truncate a pasted 1800 to 180. Validate the whole input.
            var field=Field(id,initial.ToString(),name+"（"+unit+"）",32);
            field.TextAlignment=TextAlignment.Center;field.FontSize=16;field.FontWeight=FontWeights.SemiBold;
            field.GotKeyboardFocus+=(s,e)=>field.SelectAll();
            field.TextChanged+=(s,e)=>ShowHint();
            Action<int> adjust=delta=>{
                int n;
                if(!ClockState.ParseMinutes(field.Text,out n) || n>maximum){Invalid(field,name,maximum);return;}
                field.Text=Math.Max(1,Math.Min(n+delta,maximum)).ToString();
                field.Focus();field.SelectAll();
            };
            Put(row,Tool(id+"Less",name+"减少一"+unit,"minus",()=>adjust(-1),sub,30,15,ink));
            var box=Put(row,Input(field,"",false,raised),2);
            box.Padding=M(1,0,1);
            Put(row,Tool(id+"More",name+"增加一"+unit,"plus",()=>adjust(1),sub,30,15,ink),4);
            field.PreviewKeyDown+=(s,e)=>{
                if(e.Key==InKey.Up || e.Key==InKey.Down){adjust(e.Key==InKey.Up?1:-1);e.Handled=true;}
            };
            return field;
        }
        void ResetDraft(){
            work.Text=ClockState.DefaultFocus.ToString();rest.Text=ClockState.DefaultBreak.ToString();
            longRest.Text=ClockState.DefaultLongBreak.ToString();every.Text=ClockState.DefaultEvery.ToString();
            SetCycle(false);work.Focus();work.SelectAll();
        }
        void ShowHint(){
            if(hint==null)return;
            int n;
            bool valid=ClockState.ParseMinutes(every.Text,out n) && ClockState.ValidEvery(n);
            summary.Text=!cycle?"每段结束后提醒你，下一段由你手动开始。":
                !valid?"休息结束后自动开始下一轮专注。":"每完成 "+n+" 轮专注就长休息，休息结束后自动专注。";
            hint.Foreground=sub;
            hint.Text=running?"保存后本段时长不变，切换模式或间隔会重新计轮。":"时长 1–180 分钟，间隔 1–12 轮。开始时自动保存。";
        }
        void Invalid(TextBox field,string name,int maximum=ClockState.MaxMinutes){
            hint.Foreground=warning;hint.Text=name+"请输入 1–"+maximum+" 的整数。";
            field.Focus();field.SelectAll();
        }
        void Submit(DeskAction action){
            int f,b,l,n;
            if(!ClockState.ParseMinutes(work.Text,out f)){Invalid(work,"专注时长");return;}
            if(!ClockState.ParseMinutes(rest.Text,out b)){Invalid(rest,"短休息时长");return;}
            if(!ClockState.ParseMinutes(longRest.Text,out l)){Invalid(longRest,"长休息时长");return;}
            if(!ClockState.ParseMinutes(every.Text,out n) || !ClockState.ValidEvery(n)){
                Invalid(every,"长休息间隔",ClockState.MaxEvery);return;
            }
            if(running && action!=DeskAction.SaveTimer)return;
            command(action,new TimerPlan(f,b,l,n,cycle));Close();
        }
        internal void SetRunning(bool active){
            if(running==active && !String.IsNullOrEmpty(hint.Text))return;
            running=active;
            start.Visibility=pause.Visibility=longPause.Visibility=active?Visibility.Collapsed:Visibility.Visible;
            Grid.SetColumnSpan(save,active?7:1);
            ShowHint();
        }
        internal void Restore(DeskBridge.Config state){
            ShowActivated=false;
            PresentNear(state.Area,state.Foot,state.Dpi,W,H,state.Avoid);
            ShowActivated=!fixture;
        }
        internal void Display(DeskBridge.Config state,TodayPane origin){
            var area=state.Area;
            var anchor=state.Foot;
            float dpi=state.Dpi;
            int gap=state.Avoid;
            if(origin!=null && origin.IsVisible){
                var hwnd=new WindowInteropHelper(origin).Handle;
                Win.Bounds bounds;
                if(Win.GetWindowRect(hwnd,out bounds)){
                    anchor=new Pnt((bounds.left+bounds.right)/2,bounds.bottom);
                    if(!fixture){
                        area=System.Windows.Forms.Screen.FromPoint(anchor).WorkingArea;
                        dpi=Win.Dpi(hwnd);
                    }
                    gap=(bounds.right-bounds.left)/2+(int)(10*dpi);
                }
            }
            PresentNear(area,anchor,dpi,W,H,gap);
            if(!fixture){work.Focus();work.SelectAll();}
        }
    }
}
