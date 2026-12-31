using System;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using System.Windows.Forms;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

// D2D1GaussianBlur and D2D1ArithmeticComposite, as defined in d2d1effects.h.
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class FilterNode : IGraphicsEffect, IGraphicsEffectSource, IGraphicsEffectD2D1Interop {
    readonly Input[] inputs;
    readonly float[] weights;
    readonly bool plus;
    readonly float sigma;
    public const float Sigma=0.65f;
    public string Name {get;set;}
    public FilterNode(Input a,float strength=Sigma) { inputs=new[]{a}; sigma=strength; Name=""; }
    public FilterNode(Input[] terms) { inputs=terms; plus=true; Name=""; }
    public FilterNode(Input a, Input b, float product, float left=0, float right=0) {
        inputs=new[]{a,b}; weights=new[]{product,left,right,0f}; Name="";
    }
    public void GetEffectId(out Guid id) {
        if(plus) { id=new Guid("48FC9F51-F6AC-48F1-8B58-3B28AC46F76D"); return; }
        id=new Guid(weights==null?"1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5":"FC151437-049A-4784-A24A-F1C4DAF20987");
    }
    public void GetNamedPropertyMapping(string name,out uint index,out uint mapping) {
        index=mapping=0; throw new ArgumentException(name);
    }
    public void GetPropertyCount(out uint count) { count=plus?1u:weights==null?3u:2u; }
    public void GetProperty(uint i,out IntPtr value) {
        var props=(IPropertyFactory)System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeMarshal.GetActivationFactory(typeof(Windows.Foundation.PropertyValue));
        if(plus) {
            if(i!=0) throw new ArgumentOutOfRangeException();
            value=props.UInt32(9); // D2D1_COMPOSITE_MODE_PLUS
        } else if(weights!=null) {
            if(i>1) throw new ArgumentOutOfRangeException();
            value=i==0?props.Singles(4,weights):props.Boolean(1);
        } else {
            if(i>2) throw new ArgumentOutOfRangeException();
            value=i==0?props.Single(sigma):props.UInt32(i==1?2u:0u);
        }
    }
    public void GetSourceCount(out uint count) {count=(uint)inputs.Length;}
    public void GetSource(uint i,out IntPtr ptr) {
        ptr=Marshal.GetComInterfaceForObject(inputs[i],typeof(Input));
    }
}
partial class Probe {
    readonly CompositionSurfaceBrush[] stripes=new CompositionSurfaceBrush[4];
    readonly CompositionVisualSurface[] maskSources=new CompositionVisualSurface[4];
    readonly CompositionEffectBrush[] filters=new CompositionEffectBrush[6];
    static readonly string[] filterNames={"原图","仅模糊","左移 1 px","右移 1 px"};
    bool single=true;
    static int Neighbour(int k,int d) { return (k+d+4)%4; }
    // Ideal discrete horizontal blur coefficient. This is not a GPU measurement.
    static float Gain(float sigma=FilterNode.Sigma) {
        double sum=0;
        double v=2*sigma*sigma;
        for(int i=-2;i<=2;i++) sum+=Math.Exp(-i*i/v);
        return (float)(sum/Math.Exp(-1/v));
    }
    void InitDiffusion(ContainerVisual root) {
        MakeMasks(4,maskSources,stripes);
        surface.Clip=compositor.CreateInsetClip(8,82,8,82);
        root.Children.InsertAtTop(surface);
        Log("round4 sigma="+FilterNode.Sigma+" gain="+Gain()+" clip y=[82,178)");
    }
    void MakeMasks(int period,CompositionVisualSurface[] sources,CompositionSurfaceBrush[] brushes) {
        var white=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255,255,255,255));
        var black=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255,0,0,0));
        for(int k=0;k<period;k++) {
            var layer=compositor.CreateContainerVisual();
            layer.Size=surface.Size;
            // Keep alpha opaque so a displaced line cannot reveal its old position.
            var baseLayer=compositor.CreateSpriteVisual();
            baseLayer.Size=surface.Size;
            baseLayer.Brush=black;
            layer.Children.InsertAtBottom(baseLayer);
            for(int x=k;x<320;x+=period) {
                var bar=compositor.CreateSpriteVisual();
                bar.Size=new Vector2(1,260);
                bar.Offset=new Vector3(x,0,0);
                bar.Brush=white;
                layer.Children.InsertAtTop(bar);
            }
            // Only synthetic mask geometry is redirected, never the backdrop.
            var src=sources[k]=compositor.CreateVisualSurface();
            src.SourceVisual=layer;
            src.SourceSize=layer.Size;
            var mask=brushes[k]=compositor.CreateSurfaceBrush(src);
            mask.Stretch=CompositionStretch.None;
            mask.BitmapInterpolationMode=CompositionBitmapInterpolationMode.NearestNeighbor;
        }
    }
    CompositionEffectBrush Filter(int selected,bool isolate) {
        int key=selected+(isolate && selected>1?2:0);
        if(filters[key]!=null) return filters[key];
        var bg=new CompositionEffectSourceParameter("Background");
        var masks=new CompositionEffectSourceParameter[4];
        for(int k=0;k<4;k++) masks[k]=new CompositionEffectSourceParameter("Mask"+k);
        Input result=new FilterNode(bg);
        int d=selected==2?-1:1;
        if(selected>1) {
            var paths=new Input[4];
            for(int k=0;k<(isolate?1:4);k++) {
                var isolated=new FilterNode(bg,masks[k],1);
                var spread=new FilterNode(isolated);
                paths[k]=new FilterNode(spread,masks[Neighbour(k,d)],Gain());
            }
            result=isolate?paths[0]:new FilterNode(new FilterNode(paths[0],paths[1],0,1,1),
                                                   new FilterNode(paths[2],paths[3],0,1,1),0,1,1);
        }
        using(var factory=compositor.CreateEffectFactory((IGraphicsEffect)result)) {
            if(factory.ExtendedError!=null) throw factory.ExtendedError;
            Log("factory OK "+key);
            var brush=factory.CreateBrush();
            try {
                brush.SetSourceParameter("Background",glass);
                if(selected>1) for(int k=0;k<4;k++) {
                    if(!isolate || k==0 || k==Neighbour(0,d))
                        brush.SetSourceParameter("Mask"+k,stripes[k]);
                }
                return filters[key]=brush;
            } catch { brush.Dispose(); throw; }
        }
    }
    void SetFilter(int selected) {
        mode=selected; error=null;
        Log("select "+filterNames[mode]+" single="+single);
        try {
            surface.Brush=selected==0?(CompositionBrush)glass:Filter(selected,single);
        } catch(Exception e) {
            surface.Brush=glass;
            error="绑定失败  0x"+e.HResult.ToString("X8")+"   已恢复原图，请查看日志";
            Log(e.ToString());
        }
    }
    void ReleaseDiffusion() {
        foreach(var brush in filters) if(brush!=null) brush.Dispose();
        for(int k=0;k<4;k++) {
            stripes[k].Dispose(); maskSources[k].SourceVisual=null; maskSources[k].Dispose();
        }
    }
    bool CheckDiffusion(bool full) {
        using(var image=new Bitmap(W,H))
        using(var g=Graphics.FromImage(image)) {
            for(int t=0;t<128;t+=4) {
                Lines(g,46,t); Lines(g,414,t);
                int pos=ReferenceX(t);
                if(pos%4!=0) throw new Exception("Reference is off phase");
                for(int x=0;x<320;x++) {
                    var pixel=image.GetPixel(46+x,216);
                    if(pixel!=image.GetPixel(414+x,216)) throw new Exception("Reference mismatch");
                    if(Math.Abs(x-pos)<=2 && pixel.ToArgb()!=(x==pos?Color.Red:Color.Black).ToArgb())
                        throw new Exception("Input line must have black neighbours");
                }
            }
        }
        Log("PASS reference: 32 phases; 10240 paired scanline pixels; red line isolated");
        for(int k=0;k<4;k++) {
            var group=(ContainerVisual)maskSources[k].SourceVisual;
            if(group.Children.Count!=81 || maskSources[k].SourceSize!=surface.Size)
                throw new Exception("Invalid mask geometry");
        }
        bool ok=true;
        foreach(bool isolate in full?new[]{false}:new[]{true}) {
            single=isolate;
            foreach(int i in new[]{0,1,2,3,2,0}) {
                SetFilter(i);
                Application.DoEvents();
                Marshal.ThrowExceptionForHR(DwmFlush());
                if(error!=null || surface.Brush==null) ok=false;
                if(error==null && i>1) {
                    var brush=(CompositionEffectBrush)surface.Brush;
                    int dest=Neighbour(0,i==2?-1:1);
                    if(brush.GetSourceParameter("Background")!=glass ||
                       brush.GetSourceParameter("Mask0")!=stripes[0] ||
                       brush.GetSourceParameter("Mask"+dest)!=stripes[dest])
                        throw new Exception("Wrong direction binding");
                }
            }
        }
        Log("binding check="+ok);
        return ok;
    }
    static int ReferenceX(int frame) { return 36+4*(frame/4); }
    static void Lines(Graphics g,int left,int frame) {
        int y=116;
        g.FillRectangle(Brushes.Black,left,y,320,260);
        int x=left+ReferenceX(frame);
        g.FillRectangle(Brushes.Red,x,y+20,1,220);
        g.FillRectangle(Brushes.Cyan,x+24,y+20,1,220);
        g.FillRectangle(Brushes.White,x+64,y+20,1,220);
        g.FillRectangle(Brushes.Gold,x+76,y+20,1,220);
        // Off-phase negative control: it should disappear in the masked strip.
        g.FillRectangle(Brushes.Magenta,left+285,y+20,1,220);
        LabelAt(g,"R",x-7,y+238,13,Brushes.White);
        LabelAt(g,"A",left+277,y+238,13,Brushes.Magenta);
    }
    void DiffusionClick(Point p) {
        for(int i=0;i<4;i++) if(Tab(i).Contains(p)) SetFilter(i);
        if(toggle.Contains(p)) running=!running;
        if(motion.Contains(p)) { running=false; phase=(phase+4)%128; }
        Log("running="+running+" reference x="+ReferenceX(phase));
        Invalidate();
    }
    void PaintDiffusion(Graphics g) {
        LabelAt(g,"04    /    单组彩线偏移",42,17,24,Brushes.White,true);
        LabelAt(g,"暂停后交替点左移、右移。只看两个绿色标记之间，红线是否相对上下两段左右错开。",43,54,15,Muted);
        LabelAt(g,"A    原图",43,84,16,Mint,true);
        LabelAt(g,"B    "+filterNames[mode]+"    /    中段实验",411,84,16,Mint,true);
        Lines(g,46,phase);
        Lines(g,414,phase);
        foreach(int y in new[]{198,293}) {
            g.FillRectangle(Mint,399,y,13,2);
            g.FillRectangle(Mint,736,y,13,2);
        }
        for(int i=0;i<4;i++) {
            Rectangle tab=Tab(i);
            g.FillRectangle(mode==i?Mint:Brushes.White,tab);
            LabelAt(g,filterNames[i],tab.X+39,404,16,Brushes.Black,true);
        }
        string hint=mode<2?"左右两区的输入相同。仅模糊时，线条应向两侧扩散。":
            "观察红、青、白、黄线的中段。最右紫线用作对照，中段应消失。";
        LabelAt(g,error??hint,43,444,15,error==null?Muted:Brushes.Salmon,true);
        g.FillRectangle(Mint,toggle);
        g.FillRectangle(Brushes.White,motion);
        LabelAt(g,running?"暂停滚动":"继续滚动",82,486,16,Brushes.Black,true);
        LabelAt(g,"单步前进",234,486,16,Brushes.Black,true);
        LabelAt(g,"单组测试    /    每 4 列选 1 列",410,486,15,Muted);
    }
}
