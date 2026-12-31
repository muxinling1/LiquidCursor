using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

// D2D1ColorMatrix: replicate one channel to RGB without touching opaque alpha.
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class ChannelEffect : IGraphicsEffect, Input, IGraphicsEffectD2D1Interop {
    readonly Input source;
    readonly bool straight;
    readonly float[] matrix=new float[20];
    public string Name {get;set;}
    public ChannelEffect(Input source,int channel) {
        this.source=source;
        Name="";
        for(int c=0;c<3;c++) matrix[4*channel+c]=1;
        matrix[15]=1;
    }
    // Per-channel saturating ramp, alpha unchanged.
    public ChannelEffect(Input source,float slope,float bias,bool forceOpaque=false,bool straight=false) {
        this.straight=straight;
        this.source=source; Name="";
        for(int c=0;c<3;c++) {matrix[5*c]=slope; matrix[16+c]=bias;}
        matrix[forceOpaque?19:15]=1;
    }
    // Phase tags red, green, blue, black. The constant row encodes black.
    public ChannelEffect(Input source,float[] levels) {
        this.source=source; Name="";
        for(int c=0;c<3;c++) {
            matrix[16+c]=levels[3];
            for(int row=0;row<3;row++) matrix[row*4+c]=levels[row]-levels[3];
        }
        matrix[15]=1;
    }
    public void GetEffectId(out Guid id) {id=new Guid("921F03D6-641C-47DF-852D-B4BB6153AE11");}
    public void GetNamedPropertyMapping(string name,out uint index,out uint mapping) {
        index=mapping=0; throw new ArgumentException(name);
    }
    public void GetPropertyCount(out uint count) {count=3;}
    public void GetProperty(uint index,out IntPtr value) {
        var props=(IPropertyFactory)System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeMarshal.GetActivationFactory(typeof(Windows.Foundation.PropertyValue));
        switch(index) {
            case 0:value=props.Singles(20,matrix);break;
            case 1:value=props.UInt32(straight?2u:1u);break; // STRAIGHT preserves the numeric RGB of the subtraction.
            case 2:value=props.Boolean(1);break;
            default:throw new ArgumentOutOfRangeException();
        }
    }
    public void GetSourceCount(out uint count) {count=1;}
    public void GetSource(uint index,out IntPtr ptr) {
        if(index!=0) throw new ArgumentOutOfRangeException();
        ptr=Marshal.GetComInterfaceForObject(source,typeof(Input));
    }
    public void Verify(Windows.UI.Color v,byte expected) {
        for(int c=0;c<4;c++) {
            float result=v.R*matrix[c]+v.G*matrix[4+c]+v.B*matrix[8+c]+v.A*matrix[12+c]+255*matrix[16+c];
            if(result!=(c==3?255:expected)) throw new Exception("Channel extraction mismatch");
        }
    }
}
partial class Probe {
    void InitChannels() {
        var src=new CompositionEffectSourceParameter("S0");
        var r=new ChannelEffect(src,0);
        var g=new ChannelEffect(src,1);
        for(int x=0;x<256;x++) {
            var v=Windows.UI.Color.FromArgb(255,(byte)x,(byte)(255-x),0);
            r.Verify(v,v.R); g.Verify(v,v.G);
        }
        Log("PASS CPU inverse ramps: 256 levels, both matrices");
        for(int i=0;i<4;i++) {
            byte[] red=values[2*i],green=values[2*i+1];
            UploadTable(8+i,red,green);
            var layer=(ContainerVisual)tables[8+i].SourceVisual;
            var seen=new bool[320];
            foreach(SpriteVisual bar in layer.Children) {
                var color=((CompositionColorBrush)bar.Brush).Color;
                if(color.A!=255 || color.B!=0) throw new Exception("Unexpected alpha or blue");
                for(int x=(int)bar.Offset.X;x<bar.Offset.X+bar.Size.X;x++) {
                    if(seen[x]) throw new Exception("Column overlap");
                    seen[x]=true;
                    r.Verify(color,red[x]); g.Verify(color,green[x]);
                }
            }
            if(Array.IndexOf(seen,false)>=0) throw new Exception("Column missing");
        }
        Log("PASS 4 RG tables: 1280 columns, 2560 original bytes checked via visual properties, not framebuffer");
    }
    bool CheckChannels() {
        var input=new CompositionEffectSourceParameter("S0");
        bool r=TestGraph("R matrix",new ChannelEffect(input,0),factors[8]);
        bool g=TestGraph("G matrix",new ChannelEffect(input,1),factors[8]);
        return r && g;
    }
    int direction;
    static readonly string[] comparison={"第六轮基准","双路 · 零锐化","轻度锐化","中度锐化"};
    static readonly Rectangle reverse=new Rectangle(492,477,128,40);
    CompositionEffectBrush ComparisonBrush(int d,int selection) {
        return selection==0?weightedBrushes[d+2]:packedBrushes[d,selection+1];
    }
    void SelectComparison(int d,int selection) {
        direction=d;
        mode=selection;
        var brush=ComparisonBrush(d,selection);
        error=brush==null?"当前组合不可用，显示第六轮基准。请查看最新日志。":null;
        foreach(var band in bands) band.Brush=brush??weightedBrushes[d+2];
        Log("compare direction="+d+" mode="+selection+" phase="+phase+" fallback="+(brush==null));
    }
    void StartChannelComparison() {
        for(int level=2;level<5;level++)
            for(int d=0;d<2;d++) packedBrushes[d,level]=CompilePacked(d,level);
        SelectComparison(0,0);
    }
    void ChannelClick(Point p) {
        for(int i=0;i<4;i++) if(Tab(i).Contains(p)) SelectComparison(direction,i);
        if(reverse.Contains(p)) SelectComparison(1-direction,mode);
        if(toggle.Contains(p)) running=!running;
        if(motion.Contains(p)) { running=false; phase=(phase+1)%128; }
        if(centerButton.Contains(p)) { running=false; phase=0; }
        Invalidate();
    }
    static void ChannelTargets(Graphics g,int left,int frame) {
        Targets(g,left,frame);
        for(int i=0;i<3;i++) {
            int center=left+centers[i],width=1<<i;
            g.FillRectangle(Brushes.Black,center-44,299,88,20);
            for(int x=center-32+Drift(frame);x<center+32+Drift(frame);x+=width*2)
                g.FillRectangle(Brushes.White,x,299,width,20);
        }
    }
    void PaintChannels(Graphics g) {
        LabelAt(g,"09    /    双路锐化对照",42,17,24,Brushes.White,true);
        LabelAt(g,"右侧绿刻度对应三条测试带。先比较灰底和黑白边界，再看小字和 1、2、4 像素条纹。",43,54,15,Muted);
        LabelAt(g,"A    原图",43,84,16,Mint,true);
        LabelAt(g,"B    "+comparison[error==null?mode:0]+(direction==0?"    /    向左":"    /    向右"),411,84,16,Mint,true);
        ChannelTargets(g,46,phase); ChannelTargets(g,414,phase);
        for(int i=0;i<4;i++) {
            var tab=Tab(i);
            g.FillRectangle(mode==i?Mint:Brushes.White,tab);
            LabelAt(g,comparison[i],tab.X+32,404,16,Brushes.Black,true);
        }
        LabelAt(g,error??"原图位置固定时切换档位，注意边缘是否更清楚，有没有亮边、重影或偏移减弱。",43,444,15,error==null?Muted:Brushes.Salmon,true);
        g.FillRectangle(Mint,toggle);
        foreach(var rect in new[]{motion,centerButton,reverse}) g.FillRectangle(Brushes.White,rect);
        LabelAt(g,running?"暂停滚动":"开始滚动",82,486,16,Brushes.Black,true);
        LabelAt(g,"单步前进",234,486,16,Brushes.Black,true);
        LabelAt(g,"回到中心",382,486,16,Brushes.Black,true);
        LabelAt(g,"切换方向",522,486,16,Brushes.Black,true);
        LabelAt(g,"位置 "+Drift(phase)+" px",635,487,15,Muted);
    }
    bool CheckChannelComparison() {
        using(var bitmap=new Bitmap(W,H))
        using(var g=Graphics.FromImage(bitmap)) {
            foreach(int frame in new[]{0,8,24}) {
                ChannelTargets(g,46,frame); ChannelTargets(g,414,frame);
                for(int x=0;x<320;x++) for(int y=116;y<376;y++)
                    if(bitmap.GetPixel(46+x,y)!=bitmap.GetPixel(414+x,y)) throw new Exception("Input mismatch");
            }
        }
        Log("PASS 249600 source pixel pairs at center and +/-8");
        for(int d=0;d<2;d++) for(int i=0;i<4;i++) {
            SelectComparison(d,i);
            Application.DoEvents();
            Marshal.ThrowExceptionForHR(DwmFlush());
            foreach(var band in bands)
                if(error!=null || band.Brush!=ComparisonBrush(d,i) || phase!=0) return false;
        }
        Log("PASS all 8 comparison states; visual inspection required");
        return true;
    }
}
