using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.UI.Composition;

partial class Probe {
    readonly CompositionEffectBrush[,] variants;
    static readonly string[] presets={"十轮基准","温和调整","强化调整"};
    static readonly string[] pages={"灰阶","四线","条纹"};
    int chart;
    void StartStripes() {
        if(tuning) { StartTuningCases(); return; }
        for(int d=0;d<2;d++) {
            variants[d,0]=CompileInterlace(d);
            variants[d,1]=CompileInterlace(d,.65f,74f/255);
            variants[d,2]=CompileInterlace(d,.70f,84f/255);
        }
        SetChart(0);
    }
    void SetChart(int index) {
        chart=index;
        fourLines=chart!=2; // Reuse the broad clip for both gray and line targets.
        running=false; phase=0;
        if(tuning) ShowOverview(index==3);
        if(index!=3) SelectInterlace(mode);
    }
    void StripeClick(Point p) {
        if(tuning) {
            for(int i=0;i<tuningCases.Length;i++) if(TuningCaseTab(i).Contains(p)) {
                mode=i;
                if(chart==3) SetChart(0); else SelectInterlace(mode);
            }
        } else for(int i=0;i<3;i++) if(Tab(i).Contains(p)) SelectInterlace(i);
        if(Tab(3).Contains(p)) SetChart((chart+1)%(tuning?4:3));
        else if(reverse.Contains(p)) { direction=1-direction; if(chart==3) ShowOverview(true); else SelectInterlace(mode); }
        else if(chart==3) {
            if(toggle.Contains(p)) SetChart(0);
            if(motion.Contains(p)) SetChart(1);
            if(centerButton.Contains(p)) SetChart(2);
        } else if(chart==0) {
            if(tuning && centerButton.Contains(p)) SetChart(3);
            if(toggle.Contains(p)) SetChart(1);
            if(motion.Contains(p)) SetChart(2);
        } else {
            if(toggle.Contains(p)) running=!running;
            if(motion.Contains(p)) { running=false; phase=(phase+1)%128; }
            if(centerButton.Contains(p)) { running=false; phase=0; }
        }
        Log("chart="+chart+" preset="+mode+" direction="+direction+" phase="+phase);
        Invalidate();
    }
    void GrayChart(Graphics g,int left) {
        g.FillRectangle(Brushes.Black,left,116,320,260);
        using(var ink=new SolidBrush(Color.Black)) {
            for(int i=0;i<4;i++) {
                int x=left+i*80,v=48*(i+1);
                ink.Color=Color.FromArgb(v,v,v);
                g.FillRectangle(ink,x,116,80,78);
                LabelAt(g,""+v,x+24,125,14,v<128?Brushes.White:Brushes.Black,true);
                for(int row=0;row<64;row++) {
                    int level=i*64+row;
                    ink.Color=Color.FromArgb(level,level,level);
                    if(nonlinear) g.FillRectangle(ink,x+4+18*(row%4),194+8*(row/4),18,8);
                    else g.FillRectangle(ink,x,194+row*2,80,2);
                }
                LabelAt(g,(64*i)+"–"+(64*i+63),x+9,337,13,Muted);
            }
        }
    }
    void PaintStripes(Graphics g) {
        if(tuning && chart==3) { PaintOverview(g); return; }
        LabelAt(g,tuning?TuningTitle:"11    /    灰阶与清晰度",42,17,24,Brushes.White,true);
        string[] tips={"比较右侧灰块的上下两半，重点看 96 灰。下方每列从上到下逐渐变亮。",
            "对照四条线的下端，检查中段偏移、亮度和重影。","对照绿刻度下的黑白边缘、细线、小字和 1、2、4 像素条纹。"};
        LabelAt(g,nonlinear && chart==0?"下方 256 个灰块用于复核竖纹。每组从左到右、从上到下逐级变亮。":tips[chart],43,54,15,Muted);
        LabelAt(g,(tuning?"原图   /   ":"A    原图   /   ")+pages[chart],43,84,16,Mint,true);
        LabelAt(g,(tuning?"":"B    ")+(error==null?(tuning?tuningCases[mode].Label:presets[mode])+(direction==0?"    /    向左":"    /    向右"):"原图"),411,84,16,Mint,true);
        foreach(int x in new[]{46,414}) {
            if(chart==0) GrayChart(g,x);
            else if(chart==1) FourLines(g,x);
            else ChannelTargets(g,x,phase);
        }
        if(tuning) PaintTuningCaseTabs(g);
        else for(int i=0;i<4;i++) {
            var r=Tab(i);
            g.FillRectangle(i==mode?Mint:i==3?Muted:Brushes.White,r);
            LabelAt(g,i==3?"下一图 · "+pages[(chart+1)%3]:presets[i],r.X+(i==3?27:48),404,16,Brushes.Black,true);
        }
        LabelAt(g,error??(diagnose && (mode==1 || mode==2)?"中间计算图，刻意保留隔列差异，不用于判断最终折射。":compensate?"采样范围 0.62，权重 66。切档保留位置，换图暂停并居中。":fineScan?"固定权重 66，采样范围每档增加 0.01。切档保留位置，换图暂停并居中。":tuning?"相邻档只改变一个参数。切档保留位置，换图暂停并居中。":chart==0?"切换前三档，观察竖纹、色带和整体明暗。再用四线和条纹图检查清晰度。":
            "保持位置不变切换前三档，再单步观察。切换图案会暂停并回到中心。"),43,444,15,error==null?Muted:Brushes.Salmon,true);
        g.FillRectangle(Mint,toggle);
        g.FillRectangle(Brushes.White,motion);
        g.FillRectangle(Brushes.White,reverse);
        LabelAt(g,chart==0?"四线测试":running?"暂停滚动":"开始滚动",82,486,16,Brushes.Black,true);
        LabelAt(g,chart==0?"条纹测试":"单步前进",234,486,16,Brushes.Black,true);
        if(chart!=0 || tuning) {
            g.FillRectangle(Brushes.White,centerButton);
            LabelAt(g,chart==0?"六档总览":"回到中心",382,486,16,Brushes.Black,true);
        }
        LabelAt(g,"切换方向",522,486,16,Brushes.Black,true);
        LabelAt(g,chart==0?"256 级灰阶":"位置 "+Drift(phase)+" px",635,487,15,Muted);
    }
    bool CheckStripes() {
        int count=variants.GetLength(1);
        if(tuning) CheckOverview();
        using(var bitmap=new Bitmap(W,H))
        using(var g=Graphics.FromImage(bitmap)) {
            for(int i=0;i<3;i++) {
                SetChart(i);
                PaintStripes(g);
                for(int y=116;y<376;y++) for(int x=0;x<320;x++)
                    if(bitmap.GetPixel(46+x,y)!=bitmap.GetPixel(414+x,y))
                        throw new Exception("Reference mismatch");
                if(i==0) for(int v=0;v<256;v++) {
                    int x=414+80*(v/64)+(nonlinear?13+18*(v%4):40);
                    int y0=194+(nonlinear?3+8*((v%64)/4):2*(v%64));
                    for(int k=0;k<2;k++)
                        if(bitmap.GetPixel(x,y0+k).ToArgb()!=Color.FromArgb(v,v,v).ToArgb())
                            throw new Exception("Gray level mismatch "+v);
                }
                for(int d=0;d<2;d++) for(int m=0;m<count;m++) {
                    direction=d; SelectInterlace(m);
                    if(error!=null) return false;
                    Application.DoEvents();
                    Marshal.ThrowExceptionForHR(DwmFlush());
                    for(int k=0;k<3;k++) {
                        var b=bands[k]; var clip=(InsetClip)b.Clip;
                        if(b.Brush!=variants[d,m] || b.IsVisible!=(i==2 || k==0) ||
                            clip.LeftInset!=(i==2?centers[k]-HalfBand:8) ||
                            clip.RightInset!=(i==2?320-centers[k]-HalfBand:8))
                            throw new Exception("Brush or clip mismatch");
                    }
                }
                Log("PASS "+pages[i]+" reference and "+(2*count)+" binding/sync states");
            }
        }
        Log("PASS 256 gray levels, 249600 reference pairs, "+(6*count)+" individual states; no framebuffer readback");
        return true;
    }
}
