using System;
using System.Drawing;
using System.Windows.Forms;

namespace Rossi
{
    internal sealed class ShotStyles
    {
        readonly Color[] colors=new Color[9];
        readonly int[] sizes=new int[9];
        internal void Read(ShotTool tool,float zoom,out Color ink,out int size)
        {
            ink=colors[(int)tool];
            if(ink.IsEmpty)ink=ShotBar.Swatches[tool==ShotTool.Cover?9:0];
            size=sizes[(int)tool];
            if(size==0){
                float normal=tool==ShotTool.Number?24:tool==ShotTool.Label?17:
                    tool==ShotTool.Arrow?2.6f:tool==ShotTool.Pen?2.4f:2;
                size=ShotBar.LimitSize(tool,(int)Math.Round(normal*zoom));
            }
        }
        internal void Remember(ShotTool tool,Color ink,int size)
        {
            colors[(int)tool]=ink;sizes[(int)tool]=size;
        }
    }

    internal sealed partial class ShotEditor
    {
        void ShowStyles()
        {
            Bar.PanelTool=tool;
            Bar.Open(tool==ShotTool.Select?ShotCommand.None:ShotCommand.Color);
        }
        void ChangeColor(Color value)
        {
            if(tool==ShotTool.Select)SetTool(ShotTool.Pen);
            ink=Color.FromArgb(value.R,value.G,value.B);
            SaveStyle();
        }
        void SetSize(int next)
        {
            if(tool==ShotTool.Select)SetTool(ShotTool.Pen);
            if(tool==ShotTool.Cover)return;
            thickness=FitSize(next);
            SaveStyle();
        }
        void SaveStyle()
        {
            if(prefs.LastShotStyles==null)prefs.LastShotStyles=new ShotStyles();
            prefs.LastShotStyles.Remember(tool,ink,thickness);
            RestyleMark();
            if(tool==ShotTool.Number){HideNumberHint();PreviewNumber();}
            if(label!=null)UpdateLabelStyle();
            if(Bar.Menu==ShotCommand.Color && tool==Bar.PanelTool){
                Invalidate(Bar.PopupBox);
                Invalidate(Bar.Buttons[ShotCommand.Color]);
                return;
            }
            ShowStyles();
            Invalidate();
        }
        bool StyleCommand(ShotCommand id)
        {
            if(id==ShotCommand.Color || id==ShotCommand.Round){
                if(Bar.Menu==id){
                    if(id==ShotCommand.Color)Bar.Open(ShotCommand.None);
                    else ShowStyles();
                }else Bar.Open(id);
            }
            else if(id>=ShotCommand.Swatch0 && id<=ShotCommand.Swatch9){
                ChangeColor(ShotBar.Swatches[id-ShotCommand.Swatch0]);return true;
            }
            else if(id==ShotCommand.Smaller || id==ShotCommand.Larger){
                SetSize(thickness+(id==ShotCommand.Smaller?-1:1));return true;
            }
            else if(id==ShotCommand.Measure)Bar.Open(ShotCommand.Measure);
            else if(id>=ShotCommand.Fine && id<=ShotCommand.Bold)SetSize(ShotBar.Choices(tool)[id-ShotCommand.Fine]);
            else if(ShotBar.IsCorner(id)){Document.Radius=ShotBar.Corners[id-ShotCommand.Corner0];ShowStyles();}
            else if(id==ShotCommand.Custom){
                using(var dialog=new ColorDialog{FullOpen=true,Color=ink,AnyColor=true}){
                    if(dialog.ShowDialog(this)==DialogResult.OK)ChangeColor(dialog.Color);
                }
            }
            else if(id==ShotCommand.Picker)picking=true;
            else return false;
            Invalidate();return true;
        }
    }
}
