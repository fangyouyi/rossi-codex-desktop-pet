using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

static partial class Bake
{
    static Point[] PathOf(params int[] points){
        var p=new Point[points.Length/2];
        for(int i=0;i<p.Length;i++)p[i]=new Point(points[i*2],points[i*2+1]);
        return p;
    }
    // All points refer to the native PNG. Assets are cut at build time.
    // The renderer receives individual rigid pieces and never loads the original plate.
    static void Cut(Bitmap src,string id,int x,int y,int width,int height,Point[] keep,params Point[][] hide){
        using(var area=new Bitmap(width,height,PixelFormat.Format32bppArgb))
        using(var piece=src.Clone(new Rectangle(x,y,width,height),PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(area)){
                g.Clear(Color.Transparent);
                g.CompositingMode=CompositingMode.SourceCopy;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TranslateTransform(-x,-y);
                if(keep!=null)g.FillPolygon(Brushes.White,keep,FillMode.Winding);else g.Clear(Color.White);
                foreach(var poly in hide)g.FillPolygon(Brushes.Transparent,poly,FillMode.Winding);
            }
            var r=new Rectangle(0,0,width,height);
            var a=area.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            var b=piece.LockBits(r,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
            int count=width*height;
            int[] mask=new int[count],v=new int[count];
            Marshal.Copy(a.Scan0,mask,0,count);Marshal.Copy(b.Scan0,v,0,count);
            for(int j=0;j<count;j++){
                uint color=(uint)v[j],alpha=(color>>24)*((uint)mask[j]>>24)/255;
                v[j]=alpha<15?0:unchecked((int)((alpha<<24)|(color&0xffffff)));
            }
            // Drop disconnected native edge specks, leaving genuine gaps alone.
            bool[] seen=new bool[count];int[] q=new int[count];
            for(int p=0;p<count;p++){
                if(v[p]==0||seen[p])continue;
                int len=1;q[0]=p;seen[p]=true;
                for(int k=0;k<len;k++)for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
                    int pos=q[k]+dy*width+dx;
                    if(pos<0||pos>=count||seen[pos]||v[pos]==0)continue;
                    seen[pos]=true;q[len++]=pos;
                }
                if(len<65)for(int n=0;n<len;n++)v[q[n]]=0;
            }
            Marshal.Copy(v,0,b.Scan0,count);area.UnlockBits(a);piece.UnlockBits(b);
            Add(piece,id,2,2,width-4,height-4,1);
        }
    }
    // Camera-left cord stays on the same side of the hood during a turn.
    // The upper right fabric of the native cowl folds around the opposite
    // temple. Assemble these overlapping rigid cutouts once, during packing.
    static void Place(Graphics g,Bitmap cloth,Point[] piece,float x,float y,float px,float py,float scale,float angle,bool back){
        var st=g.Save();
        g.TranslateTransform(x,y);g.RotateTransform(angle);g.ScaleTransform(back?-scale:scale,scale);g.TranslateTransform(-px,-py);
        using(var path=new GraphicsPath()){
            path.AddPolygon(piece);
            g.SetClip(path,CombineMode.Intersect);
            g.DrawImage(cloth,new Rectangle(0,0,cloth.Width,cloth.Height),0,0,cloth.Width,cloth.Height,GraphicsUnit.Pixel);
        }
        g.Restore(st);
    }
    static void AltHood(Bitmap source,Point[] head){
        using(var plate=source.Clone(new Rectangle(0,0,source.Width,source.Height),PixelFormat.Format32bppArgb)){
          using(var g=Graphics.FromImage(plate)){
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.Half;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            var opening=PathOf(198,495,198,403,302,403,309,379,338,372,355,377,378,373,405,359,452,330,519,303,541,280,564,273,582,282,589,299,582,321,557,343,522,379,484,414,452,443,446,501,420,505,383,497,377,517,340,513,330,516,312,535,274,523,261,500);
            using(var aperture=new GraphicsPath()){
                aperture.AddPolygon(opening);g.SetClip(aperture);
                using(var interior=new GraphicsPath()){
                    interior.AddPolygon(PathOf(282,535,271,503,333,384,393,330,575,237,681,360,493,556));
                    g.SetClip(interior,CombineMode.Intersect);
                    Place(g,source,PathOf(578,352,650,333,670,341,655,399,612,396,566,420),441,401,622,360,5.32f,-4,false);
                }
                g.ResetClip();g.SetClip(aperture);
                using(var cut=new GraphicsPath()){
                    cut.AddPolygon(PathOf(190,389,315,400,333,417,293,486,275,505,190,511));
                    g.SetClip(cut,CombineMode.Intersect);
                    g.CompositingMode=CompositingMode.SourceCopy;g.FillPath(Brushes.Transparent,cut);g.CompositingMode=CompositingMode.SourceOver;
                }
                g.ResetClip();g.SetClip(aperture);
                Place(g,source,PathOf(652,214,966,192,967,520,897,500,881,445,861,442,828,404,803,369,729,318),306.5f,417,891,403,1.05f,2.4f,true);
                g.ResetClip();
                Place(g,source,PathOf(294,313,332,309,353,309,355,338,343,356,309,379,290,372),302,374,301,324,1.085f,-3.5f,false);
                Place(g,source,PathOf(332,340,351,340,350,352,332,365),357,377,341,351,1.275f,0,false);
                Place(g,source,PathOf(374,376,387,365,394,359,407,347,419,335,436,323,451,313,460,319,440,336,415,363,378,389),305,440,375,376,1,-4,false);
            }
            Point[] cord=PathOf(277,478,276,450,283,425,298,405,320,390,344,383,354,386,362,401,377,395,391,393,398,396,404,404,415,394,428,385,435,385,444,394,455,390,471,378,478,376,489,362,497,358,507,345,514,339,520,328,530,320,535,310,541,303,544,292,551,284,562,280,574,283,581,289,586,299,583,312,572,319,558,321,552,331,544,337,538,349,527,359,519,371,511,378,505,391,491,399,479,411,469,414,460,423,453,426,452,431,444,438,437,454,437,475,441,494,418,482,406,470,398,454,388,459,379,473,375,488,375,510,358,500,348,489,341,474,340,451,326,458,316,472,309,489,308,510,310,525,297,516,285,500);
            Place(g,source,cord,806,397,438,417,.795f,-4,true);
          }
          Cut(plate,"lapHeadLeft",200,0,768,978,head);
        }
    }
    static void Lap(){
      using(var b=new Bitmap("Art/Lap/source.png")){
        if(b.Width!=1174||b.Height!=1339)throw new Exception("Unexpected lap sheet dimensions.");
        var head=PathOf(205,0,962,0,962,875,830,875,806,898,781,899,774,886,748,884,770,914,756,960,732,965,730,950,716,964,697,966,700,958,680,963,665,947,666,940,673,924,676,898,668,871,657,866,650,853,644,836,647,818,623,814,596,810,571,804,567,812,571,822,585,825,584,838,576,854,563,862,578,898,598,905,589,919,568,922,581,932,592,935,576,945,566,947,572,954,546,957,519,948,502,934,493,916,492,937,478,925,476,907,469,911,461,896,470,873,490,857,502,854,491,852,471,854,439,867,414,860,205,845);
        Cut(b,"lapHead",200,0,768,978,head);
        AltHood(b,head);
        var body=PathOf(100,881,375,878,409,869,426,889,453,862,480,854,505,851,524,859,540,873,574,823,576,802,608,808,655,816,650,838,663,861,688,890,673,935,681,953,715,968,742,973,769,881,943,881,955,1340,100,1340);
        // Keep the fabric edge on the dress. The tail runs under it.
        var tail=PathOf(211,1114,278,1113,291,1073,319,1045,350,1031,383,1030,400,1043,444,1046,449,1052,433,1077,424,1095,461,1127,506,1140,510,1293,211,1293);
        Cut(b,"lapTail",210,1025,306,262,tail);
        var slip=PathOf(211,1114,274,1113,291,1073,319,1045,350,1031,383,1030,398,1043,442,1046,440,1052,427,1061,412,1068,404,1087,416,1100,425,1108,419,1115,435,1129,452,1138,473,1146,500,1150,510,1150,510,1293,211,1293);
        var calf=PathOf(587,1150,635,1137,649,1121,658,1108,670,1092,695,1081,713,1082,725,1090,723,1110,717,1119,717,1124,729,1207,694,1306,586,1306);
        var shin=PathOf(709,1083,745,1070,765,1073,777,1082,791,1104,801,1100,909,1318,902,1330,781,1330,722,1126,712,1120);
        // A slightly shorter silhouette is registered under the scalloped
        // cuffs. The shoes and trim keep their native outlines when swinging.
        var nearCuff=PathOf(589,1123,638,1133,700,1167,712,1234,677,1309,589,1310);
        var farCuff=PathOf(746,1190,840,1149,902,1326,822,1326);
        Cut(b,"lapNearLeg",580,1074,153,238,calf,nearCuff);
        Cut(b,"lapFarLeg",702,1062,212,271,shin,farCuff);
        Cut(b,"lapNearBoot",580,1120,131,191,PathOf(583,1131,638,1143,707,1177,704,1230,678,1308,580,1309));
        Cut(b,"lapFarBoot",742,1151,172,182,PathOf(750,1212,808,1183,825,1179,832,1178,843,1175,909,1318,902,1330,778,1330));
        var lower=PathOf(570,1150,636,1144,648,1126,666,1115,675,1100,721,1095,725,1085,749,1080,762,1084,779,1094,785,1097,787,1100,803,1100,915,1316,913,1338,580,1338);
        // Separate wrist, palm and first two fingertips. All three joints
        // retain a little overlapping ink at the edges of the black gloves.
        Cut(b,"lapNearArm",492,960,124,77,PathOf(498,971,544,969,546,976,568,984,602,995,615,1001,609,1011,606,1029,599,1032,568,1025,539,1020,517,1012,508,1008,502,997));
        Cut(b,"lapNearHand",575,987,108,58,PathOf(582,1028,582,1016,585,1005,594,996,599,994,625,1001,642,999,650,1004,652,1015,639,1024,632,1034,627,1037,613,1035,598,1032));
        Cut(b,"lapNearTip",627,997,58,47,PathOf(642,1014,655,1005,664,1004,670,1009,676,1017,678,1028,675,1034,667,1037,658,1039,651,1040,638,1036,634,1026));
        Cut(b,"lapFarArm",650,948,59,74,PathOf(665,958,679,962,690,967,705,976,705,994,701,1015,692,1011,681,1009,674,1007,670,995,662,988));
        Cut(b,"lapFarHand",683,970,69,56,PathOf(689,1009,688,995,693,985,704,976,722,978,735,981,747,987,739,1008,726,1016,715,1021,705,1019));
        // The back of the keyboard hides the second cuff on the original
        // cel. Register a copy of the visible wristband to the far wrist.
        Cut(b,"lapCuff",579,984,38,58,PathOf(582,1026,583,1011,587,1002,
            592,995,602,996,613,1001,607,1008,603,1017,604,1033,596,1034,582,1029));
        Cut(b,"lapFarTip",697,982,54,45,PathOf(712,993,724,989,736,987,744,990,735,1010,731,1019,725,1022,709,1019,705,1015,704,1003));
        var handA=PathOf(500,980,546,975,552,979,602,995,623,1001,642,999,659,1001,669,1005,678,1022,677,1031,672,1037,655,1040,630,1036,610,1036,583,1029,544,1021,513,1013,501,1003);
        var handB=PathOf(668,970,678,961,714,972,743,976,743,986,729,1022,712,1022,691,1014,665,1006,663,985);
        // The visible keyboard and lid stay fixed on her lap even while typing.
        Cut(b,"lapScreen",711,891,225,173,PathOf(718,1047,740,993,775,909,932,889,933,1032,839,1050,733,1054,720,1050));
        Cut(b,"lapBelt",553,948,54,31,PathOf(553,951,609,951,609,975,586,978,553,975));
        Cut(b,"lapSkirt",546,1035,43,29,null);
        Cut(b,"lapSkin",511,961,31,30,null);
        Cut(b,"lapKeyboard",675,1018,46,25,PathOf(678,1025,709,1021,719,1021,718,1031,676,1037));
        Cut(b,"lapBase",100,795,858,543,body,head,slip,lower,handA,handB);
      }
      using(var b=new Bitmap("Art/Work-Kit/source.png")){
        Cut(b,"lapSleeve",145,74,122,106,PathOf(147,127,156,117,171,102,183,90,195,84,206,82,222,83,238,89,254,97,253,105,248,128,242,151,237,166,234,171,228,170,216,163,200,153,184,144,168,138,153,132));
        Cut(b,"lapShoulder",145,17,275,158,PathOf(150,23,406,23,415,178,150,178));
      }
    }
}
