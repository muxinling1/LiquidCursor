using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.UI.Composition;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

partial class Probe {
    const double WideSigma=2.5;
    readonly CompositionEffectBrush[,] sharpBrushes=new CompositionEffectBrush[2,3];
    CompositionBackdropBrush wideBackground;
    static Input WeightedPath(string prefix,double sigma) {
        Input bg=new CompositionEffectSourceParameter(prefix+"Source");
        Input weight=new CompositionEffectSourceParameter(prefix+"Weight");
        Input gain=new CompositionEffectSourceParameter(prefix+"Gain");
        return new FilterNode(new FilterNode(new FilterNode(bg,weight,1),(float)sigma),gain,16);
    }
    void BindPath(CompositionEffectBrush brush,string prefix,CompositionBackdropBrush source,int index) {
        brush.SetSourceParameter(prefix+"Source",source);
        brush.SetSourceParameter(prefix+"Weight",factors[index]);
        brush.SetSourceParameter(prefix+"Gain",factors[index+1]);
        if(brush.GetSourceParameter(prefix+"Source")!=source ||
           brush.GetSourceParameter(prefix+"Weight")!=factors[index] ||
           brush.GetSourceParameter(prefix+"Gain")!=factors[index+1])
            throw new Exception("Source mismatch: "+prefix);
    }
    CompositionEffectBrush CompileSharp(int dir,float k) {
        var graph=new FilterNode(WeightedPath("A",WeightSigma),WeightedPath("B",WideSigma),0,1+k,-k);
        string stage="factory";
        CompositionEffectBrush brush=null;
        try {
            using(var f=compositor.CreateEffectFactory(graph)) {
                if(f.ExtendedError!=null) throw f.ExtendedError;
                stage="brush";
                brush=f.CreateBrush();
                stage="bind A";
                BindPath(brush,"A",glass,2*dir);
                stage="bind B";
                BindPath(brush,"B",wideBackground,4+2*dir);
                Log("dual dir="+dir+" k="+k+" factory + six bindings OK");
                return brush;
            }
        } catch(Exception e) {
            if(brush!=null) brush.Dispose();
            Log("FAIL dir="+dir+" k="+k+" stage="+stage+" 0x"+e.HResult.ToString("X8")+" "+e.Message.Trim());
            return null;
        }
    }
    void InitSharp() {
        BuildTable(4,1,WideSigma,12.2,8);
        BuildTable(6,-1,WideSigma,12.2,8);
        wideBackground=compositor.CreateBackdropBrush();
        for(int d=0;d<2;d++) {
            sharpBrushes[d,0]=BuildWeightedBrush(2+d);
            for(int level=1;level<=2;level++) sharpBrushes[d,level]=CompileSharp(d,level*.25f);
        }
    }
    void ReleaseSharp() {
        foreach(var b in sharpBrushes) if(b!=null) b.Dispose();
        wideBackground.Dispose();
    }
    bool CheckSharp() {
        bool ok=true;
        int ready=0;
        foreach(var b in sharpBrushes) {
            if(b==null) {ok=false;continue;}
            foreach(var band in bands) band.Brush=b;
            Application.DoEvents();
            Marshal.ThrowExceptionForHR(DwmFlush());
            ready++;
        }
        Log("six modes including two baselines: synced="+ready+"/6");
        return ok;
    }
}
