using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Rossi
{
    internal sealed partial class DeskWindow
    {
        Button RecorderButton(string path){
            Brush color=SystemParameters.HighContrast?SystemColors.ControlTextBrush:Tone("C7473C","FF998C");
            var glyph=new Grid{Width=18,Height=18};
            glyph.Children.Add(new System.Windows.Shapes.Ellipse{Stroke=color,StrokeThickness=1.5});
            glyph.Children.Add(new System.Windows.Shapes.Ellipse{Fill=color,Width=8,Height=8});
            var button=ActionButton("recorder","洛茜录屏",glyph,()=>{
                if(fixture)return;
                try {
                    using(System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){
                        UseShellExecute=false,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory})){}
                } catch(Exception){Flash("无法打开录屏，请检查洛茜录屏文件是否在同一目录",true);}
            },null,10);
            button.Width=button.Height=32;button.ToolTip="洛茜录屏";
            ToolTipService.SetInitialShowDelay(button,400);
            return button;
        }
    }
}
