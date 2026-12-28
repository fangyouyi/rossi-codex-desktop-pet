using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Drawing.Imaging;
using System.IO;
namespace Rossi
{
    static class DeskSamples
    {
        internal static ImageSource Art(){
            using(var painter=new Painter())using(var ms=new MemoryStream()){
                painter.Portrait.Save(ms,ImageFormat.Png);ms.Position=0;
                var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=ms;b.EndInit();b.Freeze();return b;
            }
        }
        internal static DeskStore Build(){
            var store=new DeskStore("QA/Demo-"+DeskBook.Id().Substring(0,7));
            if(!store.Commit(b=>{
                string[] labels={"开发","写作","设计","学习","日常"};
                foreach(string tag in labels)b.Tag(tag);
                string[] names={"提交前检查","润色一段文字","界面走查","读懂一个开源项目","整理会议纪要","拆解今天的任务","悬疑伏笔","科幻世界观","精读论文","每周回顾","接口边界","对白修改"};
                string[] bodies={
                  "检查这次改动是否遗漏边界条件。优先列出影响用户的错误，注明文件位置和最小修复方案。\n\n逐项验证空输入、重复点击、网络中断和撤销操作。每个问题附上可复现的步骤、预期结果与实际表现。\n\n最后单独列出尚未验证的部分。",
                  "保留原意和事实，删去重复的表达。语气自然，句子要短，直接给出修改后的正文。",
                  "从第一次使用的角度检查页面。找出最容易误点的操作，给出更清楚的布局和交互方案。",
                  "从入口开始，带我梳理模块之间的调用关系。用一个实际例子说明数据如何流动。",
                  "将记录整理为已确认的决定、待处理的问题和下一步行动。保留原始日期。","按优先级整理今天的工作，并给每项任务一个预计用时。",
                  "从场景里的普通物件选一个伏笔。让它先以自然的理由出现，再在结尾改变读者的判断。",
                  "从一个日常习惯出发，设想它在太空城市中会发生的变化，把原因写进行动与对白。",
                  "先说明论文在解决什么问题，然后用一个具体例子拆解方法和局限。",
                  "按本周进展、待确认事项与下一步整理这份工作记录。删掉重复的事项。",
                  "列出请求超时、重复提交和输入为空时的预期行为，写成可直接运行的测试。",
                  "保留人物各自的口吻，删去对剧情的直接解释，让对白更像两个人真的在说话。"};
                for(int i=0;i<names.Length;i++){
                    var p=new PromptItem{Id=DeskBook.Id(),Title=names[i],Body=bodies[i],Star=i==0 || i==2};
                    p.Tags.Add(labels[i==5?4:i==7?1:i%labels.Length]);if(i==0 || i==3)p.Tags.Add(labels[i==0?3:0]);b.Prompts.Add(p);
                }
                string[] notes={"发布清单","交互细节","读书摘记","周末采购"};
                string[] tips={"核对版本号\n检查安装包和回滚说明\n晚饭前发给测试同学","卡片边缘留出一点宽容空间。\n关闭的位置固定，避免误触。","先找到要解决的问题，再决定从哪一章开始。","咖啡豆、柠檬、牛奶\n给桌上添一小盆薄荷。"};
                for(int i=0;i<notes.Length;i++)b.Notes.Add(new NoteItem{Id=DeskBook.Id(),Body=tips[i],Title=notes[i],Pinned=i==0,Modified=DateTime.Now.AddHours(-i).Ticks});
                string[] tasks={"整理昨天的反馈","检查编辑器快捷键","散步十分钟","备份项目文件"};
                for(int i=0;i<tasks.Length;i++){
                    var t=new PlanItem{Id=DeskBook.Id(),Title=tasks[i],Time=(9+i*2).ToString("00")+":30",Day=DeskBook.DateKey(DateTime.Today),Daily=i==2 || i==3};
                    if(i==0)t.Toggle(t.Day);
                    b.Tasks.Add(t);
                }
            }))throw new Exception("fixtures");
            return store;
        }
        internal static void Shot(DeskSurface window,string name,double q=1){
            var root=window.VisualRoot;
            var size=new Size(window.Width,window.Height);
            root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
            var image=new RenderTargetBitmap((int)(q*size.Width),(int)(q*size.Height),96*q,96*q,PixelFormats.Pbgra32);
            image.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var f=File.Create(Path.Combine("QA",name+".png")))png.Save(f);
        }
    }
}