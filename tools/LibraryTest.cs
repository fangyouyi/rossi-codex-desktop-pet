using System;
using System.Collections.Generic;
using System.IO;
namespace Rossi
{
    internal static class LibraryTest
    {
        static int checks;
        static void Verify(bool condition,string text){
            checks++;if(!condition)throw new InvalidOperationException(text);
            Console.WriteLine("PASS "+text);
        }
        static void Main(){
            string folder=Path.GetFullPath("QA/Library-"+DeskBook.Id().Substring(0,7));
            var store=new DeskStore(folder);
            var file=Path.Combine(folder,"desk.json");
            var day=new DateTime(2028,2,29,9,30,0);
            string today=DeskBook.DateKey(day),tomorrow=DeskBook.DateKey(day.AddDays(1));
            var midnight=day.Date.AddDays(1);
            Verify(DeskBridge.CalendarStamp(day,false)==DeskBridge.CalendarStamp(midnight.AddTicks(-1),false),"empty day: no unnecessary minute refresh");
            Verify(DeskBridge.CalendarStamp(midnight.AddTicks(-1),false)!=DeskBridge.CalendarStamp(midnight,false),"empty day: date rolls over on March 1 after leap day");
            Verify(DeskBridge.CalendarStamp(day,true)!=DeskBridge.CalendarStamp(day.AddMinutes(1),true) && DeskBridge.CalendarStamp(day,true)==DeskBridge.CalendarStamp(day.AddSeconds(59),true),"task clock: refresh once per minute");
            Verify(!store.Unavailable && store.Snapshot.Prompts.Count==0 && !File.Exists(file),"empty library is clean");
            const string body="  请整理「调试」\r\n  {标题} 💡 \t '<&>'  \r\n";
            Verify(store.Commit(b=>{
                string first=b.Tag(" 开发 "),second=b.Tag("Codex");
                b.Prompts.Add(new PromptItem{Id=DeskBook.Id(),Title="代码检查",Body=body,Star=true,Tags=new List<string>{first,second}});
                b.Notes.Add(new NoteItem{Id=DeskBook.Id(),Title="便签",Body=body,Pinned=true,Left=-150,Top=14,Modified=1});
                b.Tasks.Add(new PlanItem{Id=DeskBook.Id(),Title="早会",Day=today,Time="09:30",Daily=true});
                b.Tasks.Add(new PlanItem{Id=DeskBook.Id(),Title="发布",Day=tomorrow,Daily=false});
            }),"save all types atomically");
            var reopened=new DeskStore(folder);
            Verify(!reopened.Unavailable && !reopened.Recovered,"reopen library");
            var p=reopened.Snapshot.Prompts[0];
            Verify(p.Body==body && p.Star && p.Tags.Count==2,"keep emoji, spaces, indentation and line breaks");
            Verify(p.Match("开发",true,"调试 代码 CoDeX") && !p.Match("其他",false,"代码"),"search titles, tags and body");
            Verify(!reopened.Commit(b=>b.ChangeTag("开发","CODEX")),"reject duplicate names");
            Verify(reopened.Commit(b=>b.ChangeTag("开发","工程")) && reopened.Snapshot.Prompts[0].Tags.Contains("工程"),"rename tag carries references");
            Verify(reopened.Commit(b=>b.ChangeTag("工程","")) && reopened.Snapshot.Prompts[0].Body==body,"removing tag keeps prompts");
            Verify(reopened.Snapshot.Notes[0].Pinned && reopened.Snapshot.Notes[0].Left==-150,"desktop sticky restoration");
            Verify(reopened.Snapshot.ListDay(day.AddDays(-1)).Count==0 && reopened.Snapshot.ListDay(day).Count==1 && reopened.Snapshot.ListDay(day.AddDays(1)).Count==2,"leap day, one-off and recurring calendar");
            Verify(DeskBook.ParseTime("9：05")=="09:05" && DeskBook.ParseTime("1300")=="13:00" && DeskBook.ParseTime("25:31")==null,"time field validation");
            Verify(reopened.TakeDue(day.AddMinutes(-1))=="" && reopened.TakeDue(day)=="早会" && new DeskStore(folder).TakeDue(day)=="","reminder emitted once even after restart");
            Verify(reopened.Commit(b=>b.Tasks[0].Toggle(today)) && reopened.Snapshot.Tasks[0].Checked(today) && !reopened.Snapshot.Tasks[0].Checked(tomorrow),"independent daily completion");
            Verify(reopened.TakeDue(day.AddDays(1))=="早会","next day reminders reset");
            Verify(reopened.Commit(b=>b.Tasks[0].Toggle(DeskBook.DateKey(day.AddDays(2)))) && reopened.TakeDue(day.AddDays(2))=="","completed task stays silent");
            Verify(reopened.TakeDue(day.AddDays(3).AddHours(1))=="","stale reminders do not replay");
            Verify(!reopened.Commit(b=>b.Prompts[0].Body="") && reopened.Snapshot.Prompts[0].Body==body && new DeskStore(folder).Snapshot.Prompts[0].Body==body,"invalid update rolled back");
            File.WriteAllText(file,"{");var recovered=new DeskStore(folder);
            Verify(recovered.Recovered && !recovered.Unavailable && recovered.Snapshot.Prompts[0].Body==body,"backup recovery");
            Verify(recovered.Commit(b=>b.Tag("新标签")) && new DeskStore(folder).Snapshot.Tags.Contains("新标签") && Directory.GetFiles(folder,"*.damaged-*").Length==1,"retain damaged copy");
            File.WriteAllText(file,"broken");File.WriteAllText(file+".bak","broken");var invalid=new DeskStore(folder);
            Verify(invalid.Unavailable && !invalid.Commit(b=>b.Tag("X")) && File.ReadAllText(file)=="broken","never overwrite an unreadable library");
            var clockPrefs=new Prefs{StandMinutes=0};
            var c=new ClockState(clockPrefs);
            c.Begin(25);c.PauseOrResume();
            Verify(c.Active && c.Paused && c.Remain>1490 && !c.Check(WorkTracker.Now+1800000),"paused focus ignores the old deadline");
            var settingFile=Path.Combine(folder,"timer.json");
            Verify(clockPrefs.Save(settingFile),"pause can be persisted");
            var restored=Prefs.Read(settingFile);
            var timer=new ClockState(restored);
            Verify(timer.Active && timer.Paused && timer.Remain==c.Remain,"restore paused focus with identical remaining time");
            timer.PauseOrResume();Verify(!timer.Paused && timer.Check(restored.FocusUntil) && timer.Notice=="专注完成","resume and finish once");
            timer.Begin(5,TimerKind.Break);timer.PauseOrResume();timer.Cancel();
            Verify(!timer.Active && !timer.Paused && restored.FocusPausedMs==0 && !timer.Breaking,"stop clears a paused break");
            var reminders=new DeskStore(Path.Combine(folder,"unrelated"));
            var late=day.AddHours(2);
            Verify(reminders.Commit(b=>b.Tasks.Add(new PlanItem{Id=DeskBook.Id(),Title="送检",Daily=false,Time="09:30",Day=today})) &&
              reminders.Snapshot.Tasks[0].IsDue(late) && reminders.TakeDue(late)=="" && !reminders.Snapshot.Tasks[0].IsDue(day.AddDays(1)),"overdue remains visible for the day without replaying a stale notification");
            var longText=new string('测',PromptItem.ContentLimit-4)+" 🎶 ";
            Verify(longText.Length==PromptItem.ContentLimit && reminders.Commit(b=>b.Prompts.Add(new PromptItem{Id=DeskBook.Id(),Title="上限",Body=longText})) && new DeskStore(Path.Combine(folder,"unrelated")).Snapshot.Prompts[0].Body==longText,"524288 UTF-16 units round-trip including a surrogate pair");
            Verify(reminders.Options.Save() && reminders.Snapshot.Prompts.Count==1,"view settings isolated from text");
            var groups=new DeskStore(Path.Combine(folder,"groups"));
            Verify(groups.Commit(b=>{
                b.Tasks.Add(new PlanItem{Id="a",Title="A",Day=today,Time="09:30"});
                b.Tasks.Add(new PlanItem{Id="b",Title="B",Day=today,Time="09:30"});
                b.Tasks.Add(new PlanItem{Id="c",Title="C",Day=today,Time="10:00"});
            }),"seed overlapping reminders");
            TaskReminder marked;
            Verify(groups.TakeDue(day,out marked)=="2 项任务" && marked!=null,"group contains just tasks already due");
            Verify(groups.Commit(b=>b.Tasks[2].Toggle(today)) && marked.Describe(groups.Snapshot)=="2 项任务","unrelated item does not consume a group");
            Verify(groups.Commit(b=>b.Tasks.RemoveAt(1)) && marked.Describe(groups.Snapshot)=="A","deleted task drops out of the queued group");
            Verify(groups.Commit(b=>b.Tasks[0].Title="new") && marked.Describe(groups.Snapshot)=="new","use latest title for queued reminder");
            Verify(groups.Commit(b=>b.Tasks[0].Time="09:55") && marked.Describe(groups.Snapshot)=="","rescheduled task does not reuse prior reminder");
            Console.WriteLine("Checks="+checks+" failures=0");
        }
    }
}
