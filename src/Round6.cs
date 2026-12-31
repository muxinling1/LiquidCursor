using System;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

partial class Probe {
    // Each diagnostic uses the same HWND and an unmodified backdrop. No readback.
    bool TestGraph(string label, Input result, params CompositionBrush[] sources) {
        string stage="factory";
        try {
            using(var f=compositor.CreateEffectFactory((IGraphicsEffect)result)) {
                if(f.ExtendedError!=null) throw f.ExtendedError;
                stage="brush";
                using(var b=f.CreateBrush()) {
                    for(int i=0;i<sources.Length;i++) {
                        stage="bind"+i;
                        b.SetSourceParameter("S"+i,sources[i]);
                        if(b.GetSourceParameter("S"+i)!=sources[i]) throw new Exception("binding mismatch");
                    }
                    stage="sync";
                    try {
                        surface.Brush=b;
                        Application.DoEvents();
                        Marshal.ThrowExceptionForHR(DwmFlush());
                    } finally { surface.Brush=glass; }
                }
            }
            Log(label+" OK factory/bind/sync");
            return true;
        } catch(Exception e) {
            Log(label+" FAIL "+stage+" 0x"+e.HResult.ToString("X8")+" "+e.Message.Replace("\r","").Replace("\n"," "));
            return false;
        }
    }
    static Input Step(Input x,bool blur) {
        return blur?(Input)new FilterNode(x):new ProbeEffect(x);
    }
    bool Limits() {
        var bg=new CompositionEffectSourceParameter("S0");
        bool baseline=TestGraph("baseline",new ProbeEffect(bg),glass);
        foreach(bool blur in new[]{false,true}) {
            Input chain=bg;
            for(int n=1;n<=(blur?4:16);n++) {
                chain=Step(chain,blur);
                if(!TestGraph((blur?"serial blur ":"serial invert ")+n,chain,glass)) break;
            }
        }
        using(var second=compositor.CreateBackdropBrush())
        using(var third=compositor.CreateBackdropBrush()) {
            var other=new CompositionBrush[]{glass,second,third};
            for(int config=0;config<3;config++) {
                bool shared=config==0;
                string label=new[]{"shared","separate","serial-before-sum"}[config];
                var sources=shared?new CompositionBrush[]{glass}:other;
                var raw=new Input[]{bg,shared?bg:new CompositionEffectSourceParameter("S1"),
                                      shared?bg:new CompositionEffectSourceParameter("S2")};
                TestGraph(label+" sum",new FilterNode(raw),sources);
                for(int n=0;n<=3;n++) {
                    var terms=(Input[])raw.Clone();
                    for(int j=0;j<3;j++) {
                        int slot=config==2?0:j;
                        terms[slot]=Step(terms[slot],j<n);
                    }
                    TestGraph(label+" blur="+n+" invert="+(3-n),new FilterNode(terms),sources);
                }
            }
        }
        // Exact round-five topology, replacing selected Gaussian nodes with inversion.
        MakeMasks(3,source3,stripe3);
        try {
            var m=new Input[]{new CompositionEffectSourceParameter("S1"),
                new CompositionEffectSourceParameter("S2"),new CompositionEffectSourceParameter("S3")};
            for(int n=0;n<=3;n++) {
                var paths=new Input[3];
                for(int i=0;i<3;i++)
                    paths[i]=new FilterNode(Step(new FilterNode(bg,m[i],1),i<n),m[(i+1)%3],Gain());
                TestGraph("masked10 blur="+n,new FilterNode(paths),glass,stripe3[0],stripe3[1],stripe3[2]);
            }
        } finally {
            for(int k=0;k<3;k++) {
                stripe3[k].Dispose(); source3[k].SourceVisual=null; source3[k].Dispose();
            }
        }
        return baseline;
    }
    const double WeightSigma=2.1;
    const int Radius=7,HalfBand=8;
    static readonly int[] centers={64,160,256};
    static readonly string[] weightModes={"原图","仅模糊","向左加权","向右加权"};
    readonly SpriteVisual[] bands=new SpriteVisual[3];
    readonly CompositionVisualSurface[] tables=new CompositionVisualSurface[12];
    readonly CompositionSurfaceBrush[] factors=new CompositionSurfaceBrush[12];
    readonly CompositionEffectBrush[] weightedBrushes=new CompositionEffectBrush[4];
    readonly string[] failures=new string[4];
    readonly byte[][] values=new byte[8][];
    static readonly Rectangle centerButton=new Rectangle(350,477,130,40);
    static byte Quantize(double v) { return (byte)Math.Round(255*Math.Min(1,Math.Max(0,v))); }
    static double Kernel(int d,double sigma=WeightSigma) {return Math.Exp(-d*d/(2*sigma*sigma));}
    static double Smooth(byte[] data,int x,double sigma=WeightSigma,int radius=Radius) {
        double sum=0,den=0;
        for(int d=-radius;d<=radius;d++) {
            den+=Kernel(d,sigma);
            sum+=Kernel(d,sigma)*data[Math.Max(0,Math.Min(data.Length-1,x+d))];
        }
        return sum/den/255;
    }
    // For leftward feature motion, prefer samples to the right. Only the
    // synthetic mask enters this calculation. No window content is read.
    void BuildTable(int index,int direction,double sigma=WeightSigma,double width=8,int radius=Radius) {
        var m=values[index]=new byte[320];
        var compensation=values[index+1]=new byte[320];
        for(int x=0;x<m.Length;x++) {
            int center=centers[Math.Min(2,Math.Max(0,(x-16)/96))];
            double t=Math.Max(-4,Math.Min(4,direction*(x-center)*8.0/width));
            m[x]=Quantize(Math.Pow(2,(t-4)/2));
        }
        for(int x=0;x<m.Length;x++) compensation[x]=Quantize(1/(16*Smooth(m,x,sigma,radius)));
        for(int j=index;j<=index+1;j++) UploadTable(j,values[j]);
    }
    void UploadTable(int j,byte[] data,byte[] green=null) {
        var layer=compositor.CreateContainerVisual();
        layer.Size=surface.Size;
        for(int start=0;start<320;) {
            int end=start+1;
            byte v=data[start];
            byte g=green==null?v:green[start];
            while(end<320 && data[end]==v && (green==null || green[end]==g)) end++;
            var bar=compositor.CreateSpriteVisual();
            bar.Size=new Vector2(end-start,260);
            bar.Offset=new Vector3(start,0,0);
            bar.Brush=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255,v,g,green==null?v:(byte)0));
            layer.Children.InsertAtTop(bar);
            start=end;
        }
        var src=tables[j]=compositor.CreateVisualSurface();
        src.SourceVisual=layer;
        src.SourceSize=layer.Size;
        var b=factors[j]=compositor.CreateSurfaceBrush(src);
        b.Stretch=CompositionStretch.None;
        b.BitmapInterpolationMode=CompositionBitmapInterpolationMode.NearestNeighbor;
    }
    CompositionEffectBrush BuildWeightedBrush(int i) {
        Input bg=new CompositionEffectSourceParameter("Background");
        if(i>1) bg=new FilterNode(bg,new CompositionEffectSourceParameter("Weight"),1);
        Input effect=new FilterNode(bg,(float)WeightSigma);
        if(i>1) effect=new FilterNode(effect,new CompositionEffectSourceParameter("Gain"),16);
        using(var f=compositor.CreateEffectFactory((IGraphicsEffect)effect)) {
            if(f.ExtendedError!=null) throw f.ExtendedError;
            var b=f.CreateBrush();
            try {
                b.SetSourceParameter("Background",glass);
                if(i>1) {
                    int k=2*(i-2);
                    b.SetSourceParameter("Weight",factors[k]);
                    b.SetSourceParameter("Gain",factors[k+1]);
                }
                Log(weightModes[i]+" factory/bind OK");
                return b;
            } catch {b.Dispose();throw;}
        }
    }
    void InitWeighted(ContainerVisual root) {
        running=false;
        phase=0;
        for(int i=0;i<3;i++) {
            var band=bands[i]=i==0?surface:compositor.CreateSpriteVisual();
            band.Size=surface.Size;
            band.Clip=compositor.CreateInsetClip(centers[i]-HalfBand,44,320-centers[i]-HalfBand,54);
            band.Brush=glass;
            root.Children.InsertAtTop(band);
        }
        // Round 10 still compares against round 9. From 11 on only the second backdrop is needed.
        if(packed) wideBackground=compositor.CreateBackdropBrush();
        if(grayProbe) return;
        BuildTable(0,1);
        BuildTable(2,-1);
        if(packed) { InitPacked(); return; }
        if(sharpen) { InitSharp(); return; }
        for(int i=1;i<4;i++) {
            try {weightedBrushes[i]=BuildWeightedBrush(i);}
            catch(Exception e) { failures[i]="创建失败  0x"+e.HResult.ToString("X8"); Log(e.ToString()); }
        }
    }
    void SetWeight(int selected) {
        mode=selected; error=failures[mode];
        foreach(var band in bands)
            band.Brush=mode==0 || error!=null?(CompositionBrush)glass:weightedBrushes[mode];
        Log("mode="+weightModes[mode]+" phase="+phase);
    }
    void ReleaseWeighted() {
        for(int i=1;i<3;i++) bands[i].Dispose();
        foreach(var brush in weightedBrushes) if(brush!=null) brush.Dispose();
        if(interlace) ReleaseInterlace();
        if(packed) ReleasePacked();
        else if(sharpen) ReleaseSharp();
        if(grayProbe) return;
        for(int i=0;i<(packed?12:sharpen?8:4);i++) {
            factors[i].Dispose();
            tables[i].SourceVisual=null;
            tables[i].Dispose();
        }
    }
    void WeightClick(Point p) {
        if(interlace) { InterlaceClick(p); return; }
        if(channels) { ChannelClick(p); return; }
        for(int i=0;i<4;i++) if(Tab(i).Contains(p)) SetWeight(i);
        if(toggle.Contains(p)) running=!running;
        if(motion.Contains(p)) {running=false; phase=(phase+1)%128;}
        if(centerButton.Contains(p)) {running=false; phase=0;}
        Invalidate();
    }
    static int Drift(int frame) {
        int t=frame%32;
        return t<=8?t:t<=24?16-t:t-32;
    }
    static void Targets(Graphics g,int left,int frame) {
        int y=116;
        g.FillRectangle(Brushes.Black,left,y,320,260);
        for(int i=0;i<3;i++) {
            int x=left+centers[i], dx=Drift(frame);
            g.FillRectangle(i==0?Brushes.DimGray:i==1?Brushes.Gray:Brushes.Silver,x-47,y,94,76);
            g.FillRectangle(Brushes.White,x+dx,y+76,47-dx,43);
            g.FillRectangle(i==0?Brushes.White:i==1?Brushes.Cyan:Brushes.Gold,x+dx,y+122,1,105);
            g.FillRectangle(Brushes.Black,x-46,y+153,92,29);
            LabelAt(g,"Aa 8B 文",x-32+dx,y+155,16,Brushes.White,true);
            g.FillRectangle(Mint,x,y+29,1,11);
            g.FillRectangle(Mint,x,y+232,1,11);
        }
    }
    void PaintWeighted(Graphics g) {
        if(interlace) { PaintInterlace(g); return; }
        if(channels) { PaintChannels(g); return; }
        LabelAt(g,"06    /    边缘加权对照",42,17,24,Brushes.White,true);
        LabelAt(g,"右侧每条绿刻度对应一条 16 像素宽的测试带。先看灰底，再看黑白交界和细线。",43,54,15,Muted);
        LabelAt(g,"A    原图",43,84,16,Mint,true);
        LabelAt(g,"B    "+weightModes[mode]+"    /    三条测试带",411,84,16,Mint,true);
        Targets(g,46,phase); Targets(g,414,phase);
        for(int i=0;i<4;i++) {
            var tab=Tab(i);
            g.FillRectangle(mode==i?Mint:Brushes.White,tab);
            LabelAt(g,weightModes[i],tab.X+44,404,16,Brushes.Black,true);
        }
        LabelAt(g,error??"切换左右加权，比较右侧边界是否随方向移动。细线下端始终保留原位。",43,444,15,error==null?Muted:Brushes.Salmon,true);
        g.FillRectangle(Mint,toggle);g.FillRectangle(Brushes.White,motion);g.FillRectangle(Brushes.White,centerButton);
        LabelAt(g,running?"暂停滚动":"开始滚动",82,486,16,Brushes.Black,true);
        LabelAt(g,"单步前进",234,486,16,Brushes.Black,true);
        LabelAt(g,"回到中心",382,486,16,Brushes.Black,true);
        LabelAt(g,"原图位置    "+Drift(phase)+" px",525,486,15,Muted);
    }
    bool CheckWeighted() {
        bool ok=Limits();
        double worst=0;
        for(int i=0;i<=2;i+=2) {
            foreach(int center in centers) {
                for(int x=center-HalfBand;x<center+HalfBand;x++) {
                    double gray=Smooth(values[i],x)*16*values[i+1][x]/255.0;
                    worst=Math.Max(worst,Math.Abs(1-gray));
                }
            }
            double sum=0,moment=0;
            for(int x=-Radius;x<=Radius;x++) {
                double term=Kernel(x)*values[i][160+x];
                sum+=term; moment+=term*x;
            }
            Log("model only: sampling centroid="+(moment/sum).ToString("F3")+" px");
            if((i==0?1:-1)*moment/sum<0.5) ok=false;
        }
        Log("model only: max flat-field gain error="+worst.ToString("P2"));
        using(var bitmap=new Bitmap(W,H))
        using(var g=Graphics.FromImage(bitmap)) {
            foreach(int t in new[]{0,8,24}) {
                Targets(g,46,t); Targets(g,414,t);
                for(int x=0;x<320;x++) for(int y=116;y<376;y++)
                    if(bitmap.GetPixel(46+x,y)!=bitmap.GetPixel(414+x,y)) throw new Exception("Input mismatch");
            }
        }
        Log("PASS source comparison: 249600 pixel pairs");
        foreach(int i in new[]{0,1,2,3,2,0}) {
            SetWeight(i);
            Application.DoEvents();
            Marshal.ThrowExceptionForHR(DwmFlush());
            if(error!=null) ok=false;
            foreach(var band in bands)
                if(band.Brush!=(i==0?(CompositionBrush)glass:weightedBrushes[i])) ok=false;
        }
        Log("weighted checks="+ok);
        return ok;
    }
}
