using System;
using Windows.UI.Composition;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

partial class Probe {
    readonly System.Collections.Generic.List<CompositionEffectBrush> nested=new System.Collections.Generic.List<CompositionEffectBrush>();
    readonly bool nonlinear;
    static readonly TuningCase[] curveCases={
        new TuningCase("A 基准",.62f,66,20,-2),new TuningCase("B 分层",.62f,66,20,-2),
        new TuningCase("C 硬阶",.62f,66,20,-2),new TuningCase("D 窄阶",.62f,66,20,-2),
        new TuningCase("E 中阶",.62f,66,20,-2),new TuningCase("F 宽阶",.62f,66,20,-2)
    };
    static readonly string[] curveNotes={"原档","直通","1 级","2 级","3 级","5 级"};
    static readonly int[] widths={0,0,1,2,3,5};
    // Measured steps of the even-column contribution in R14 D.
    // 254 is an estimate. Limit the final jump to preserve the white-line response.
    static readonly int[] knots={10,33,57,76,99,122,142,165,188,211,230,254};
    static int Rise(int i) {return i==knots.Length-1?6:11;}
    static int RampWidth(int curve,int index) {return index==knots.Length-1?1:widths[curve];}
    CompositionBrush MakeStair(int curve) {
        var src=new CompositionEffectSourceParameter("Raw");
        var tags=new CompositionEffectSourceParameter("Phase");
        Windows.Graphics.Effects.IGraphicsEffect graph;
        if(!diagnose && curve==1) graph=new ChannelEffect(src,1,0);
        else {
            // Keep odd columns unchanged. The outer graph applies their D coefficient.
            int ramp=diagnose?2:curve;
            var pairs=new Input[knots.Length/2];
            for(int i=0;i<pairs.Length;i++) {
                var a=Ramp(src,knots[2*i],RampWidth(ramp,2*i));
                var b=Ramp(src,knots[2*i+1],RampWidth(ramp,2*i+1));
                pairs[i]=new FilterNode(a,b,0,Rise(2*i)/255f,Rise(2*i+1)/255f);
            }
            var evenMask=new ChannelEffect(tags,new float[]{1,0,1,0});
            var steps=new FilterNode(new FilterNode(pairs),evenMask,1);
            // Arithmetic subtraction also affects alpha. Restore opacity before nesting.
            var difference=new FilterNode(src,steps,0,1,-1);
            graph=diagnose?DiagnosticStage(curve,steps,difference):new ChannelEffect(difference,1,0,true);
        }
        using(var f=compositor.CreateEffectFactory(graph)) {
            if(f.ExtendedError!=null) throw f.ExtendedError;
            var b=f.CreateBrush(); nested.Add(b);
            b.SetSourceParameter("Raw",direct);
            if(diagnose || curve>1) b.SetSourceParameter("Phase",tagBrush);
            if(b.GetSourceParameter("Raw")!=direct || ((diagnose || curve>1) && b.GetSourceParameter("Phase")!=tagBrush))
                throw new Exception("Inner brush mismatch");
            return b;
        }
    }
    static Input Ramp(Input src,int knot,int width) {
        return new ChannelEffect(src,255f/width,.5f-(knot-.5f)/width);
    }
    static double OriginalTerm(int v,int curve) {
        double baseline=v*.5003947;
        if(curve<2) return baseline;
        double steps=0;
        for(int i=0;i<knots.Length;i++) {
            double f=.5+(v-knots[i]+.5)/RampWidth(curve,i);
            steps+=Rise(i)*Math.Max(0,Math.Min(1,f));
        }
        return Math.Max(0,v-steps);
    }
    void CheckCurves() {
        if(nested.Count!=10) throw new Exception("Missing inner brushes");
        // R14 D even minus odd, omitting the first and last two rows of each ramp.
        // Diagnostic replay only. The renderer never reads these samples.
        sbyte[] residual={
            -2,-1,-1,-3,-3,-5,-5,-4,4,5,5,6,3,4,4,3,3,1,1,2,-1,0,0,1,-2,-1,-1,-3,-3,-5,-5,4,4,5,5,3,3,4,1,2,-1,0,0,-1,-1,0,-1,-2,-2,-1,-4,-3,-6,-5,-5,4,4,5,2,3,
            -1,0,-3,-2,-2,-1,-4,-3,-3,-2,6,7,5,6,3,4,4,5,2,3,3,1,1,-1,-1,-3,-3,-2,-2,-4,-4,-3,-3,6,6,4,4,2,2,3,3,2,2,2,2,1,1,-1,-1,-3,-3,-2,-5,-4,-4,-3,5,6,3,4,
            0,1,1,2,-1,0,-2,-1,-4,-3,-3,-2,6,7,7,5,5,6,3,4,1,2,2,0,0,1,1,-1,-1,-3,-3,-5,-5,-4,-4,5,5,6,6,5,5,3,3,1,1,2,-1,0,0,1,-2,-1,-1,-3,-3,-5,-5,-4,4,5,
            4,2,2,1,1,2,-1,0,0,-2,-2,-1,-4,-3,-6,-5,-5,4,4,5,5,3,3,4,1,2,-1,0,0,-2,-2,-1,-1,-3,-3,-4,7,5,5,6,3,4,4,5,2,3,3,1,1,-1,-1,0,-3,-2,-2,-1,-4,-3,-3,-5
        };
        if(residual.Length!=240) throw new Exception("Missing samples");
        for(int i=0;i<curveCases.Length;i++) {
            var t=curveCases[i];
            if(t.Sigma!=.62f || t.Weight!=66 || t.Even!=20 || t.Odd!=-2)
                throw new Exception("Baseline changed");
            double gap=0;
            for(int v=0;v<256;v++) {
                double term=OriginalTerm(v,i);
                if(term<0 || term>v || double.IsNaN(term)) throw new Exception("Invalid transfer");
                if(v%64<2 || v%64>61) continue;
                gap+=Math.Abs(residual[v%64-2+60*(v/64)]+Math.Round(term)-Math.Round(OriginalTerm(v,0)));
            }
            double shift=128/(128+Math.Round(OriginalTerm(255,i)));
            if(Math.Abs(shift-.5)>.001 || (i>=2 && gap/240>=1.5))
                throw new Exception("Replay outside target");
            Log("R14 D replay "+t.Label+" gap="+(gap/240).ToString("F3")+" even shift="+shift.ToString("F3"));
        }
        Log("PASS 10 inner bindings and 6 curves; replay only, no display readback");
    }
}
