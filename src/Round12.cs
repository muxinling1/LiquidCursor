using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.UI.Composition;

partial class Probe {
    sealed class TuningCase {
        public readonly string Label;
        public readonly float Sigma;
        public readonly int Weight;
        public readonly int Even,Odd;
        public TuningCase(string label,float sigma,int weight,int even=0,int odd=0) {
            Even=even; Odd=odd;
            Label=label; Sigma=sigma; Weight=weight;
        }
    }
    // Keep weak/255 <= exp(-1/(2*sigma^2)) so the original contribution stays nonnegative.
    static readonly TuningCase[] baselineCases={
        new TuningCase("A · 十一轮强化",.70f,84), new TuningCase("B · 缩窄",.68f,84),
        new TuningCase("C · 调权",.68f,66), new TuningCase("D · 缩窄",.61f,66),
        new TuningCase("E · 调权",.61f,48), new TuningCase("F · 缩窄",.55f,48)
    };
    static readonly TuningCase[] scanCases={
        new TuningCase("A  0.62",.62f,66), new TuningCase("B  0.63",.63f,66),
        new TuningCase("C  0.64",.64f,66), new TuningCase("D  0.65",.65f,66),
        new TuningCase("E  0.66",.66f,66), new TuningCase("F  0.67",.67f,66)
    };
    readonly bool fineScan,compensate;
    // Full-scale adjustment to the unfiltered source, in units of 1/255.
    static readonly TuningCase[] correctionCases={
        new TuningCase("A 基准",.62f,66), new TuningCase("B 单列",.62f,66,20,0),
        new TuningCase("C 双列",.62f,66,20,-1), new TuningCase("D 双列",.62f,66,20,-2),
        new TuningCase("E 微调",.62f,66,19,-2), new TuningCase("F 微调",.62f,66,21,-2)
    };
    readonly TuningCase[] tuningCases;
    readonly SpriteVisual[] panels;
    string TuningTitle { get { return diagnose?"16    /    补偿分步验证":nonlinear?"15    /    分段亮度补偿":compensate?"14    /    奇偶列亮度补偿":fineScan?"13    /    半像素折射精细扫描":"12    /    半像素折射对照"; } }
    static int PanelX(int i) { return 6+52*i; }
    static Rectangle TuningCaseTab(int i) { return new Rectangle(46+87*i,393,81,44); }
    void StartTuningCases() {
        var root=(ContainerVisual)target.Root;
        for(int i=0;i<tuningCases.Length;i++) {
            var t=tuningCases[i];
            if(!compensate && i>0 && (tuningCases[i-1].Weight==t.Weight)==(tuningCases[i-1].Sigma==t.Sigma))
                throw new Exception("Expected exactly one parameter change");
            for(int d=0;d<2;d++) {
                Log("trial "+t.Label+" direction="+d);
                variants[d,i]=diagnose && (i==1 || i==2)?StagePreview(i):CompileInterlace(d,t.Sigma,t.Weight/255f,t.Even,t.Odd,nonlinear?i:0);
            }
            var v=panels[i]=compositor.CreateSpriteVisual();
            v.Size=surface.Size;
            v.Clip=compositor.CreateInsetClip(PanelX(i),44,320-PanelX(i)-48,54);
            root.Children.InsertAtTop(v);
        }
        if(diagnose) InitBeacon(root);
        SetChart(3);
    }
    void ShowOverview(bool visible) {
        error=null;
        for(int i=0;i<panels.Length;i++) {
            panels[i].IsVisible=visible;
            if(!visible) continue;
            var b=variants[direction,i];
            if(b==null) error="部分效果未加载，标记 × 的列显示原图。";
            panels[i].Brush=(CompositionBrush)b??glass;
        }
        if(visible) foreach(var b in bands) b.IsVisible=false;
    }
    void PaintTuningCaseTabs(Graphics g) {
        for(int i=0;i<tuningCases.Length;i++) {
            var r=TuningCaseTab(i);
            g.FillRectangle(chart!=3 && mode==i?Mint:Brushes.White,r);
            LabelAt(g,(fineScan || compensate)?tuningCases[i].Label:tuningCases[i].Label.Substring(0,1)+" "+(i==0?"基准":i%2==1?"缩窄":"调权"),r.X+10,404,15,Brushes.Black,true);
        }
        var next=Tab(3);
        g.FillRectangle(Muted,next);
        LabelAt(g,"下一图 · "+(chart==2?"总览":pages[(chart+1)%4]),next.X+26,404,16,Brushes.Black,true);
    }
    void MiniCharts(Graphics g,int left) {
        g.FillRectangle(Brushes.Black,left,116,320,260);
        using(var ink=new SolidBrush(Color.Black)) for(int i=0;i<tuningCases.Length;i++) {
            int x=left+PanelX(i);
            LabelAt(g,left==414 && variants[direction,i]==null?"×":tuningCases[i].Label.Substring(0,1),x+15,126,17,Mint,true);
            for(int v=0;v<256;v++) {
                ink.Color=Color.FromArgb(v,v,v);
                g.FillRectangle(ink,x+12*(v/64),164+v%64,12,1);
            }
            ink.Color=Color.FromArgb(96,96,96);
            g.FillRectangle(ink,x,232,48,18);
            foreach(int dx in new[]{12,33}) {
                g.FillRectangle(Brushes.White,x+dx,255,1,24);
                g.FillRectangle(Mint,x+dx,326,1,6);
            }
            for(int j=0;j<48;j+=4) g.FillRectangle(Brushes.White,x+j,285,2,28);
            LabelAt(g,diagnose?diagnosticNotes[i]:nonlinear?curveNotes[i]:compensate?"偶"+tuningCases[i].Even.ToString("+0;-0;0"):tuningCases[i].Sigma.ToString("F2"),x+5,334,13,Muted);
            LabelAt(g,diagnose?(i==1 || i==2?"中间":"折射"):nonlinear?"0.62":compensate?"奇"+tuningCases[i].Odd.ToString("+0;-0;0"):""+tuningCases[i].Weight,x+(compensate?5:11),351,13,Muted);
        }
    }
    void PaintOverview(Graphics g) {
        LabelAt(g,TuningTitle,42,17,24,Brushes.White,true);
        LabelAt(g,diagnose?"B 显示偶列扣减量，C 显示相减结果。两列为中间图。比较 A、D、E、F 的灰底和细线。":nonlinear?"从上到下为灰阶、96 灰、两条细线和条纹。先比较 A 和 B，再检查 C 到 F 的竖纹。":compensate?"从上到下为灰阶、96 灰、细线和条纹。底部为偶数列和奇数列的补偿量（满值 255）。":"从上到下依次为灰阶、96 灰、两条细线和 2 像素条纹。底部数字为采样范围和权重值。",43,54,15,Muted);
        LabelAt(g,"原图    /    六列图案相同",43,84,16,Mint,true);
        LabelAt(g,"六档对照    /    "+(direction==0?"向左":"向右"),411,84,16,Mint,true);
        MiniCharts(g,46); MiniCharts(g,414);
        PaintTuningCaseTabs(g);
        LabelAt(g,error??(diagnose?"右上短线由合成层绘制。A 为十四轮基准，D 复现过亮，E 和 F 测试两种修正。":nonlinear?"A 为上轮 D 档，B 只增加一层。C 到 F 逐步放宽灰度过渡。":compensate?"A 为 0.62 原档。先看灰底竖纹，再看细线和条纹。点字母查看单档大图。":fineScan?"固定权重 66，采样范围每档增加 0.01。点 A 到 F 查看对应档位的灰阶大图。":"A 为十一轮强化。点字母查看单档灰阶，或用下方按钮查看当前档的其他图案。"),43,444,15,error==null?Muted:Brushes.Salmon,true);
        foreach(var r in new[]{toggle,motion,centerButton,reverse}) g.FillRectangle(Brushes.White,r);
        LabelAt(g,"灰阶测试",82,486,16,Brushes.Black,true);
        LabelAt(g,"四线测试",234,486,16,Brushes.Black,true);
        LabelAt(g,"条纹测试",382,486,16,Brushes.Black,true);
        LabelAt(g,"切换方向",522,486,16,Brushes.Black,true);
        LabelAt(g,diagnose && !rebound?"加载中":diagnose?"重绑完成":"当前档 "+tuningCases[mode].Label[0],635,487,15,Muted);
    }
    void CheckOverview() {
        if(diagnose) CheckDiagnostic();
        else if(nonlinear) CheckCurves();
        else if(compensate) CheckCorrections();
        if(fineScan) {
            if(tuningCases.Length!=6) throw new Exception("Expected six cases");
            for(int i=0;i<6;i++) {
                var t=tuningCases[i];
                if(t.Weight!=66 || t.Sigma!=(62+i)/100f || t.Label!=(char)(65+i)+"  0."+(62+i))
                    throw new Exception("Scan parameter or caption mismatch");
            }
            Log("PASS A-F sigma 0.62 to 0.67 step 0.01, weight 66/255");
        }
        using(var bmp=new Bitmap(W,H))
        using(var g=Graphics.FromImage(bmp)) {
            for(int d=0;d<2;d++) {
                direction=d; SetChart(3); PaintOverview(g);
                Application.DoEvents();
                Marshal.ThrowExceptionForHR(DwmFlush());
                foreach(var b in bands) if(b.IsVisible) throw new Exception("Extra visible band");
                for(int i=0;i<panels.Length;i++) {
                    var p=panels[i]; var clip=(InsetClip)p.Clip;
                    int x=PanelX(i);
                    if(error!=null || !p.IsVisible || p.Brush!=variants[d,i] ||
                        clip.LeftInset!=x || clip.RightInset!=320-x-48)
                        throw new Exception("Overview binding mismatch");
                    for(int y=160;y<322;y++) for(int u=0;u<48;u++) {
                        int v=y>=164 && y<228?64*(u/12)+y-164:
                            y>=232 && y<250?96:y>=255 && y<279 && (u==12 || u==33)?255:
                            y>=285 && y<313 && u%4<2?255:0;
                        var expected=Color.FromArgb(v,v,v);
                        foreach(int left in new[]{46,414})
                            if(bmp.GetPixel(left+x+u,y).ToArgb()!=expected.ToArgb())
                                throw new Exception("Overview target mismatch");
                    }
                }
            }
        }
        SetChart(0);
        foreach(var panel in panels) if(panel.IsVisible) throw new Exception("Panel still visible");
        Log("PASS overview: six simultaneous brushes, both directions, all reference samples");
    }
}
