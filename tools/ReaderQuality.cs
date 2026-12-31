using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;

namespace Rossi
{
    // Fixed synthetic text, not the user's clipboard or desktop. Report raw
    // edit distance including punctuation and spaces, plus a whitespace-free
    // score so neither typography nor whitespace errors disappear unnoticed.
    static class ReaderQuality
    {
        static readonly string[][] samples={
            new[]{"洛茜截图，按住鼠标左键拖动选区。","会议记录已保存到下载文件夹。","今天下午 3 点，记得喝杯茶。","发票号码 20261230 金额 128.50 元"},
            new[]{"Please select the text to copy.","Save changes before closing?","Rossi OCR 2026 | build 2.6.0","Hello, Kyoto! 09:45 PM (UTC+8)"},
            new[]{"日本語の文章を選択してコピーします。","東京駅から京都駅までの新幹線","おはようございます。今日はいい天気ですね。","コンピューターの画面を保存する"},
            new[]{"東京 Tokyo 2026 · 快速截图","Email: rossi@example.org","File_01 -> C# / HTTPS: 99.8%","const foo = items[0] ?? null;"}
        };
        static readonly string[] languages={"Chinese","English","Japanese","Mixed & code"};
        static int Distance(string a,string b)
        {
            var row=new int[b.Length+1];
            for(int i=0;i<row.Length;i++)row[i]=i;
            for(int i=0;i<a.Length;i++){
                int prior=row[0];row[0]++;
                for(int j=0;j<b.Length;j++){
                    int old=row[j+1];
                    row[j+1]=Math.Min(Math.Min(row[j],old)+1,prior+(a[i]==b[j]?0:1));
                    prior=old;
                }
            }
            return row[b.Length];
        }
        static Bitmap Sample(int language,int px,bool dark,int method)
        {
            var lines=samples[language];
            int gap=(int)Math.Ceiling(px*(method==2?1.3:1.7));
            var b=new Bitmap(24*px+40,gap*lines.Length+22,PixelFormat.Format32bppRgb);
            using(var g=Graphics.FromImage(b))
            using(var f=new Font(language==0?"Microsoft YaHei UI":language==1?"Segoe UI":
                language==2?"Yu Gothic UI":"Consolas",px,GraphicsUnit.Pixel)){
                g.Clear(dark?Color.FromArgb(35,35,38):Color.White);
                g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
                Color fg=dark?Color.FromArgb(246,246,245):Color.FromArgb(34,34,34);
                for(int i=0;i<lines.Length;i++){
                    if(method==0)using(var brush=new SolidBrush(fg))g.DrawString(lines[i],f,brush,10,9+gap*i);
                    else TextRenderer.DrawText(g,lines[i],f,new Point(10,9+gap*i),fg,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
                }
            }
            return b;
        }
        static string Flat(string text){return text.Replace("\n","").Replace("\r","");}
        // Independent captions. Each sentence appears once, across 12 cards
        // per language. Never change the expected characters after a run.
        static readonly string[][] captions={
            new[]{
                "周六上午十点在图书馆门口见。","请带好雨伞和水杯。","地铁二号线今天正常运行。",
                "未读消息 (8)","图片已保存至相册","切换到深色模式",
                "订单预计于 7 月 16 日送达。","实付金额为 56.80 元。","查看物流详情",
                "会场位于北楼三层。","从东门进入后向右转。","下一场分享将在十分钟后开始。",
                "搜索文件和文件夹","上次修改于昨天 18:06","此设备上的磁盘空间不足。",
                "今晚的月亮很亮。","沿着河岸慢慢骑车吧。","远处有一座石桥。",
                "正在同步 23 个项目","可用空间还有 72 GB。","按住鼠标左键以移动图片。",
                "把表格放到文档末尾。","请先核对小数点后的两位。","导出为只读副本",
                "明日天气多云转晴","最高气温 26℃","紫外线指数中等",
                "酒店地址为西湖路 38 号。","从车站步行约十二分钟。","访客请在服务台登记。",
                "请问在哪里办理退票？","自助服务机在入口左侧。","末班车即将发车。",
                "春天的樱花已经开了。","周末一起去公园拍照。","你想坐靠窗的位置吗？"
            },
            new[]{
                "Pick up the keys at the front desk.","Your room is on the third floor.","Breakfast is served until nine.",
                "New message from Mia","The design review starts at 10:30.","See the attached notes.",
                "Order number 804607","Total paid $42.90","Expected delivery on Friday",
                "A small red kite sailed over the river.","We took a photo from the bridge.","It was almost dark.",
                "Search in all folders","3 items selected","Last modified on May 6, 2026",
                "Please enter a valid email address.","help@example.com","Try another sign-in method",
                "The next train leaves in 12 minutes.","Change at Central Station.","Keep your ticket until you exit.",
                "There are no pending updates.","Version 4.12.8 (64-bit)","Restart to finish setup.",
                "Turn on live captions","Choose your preferred language.","Show keyboard shortcuts",
                "Line spacing and paragraph styles","Export as a PDF file","Keep original image quality",
                "Did you find what you needed?","Tell us more about your experience.","Send feedback",
                "Save a local copy","This file is available offline.","Last backup at 11:08 PM"
            },
            new[]{
                "本日はご来店いただきありがとうございます。","お会計はこちらです。","袋はご利用ですか？",
                "次は新宿に止まります。","お出口は左側です。","足元にご注意ください。",
                "注文番号は 39821 です。","お届け予定日は金曜日です。","配送状況を確認する",
                "静かな朝の海が好きです。","白い船が遠くに見えます。","今日は写真を撮りましょう。",
                "新しいフォルダーを作成","名前を変更しますか？","元に戻すことができます。",
                "パスワードを忘れた場合","メールアドレスを入力してください。","確認コードを送信",
                "駅の北口で待っています。","電車が少し遅れています。","先に店に入ってください。",
                "明日の天気は晴れです。","午後は風が強くなるでしょう。","洗濯物にご注意ください。",
                "音量を調整する","字幕の表示を切り替える","次の動画を再生する",
                "図書館は月曜日が休館日です。","返却期限は来週です。","予約した本を受け取る",
                "新しい通知があります。","ここを押すと詳細を確認できます。","すべて既読にする",
                "週末は家族と旅行に行きます。","温泉に入るのが楽しみです。","お土産を買って帰ります。"
            }
        };
        static void Independent(LocalReader reader,bool verbose)
        {
            var families=new[]{"Microsoft YaHei UI","DengXian","SimSun","Segoe UI","Arial","Calibri",
                "Yu Gothic UI","Yu Gothic Medium","MS Gothic"};
            int[] sizes={13,14,16,18,21,26,14,18,26,13,21,16};
            for(int lang=0;lang<3;lang++){
                int glyphs=0,errors=0,exact=0;
                var times=new List<double>();
                for(int i=0;i<sizes.Length;i++){
                    int px=sizes[i],gap=(int)Math.Ceiling(px*1.58);
                    int family=lang*3+(i/2+i%2)%3;
                    bool dark=(i%2)!=0;
                    const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
                    using(var font=new Font(families[family],px,GraphicsUnit.Pixel)){
                        int w=0;
                        for(int j=0;j<3;j++)w=Math.Max(w,TextRenderer.MeasureText(captions[lang][i*3+j],font,
                            new Size(4096,200),flags).Width);
                        using(var b=new Bitmap(w+36,gap*3+20,PixelFormat.Format32bppRgb)){
                            using(var g=Graphics.FromImage(b)){
                                g.Clear(dark?Color.FromArgb(38,40,43):Color.FromArgb(249,248,245));
                                for(int j=0;j<3;j++)TextRenderer.DrawText(g,captions[lang][i*3+j],font,new Point(16,9+gap*j),
                                    dark?Color.WhiteSmoke:Color.FromArgb(45,49,53),flags);
                            }
                            var sw=Stopwatch.StartNew();
                            var result=reader.Read(b,CancellationToken.None);
                            times.Add(sw.Elapsed.TotalMilliseconds);
                            string wanted=String.Join("",captions[lang],3*i,3);
                            int d=Distance(wanted,Flat(result.Text));
                            errors+=d;glyphs+=wanted.Length;if(d==0)exact++;
                            if(verbose && d>0)Console.WriteLine("Extra {0} card={1} {2} {3}px errors={4} | {5}",languages[lang],
                                i+1,font.Name,px,d,result.Text.Replace("\r\n"," / "));
                        }
                    }
                }
                times.Sort();
                Console.WriteLine("Independent {0} n=12 exact={1} errors={2}/{3} raw={4:F2}% p50={5:F1}ms",
                    languages[lang],exact,errors,glyphs,100.0*(1-(double)errors/glyphs),(times[5]+times[6])/2);
            }
        }
        [STAThread]static int Main(string[] args)
        {
            Win.Init();
            bool verbose=Array.IndexOf(args,"verbose")>=0;
            var sw=Stopwatch.StartNew();
            int failed=0;
            using(var reader=new LocalReader()){
                Console.WriteLine("Cold recognition graph {0:F1}ms",sw.Elapsed.TotalMilliseconds);
                for(int lang=0;lang<samples.Length;lang++){
                    string expected=String.Join("",samples[lang]),compact=expected.Replace(" ","");
                    var times=new List<double>();int errors=0,dense=0,exact=0;
                    foreach(int px in new[]{12,14,16,19,24})
                    for(int method=0;method<3;method++)
                    foreach(bool dark in new[]{false,true})
                    using(var b=Sample(lang,px,dark,method)){
                        sw.Restart();
                        var page=reader.Read(b,CancellationToken.None);
                        times.Add(sw.Elapsed.TotalMilliseconds);
                        string text=Flat(page.Text);
                        int diff=Distance(expected,text);
                        int stripped=Distance(compact,text.Replace(" ",""));
                        errors+=diff;dense+=stripped;if(text==expected)exact++;
                        if(verbose && diff>0)Console.WriteLine("{0} {1,2}px {2} {3} {4}/{5} {6:f0}ms {7}",
                            languages[lang],px,method,dark?"dark":"light",diff,stripped,times[times.Count-1],page.Text.Replace("\r\n"," / "));
                    }
                    times.Sort();int count=times.Count;
                    double raw=100.0*(1-errors/(double)(expected.Length*count));
                    Console.WriteLine("{0} n={1} exact={2} raw={3:F2}% noSpaces={4:F2}% p50={5:F1}ms p95={6:F1}ms max={7:F1}",
                        languages[lang],count,exact,raw,100.0*(1-dense/(double)(compact.Length*count)),
                        times[count/2],times[(int)Math.Ceiling(count*.95)-1],times[count-1]);
                    using(var app=Process.GetCurrentProcess())Console.WriteLine("reader n={0} private={1:f1}MiB peak={2:f1}MiB",
                        count*(lang+1),app.PrivateMemorySize64/1048576d,app.PeakWorkingSet64/1048576d);
                    if(lang<3 && raw<90)failed++;
                }
                Independent(reader,verbose);
            }
            return failed==0?0:1;
        }
    }
}
