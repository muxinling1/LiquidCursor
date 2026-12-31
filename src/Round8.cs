using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

partial class Probe {
    const int GainDistance=32;
    readonly CompositionEffectBrush[,] packedBrushes=new CompositionEffectBrush[2,5];

    // Each 96-column cell contains independent weight and compensation strips.
    byte[] Pack(int index) {
        var data=new byte[320];
        var occupied=new bool[320];
        foreach(int center in centers) {
            for(int dx=-16;dx<16;dx++) {
                int x=center+dx;
                if(occupied[x]) throw new Exception("Weight overlap");
                occupied[x]=true;
                data[x]=values[index][x];
            }
            for(int dx=-HalfBand;dx<HalfBand;dx++) {
                int x=center+dx+GainDistance;
                if(occupied[x]) throw new Exception("Gain overlap");
                occupied[x]=true;
                data[x]=values[index+1][center+dx];
            }
        }
        int radius=index<4?Radius:8;
        double sigma=index<4?WeightSigma:WideSigma;
        int taps=0;
        foreach(int center in centers) {
            for(int x=center-HalfBand;x<center+HalfBand;x++) {
                if(data[x+GainDistance]!=values[index+1][x]) throw new Exception("Wrong gain");
                for(int d=-radius;d<=radius;d++) {
                    if(!occupied[x+d] || data[x+d]!=values[index][x+d]) throw new Exception("Wrong weight");
                    taps++;
                }
                if(Smooth(data,x,sigma,radius)!=Smooth(values[index],x,sigma,radius))
                    throw new Exception("Convolution mismatch");
            }
        }
        Log("PASS table "+index+" weight taps="+taps+" gain lookups=48");
        return data;
    }
    Input PackedPath(string prefix,double sigma) {
        var bg=new CompositionEffectSourceParameter(prefix+"Source");
        var atlas=new CompositionEffectSourceParameter(prefix+"Atlas");
        Input weight=channels?(Input)new ChannelEffect(atlas,0):atlas;
        Input gain=channels?(Input)new ChannelEffect(atlas,1):new ProbeEffect(atlas,-GainDistance);
        var weighted=new FilterNode(bg,weight,1);
        var blurred=new FilterNode(weighted,(float)sigma);
        return new FilterNode(blurred,gain,16);
    }
    void BindPacked(CompositionEffectBrush b,string prefix,CompositionBackdropBrush source,int index) {
        b.SetSourceParameter(prefix+"Atlas",factors[index]);
        b.SetSourceParameter(prefix+"Source",source);
        if(b.GetSourceParameter(prefix+"Source")!=source || b.GetSourceParameter(prefix+"Atlas")!=factors[index])
            throw new Exception("Binding mismatch");
    }
    CompositionEffectBrush CompilePacked(int d,int level) {
        bool dual=level>=2;
        float k=(level-2)*.25f;
        Input a=PackedPath("A",WeightSigma),b=PackedPath("B",WideSigma);
        Input graph=dual?new FilterNode(a,b,0,1+k,-k):(level==0?a:b);
        string tag="dir="+d+" "+(dual?"dual k="+k:"single "+(level==0?"A":"B"));
        string stage="factory";
        CompositionEffectBrush brush=null;
        try {
            using(var f=compositor.CreateEffectFactory((IGraphicsEffect)graph)) {
                if(f.ExtendedError!=null) throw f.ExtendedError;
                stage="brush";
                brush=f.CreateBrush();
                stage="bind A";
                if(dual || level==0) BindPacked(brush,"A",glass,8+d);
                stage="bind B";
                if(dual || level==1) BindPacked(brush,"B",wideBackground,10+d);
                Log(tag+" factory/bind OK");
                return brush;
            }
        } catch(Exception e) {
            if(brush!=null) brush.Dispose();
            Log(tag+" FAIL "+stage+" 0x"+e.HResult.ToString("X8")+" "+e.Message.Trim());
            return null;
        }
    }
    void InitPacked() {
        BuildTable(4,1,WideSigma,12.2,8);
        BuildTable(6,-1,WideSigma,12.2,8);
        wideBackground=compositor.CreateBackdropBrush();
        if(channels) InitChannels();
        else for(int i=0;i<4;i++) UploadTable(8+i,Pack(2*i));
        for(int d=0;d<2;d++) weightedBrushes[d+2]=BuildWeightedBrush(2+d);
    }
    void ReleasePacked() {
        foreach(var b in packedBrushes) if(b!=null) b.Dispose();
        wideBackground.Dispose();
    }
    bool CheckPacked() {
        if(channels && !CheckChannels()) return false;
        bool ok=true;
        for(int l=0;l<5;l++) {
            for(int d=0;d<2;d++) {
                var b=packedBrushes[d,l]=CompilePacked(d,l);
                if(b==null) {ok=false;continue;}
                foreach(var band in bands) band.Brush=b;
                Application.DoEvents();
                Marshal.ThrowExceptionForHR(DwmFlush());
                Log("sync OK dir="+d+" level="+l);
            }
            if(!ok && l>=1) {
                Log(l==1?"STOP single-path prerequisite failed; no dual trials run":"STOP dual trial failed");
                return false;
            }
        }
        return !channels || CheckChannelComparison();
    }
}
