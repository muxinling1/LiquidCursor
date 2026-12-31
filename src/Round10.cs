using System;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.UI.Composition;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

partial class Probe {

    CompositionVisualSurface tagSurface;
    CompositionSurfaceBrush tagBrush;
    CompositionBackdropBrush direct;
    readonly CompositionEffectBrush[] offsets=new CompositionEffectBrush[2];
    // For each destination, retain the branch containing its upstream neighbour.
    // Normalise its gain to give that neighbour half the total weight, then
    // restore the remaining flat-field brightness from the unfiltered input.
    sealed class Coefficients {
        public readonly float[][] mask={new float[4],new float[4]};
        public readonly float[][] output={new float[4],new float[4]};
        public readonly float[] original=new float[4];
        public readonly float[] scale=new float[2];
        readonly float sigma;
        public Coefficients(int sign,float sigma,float weak) {
            this.sigma=sigma;
            double sum=0;
            for(int d=-2;d<=2;d++) sum+=Kernel(d,sigma);
            for(int p=0;p<4;p++) {
                int q=(sign*p+4)%4;
                mask[q/2][p]=q%2==0?1:weak;
            }
            for(int p=0;p<4;p++) {
                int source=(p-sign+4)%4;
                int j=mask[0][source]>0?0:1;
                double gain=.5*sum/(Kernel(1,sigma)*mask[j][source]);
                double dc=0;
                for(int d=-2;d<=2;d++) dc+=Kernel(d,sigma)*mask[j][(p+d+4)%4]/sum;
                original[p]=(float)(1-gain*dc);
                if(original[p]<0 || original[p]>1) throw new Exception("Invalid compensation");
                output[j][p]=(float)gain;
                scale[j]=Math.Max(scale[j],(float)gain);
            }
            for(int j=0;j<2;j++) for(int p=0;p<4;p++) output[j][p]/=scale[j];
        }
        public double Sample(int x,int delta) {
            int p=(x+8)%4;
            double y=delta==0?original[p]:0;
            double z=1+2*(Kernel(1,sigma)+Kernel(2,sigma));
            for(int j=0;j<2;j++)
                y+=output[j][p]*scale[j]*Kernel(delta,sigma)*mask[j][(p+delta+4)%4]/z;
            return y;
        }
        public void Correct(int even,int odd) {
            for(int p=0;p<4;p++) {
                float delta=((p&1)==0?even:odd)/255f;
                original[p]+=delta;
                if(original[p]<0 || original[p]>1)
                    throw new Exception("Correction out of range");
            }
        }
        public void Verify(int sign) {
            for(int p=0;p<4;p++) {
                double sum=0,center=0,peak=0,mass=0,moment=0,tail=0;
                for(int d=-2;d<=2;d++) {
                    double term=Sample(p,d);
                    sum+=term; center-=term*d;
                    // A line at p contributes to output p-d. Check its centroid separately.
                    double line=Sample(p-d,d);
                    peak=Math.Max(peak,line);
                    mass+=line; moment-=line*d;
                    if(Math.Abs(d)==2) tail=Math.Max(tail,line);
                }
                if(Math.Abs(mass-1)>.00001 || Math.Abs(moment/mass-sign*.5)>.0001 ||
                   Math.Abs(sum-1)>.00001 || Math.Abs(Sample(p,-sign)-.5)>.00001 ||
                   Math.Abs(center-sign*.5)>.005) throw new Exception("Kernel mismatch");
                Log("model sign="+sign+" phase="+p+" flat="+sum.ToString("F5")+
                    " shift="+center.ToString("F4")+" line peak="+(peak*255).ToString("F2")+
                    " line shift="+(moment/mass).ToString("F4")+" tail="+(255*tail).ToString("F2"));
            }
        }
    }
    void InitTag() {
        var layer=compositor.CreateContainerVisual();
        layer.Size=surface.Size;
        var colors=new CompositionColorBrush[4];
        for(int i=0;i<4;i++) colors[i]=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(
            255,(byte)(i==0?255:0),(byte)(i==1?255:0),(byte)(i==2?255:0)));
        for(int x=0;x<320;x++) {
            var bar=compositor.CreateSpriteVisual();
            bar.Size=new Vector2(1,260); bar.Offset=new Vector3(x,0,0);
            bar.Brush=colors[x%4]; layer.Children.InsertAtTop(bar);
        }
        tagSurface=compositor.CreateVisualSurface();
        tagSurface.SourceVisual=layer; tagSurface.SourceSize=layer.Size;
        tagBrush=compositor.CreateSurfaceBrush(tagSurface);
        tagBrush.Stretch=CompositionStretch.None;
        tagBrush.BitmapInterpolationMode=CompositionBitmapInterpolationMode.NearestNeighbor;
        direct=compositor.CreateBackdropBrush();
    }
    CompositionEffectBrush CompileInterlace(int dir,float sigma=.55f,float weak=46f/255,int even=0,int odd=0,int curve=0) {
        int sign=dir==0?-1:1;
        var c=new Coefficients(sign,sigma,weak);
        Log("sigma="+sigma+" weak="+weak+" gain="+c.scale[0]);
        c.Verify(sign); // Unit-gain checks apply to the uncalibrated kernel.
        if(even!=0 || odd!=0) c.Correct(even,odd);
        var tags=new CompositionEffectSourceParameter("Tags");
        Input[] part=new Input[2];
        for(int j=0;j<2;j++) {
            var selected=new FilterNode(new CompositionEffectSourceParameter("Background"+j),new ChannelEffect(tags,c.mask[j]),1);
            part[j]=new FilterNode(new FilterNode(selected,sigma),new ChannelEffect(tags,c.output[j]),c.scale[j]);
        }
        var src=new CompositionEffectSourceParameter("Original");
        if(curve>=2) c.original[0]=c.original[2]=1; // Inner brush already compensates even columns.
        var restore=new FilterNode(src,new ChannelEffect(tags,c.original),1);
        var graph=new FilterNode(new Input[]{part[0],part[1],restore});
        string stage="factory";
        CompositionEffectBrush b=null;
        try {
            using(var f=compositor.CreateEffectFactory(graph)) {
                if(f.ExtendedError!=null) throw f.ExtendedError;
                stage="brush"; b=f.CreateBrush();
                string[] keys={"Tags","Background0","Background1","Original"};
                CompositionBrush[] sources={tagBrush,glass,wideBackground,curve>0?MakeStair(curve):direct};
                for(int j=0;j<4;j++) {
                    stage=keys[j];
                    b.SetSourceParameter(keys[j],sources[j]);
                    if(b.GetSourceParameter(keys[j])!=sources[j]) throw new Exception("Source mismatch");
                }
                Log("interlace sign="+sign+" factory + four bindings OK");
                return b;
            }
        } catch(Exception e) {
            if(b!=null) b.Dispose();
            Log("FAIL sign="+sign+" "+stage+" "+e);
            return null;
        }
    }
    void StartInterlace() {
        InitTag();
        if(grayProbe) { StartStripes(); return; }
        for(int d=0;d<2;d++) {
            offsets[d]=CompileInterlace(d);
            packedBrushes[d,4]=CompilePacked(d,4);
        }
        SelectInterlace(2);
    }
    void ReleaseInterlace() {
        if(tuning) foreach(var panel in panels) if(panel!=null) panel.Dispose();
        foreach(var b in variants) if(b!=null)b.Dispose();
        foreach(var inner in nested) inner.Dispose();
        foreach(var b in offsets) if(b!=null)b.Dispose();
        if(direct!=null) direct.Dispose();
        if(tagBrush!=null) tagBrush.Dispose();
        if(tagSurface!=null){tagSurface.SourceVisual=null;tagSurface.Dispose();}
    }
    bool CheckInterlace() {
        StartInterlace();
        if(grayProbe) return CheckStripes();
        bool ok=true;
        using(var bitmap=new Bitmap(W,H))
        using(var g=Graphics.FromImage(bitmap)) {
            for(int test=0;test<2;test++) for(int t=0;t<4;t++) {
                fourLines=test==1; phase=t;
                PaintInterlace(g);
                for(int y=116;y<376;y++) for(int x=0;x<320;x++)
                    if(bitmap.GetPixel(46+x,y)!=bitmap.GetPixel(414+x,y))
                        throw new Exception("Mismatched reference images");
                if(fourLines) for(int i=0;i<4;i++) {
                    int x=414+LineColumn(i,t);
                    if(bitmap.GetPixel(x,230).ToArgb()!=lineColors[i].ToArgb() ||
                       bitmap.GetPixel(x-1,230).ToArgb()!=Color.Black.ToArgb() ||
                       bitmap.GetPixel(x+1,230).ToArgb()!=Color.Black.ToArgb())
                        throw new Exception("Reference line mismatch");
                }
            }
        }
        Log("PASS 665600 source pairs and four line phases");
        foreach(bool lines in new[]{false,true}) for(int d=0;d<2;d++) {
            fourLines=lines; direction=d;
            for(int m=0;m<3;m++) {
                if(lines && m==1) continue;
                SelectInterlace(m);
                if(error!=null) {ok=false;continue;}
                Application.DoEvents();
                Marshal.ThrowExceptionForHR(DwmFlush());
                foreach(var band in bands) {
                    var clip=(InsetClip)band.Clip;
                    if(band.IsVisible!=(!lines || band==bands[0]) || band.Brush!=SelectedBrush(m) || clip.LeftInset!=(lines?8:centers[Array.IndexOf(bands,band)]-HalfBand))
                        throw new Exception("Brush or clip mismatch");
                }
                Log("sync OK dir="+d+" mode="+m+" fourLines="+lines);
            }
        }
        return ok;
    }
    bool fourLines;
    static readonly Color[] lineColors={Color.White,Color.Cyan,Color.Gold,Color.Magenta};
    static readonly string[] tenthNames={"原图","九轮中度锐化","十轮交错"};
    CompositionBrush SelectedBrush(int m) {
        if(grayProbe) return variants[direction,m];
        if(m==0) return glass;
        return m==1?packedBrushes[direction,4]:offsets[direction];
    }
    void SelectInterlace(int selected) {
        mode=selected;
        var brush=SelectedBrush(mode);
        error=brush==null?"效果不可用，当前显示原图。请查看日志。":null;
        for(int i=0;i<3;i++) {
            // The wide target is a single pass. Hide the other two bands.
            var band=bands[i];
            var clip=(InsetClip)band.Clip;
            clip.LeftInset=fourLines?8:centers[i]-HalfBand;
            clip.RightInset=fourLines?8:320-centers[i]-HalfBand;
            band.IsVisible=!fourLines || i==0;
            band.Brush=brush??glass;
        }
    }
    void InterlaceClick(Point p) {
        if(grayProbe) { StripeClick(p); return; }
        for(int i=0;i<3;i++) if(Tab(i).Contains(p)) {
            if(i==1) fourLines=false;
            SelectInterlace(i);
        }
        if(Tab(3).Contains(p)) {
            fourLines=!fourLines;
            // Round nine's table is calibrated for three local bands only.
            if(fourLines && mode==1) mode=2;
            SelectInterlace(mode);
        }
        if(reverse.Contains(p)) { direction=1-direction; SelectInterlace(mode); }
        if(toggle.Contains(p)) running=!running;
        if(motion.Contains(p)) { running=false; phase=(phase+1)%128; }
        if(centerButton.Contains(p)) { running=false; phase=0; }
        Log("mode="+mode+" lines="+fourLines+" direction="+direction+" phase="+phase);
        Invalidate();
    }
    static int LineColumn(int i,int t) { return 48+73*i+Drift(t); }
    void FourLines(Graphics g,int left) {
        g.FillRectangle(Brushes.Black,left,116,320,260);
        for(int i=0;i<4;i++) {
            using(var gray=new SolidBrush(Color.FromArgb(48+48*i,48+48*i,48+48*i)))
                g.FillRectangle(gray,left+80*i,116,80,80);
            using(var ink=new SolidBrush(lineColors[i]))
                g.FillRectangle(ink,left+LineColumn(i,phase),205,1,148);
            LabelAt(g,""+(i+1),left+LineColumn(i,phase)-6,354,13,Muted);
        }
    }
    void PaintInterlace(Graphics g) {
        if(grayProbe) { PaintStripes(g); return; }
        LabelAt(g,"10    /    双路交错采样",42,17,24,Brushes.White,true);
        LabelAt(g,fourLines?"检查灰底是否出现竖纹。四条线的中段应随方向一起移动，下端保留原位。":
            "对比三条绿刻度下的黑白交界、小字和条纹。第十轮的目标偏移量较小。",43,54,15,Muted);
        LabelAt(g,"A    原图",43,84,16,Mint,true);
        LabelAt(g,"B    "+tenthNames[error==null?mode:0]+(mode==0?"":direction==0?"    /    向左":"    /    向右"),411,84,16,Mint,true);
        if(fourLines) { FourLines(g,46); FourLines(g,414); }
        else { ChannelTargets(g,46,phase); ChannelTargets(g,414,phase); }
        for(int i=0;i<4;i++) {
            var rect=Tab(i);
            g.FillRectangle(i==mode?Mint:i==3?Muted:Brushes.White,rect);
            LabelAt(g,i<3?tenthNames[i]:fourLines?"返回条纹图":"四线测试",rect.X+32,404,16,Brushes.Black,true);
        }
        LabelAt(g,error??(fourLines?"点“单步前进”观察四条线有无明暗跳变。切回九轮时自动返回条纹图。":
            "先切换九轮和十轮，再点“四线测试”对照不同起点。"),43,444,15,error==null?Muted:Brushes.Salmon,true);
        g.FillRectangle(Mint,toggle);
        foreach(var rect in new[]{motion,centerButton,reverse}) g.FillRectangle(Brushes.White,rect);
        LabelAt(g,running?"暂停滚动":"开始滚动",82,486,16,Brushes.Black,true);
        LabelAt(g,"单步前进",234,486,16,Brushes.Black,true);
        LabelAt(g,"回到中心",382,486,16,Brushes.Black,true);
        LabelAt(g,"切换方向",522,486,16,Brushes.Black,true);
        LabelAt(g,"位置 "+Drift(phase)+" px",635,487,15,Muted);
    }
}
