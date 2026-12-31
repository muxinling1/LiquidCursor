using System;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using Windows.Graphics.Effects;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

partial class Probe {
    readonly CompositionVisualSurface[] source3=new CompositionVisualSurface[3];
    readonly CompositionSurfaceBrush[] stripe3=new CompositionSurfaceBrush[3];
    sealed class Trial {
        public readonly int count;
        public readonly bool plus;
        public readonly float sigma;
        public readonly CompositionEffectBrush[] brushes=new CompositionEffectBrush[4];
        public bool Ready { get { return brushes[2]!=null && brushes[3]!=null; } }
        public string Label { get { return count+"组"+(plus?"一次":"两两")+"  "+sigma.ToString("0.00"); } }
        public Trial(int n,bool usePlus,float radius) {count=n; plus=usePlus; sigma=radius;}
    }
    readonly Trial[] trials={
        new Trial(4,true,.65f),new Trial(3,true,.65f),new Trial(3,false,.65f),
        new Trial(3,true,.55f),new Trial(3,false,.55f)
    };
    CompositionEffectBrush CompileTrial(Trial t,int selected) {
        int n=t.count, delta=selected==2?-1:1;
        var bg=new CompositionEffectSourceParameter("Background");
        var masks=new CompositionEffectSourceParameter[n];
        for(int i=0;i<n;i++) masks[i]=new CompositionEffectSourceParameter("M"+i);
        Input result=new FilterNode(bg,t.sigma);
        if(selected>1) {
            var paths=new Input[n];
            for(int i=0;i<n;i++) {
                var spread=new FilterNode(new FilterNode(bg,masks[i],1),t.sigma);
                paths[i]=new FilterNode(spread,masks[(i+delta+n)%n],Gain(t.sigma));
            }
            result=t.plus?new FilterNode(paths):
                new FilterNode(new FilterNode(paths[0],paths[1],0,1,1),paths[2],0,1,1);
        }
        string stage="factory";
        CompositionEffectBrush brush=null;
        try {
            using(var factory=compositor.CreateEffectFactory((IGraphicsEffect)result)) {
                if(factory.ExtendedError!=null) throw factory.ExtendedError;
                stage="brush";
                brush=factory.CreateBrush();
                stage="background";
                brush.SetSourceParameter("Background",glass);
                var sources=n==4?stripes:stripe3;
                if(selected>1) for(int i=0;i<n;i++) {
                    stage="mask "+i;
                    brush.SetSourceParameter("M"+i,sources[i]);
                    if(brush.GetSourceParameter("M"+i)!=sources[i]) throw new Exception("mask mismatch");
                }
                if(brush.GetSourceParameter("Background")!=glass) throw new Exception("background mismatch");
                stage="sync";
                surface.Brush=brush;
                Marshal.ThrowExceptionForHR(DwmFlush());
                Log(t.Label+" "+filterNames[selected]+" factory/bind/sync OK");
                return brush;
            }
        } catch(Exception e) {
            surface.Brush=glass;
            if(brush!=null) brush.Dispose();
            Log(t.Label+" "+filterNames[selected]+" FAIL "+stage+" 0x"+e.HResult.ToString("X8")+" "+e.Message.Trim());
            return null;
        }
    }
    // Control: test Plus arity alone without any blur, mask operations or backdrop.
    void CheckPlus(int count) {
        var inputs=new Input[count];
        for(int i=0;i<count;i++) inputs[i]=new CompositionEffectSourceParameter("C"+i);
        try {
            using(var factory=compositor.CreateEffectFactory(new FilterNode(inputs))) {
                if(factory.ExtendedError!=null) throw factory.ExtendedError;
                using(var brush=factory.CreateBrush()) {
                    for(int i=0;i<count;i++) brush.SetSourceParameter("C"+i,stripes[i]);
                    Log("Plus control "+count+" factory/bind OK");
                }
            }
        } catch(Exception e) { Log("Plus control "+count+" FAIL "+e.Message.Trim()); }
    }
    bool CheckMerge() {
        MakeMasks(3,source3,stripe3);
        int ready=0;
        try {
            foreach(var t in trials) {
                Log("trial "+t.Label+" gain="+Gain(t.sigma));
                for(int m=2;m<=3;m++) t.brushes[m]=CompileTrial(t,m);
                if(t.Ready) ready++;
            }
            CheckPlus(4);
            CheckPlus(3);
            Log("bidirectional trials ready="+ready+"/"+trials.Length);
            return ready>0;
        } finally {
            surface.Brush=glass;
            foreach(var t in trials) foreach(var brush in t.brushes) if(brush!=null) brush.Dispose();
            for(int k=0;k<3;k++) {
                stripe3[k].Dispose(); source3[k].SourceVisual=null; source3[k].Dispose();
            }
        }
    }
}
