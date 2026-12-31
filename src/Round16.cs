using System;
using System.Numerics;
using System.Windows.Forms;
using Windows.Graphics.Effects;
using Windows.UI.Composition;
using Input=Windows.Graphics.Effects.IGraphicsEffectSource;

partial class Probe {
    readonly bool diagnose;
    static readonly TuningCase[] diagnosticCases={
        new TuningCase("A 基准",.62f,66,20,-2),new TuningCase("B 扣量",.62f,66,20,-2),
        new TuningCase("C 差值",.62f,66,20,-2),new TuningCase("D 旧版",.62f,66,20,-2),
        new TuningCase("E 直读",.62f,66,20,-2),new TuningCase("F 缩放",.62f,66,20,-2)
    };
    static readonly string[] diagnosticNotes={"基准","扣量","差值","旧版","直读","缩放"};
    // Six pair alphas add up to 127/255. The mask has unit alpha on both parities.
    const float DifferenceAlpha=128f/255;
    static IGraphicsEffect DiagnosticStage(int i,Input steps,Input difference) {
        switch(i) {
            case 1:return new ChannelEffect(steps,1,0,true,true);
            case 2:case 4:return new ChannelEffect(difference,1,0,true,true);
            case 3:return new ChannelEffect(difference,1,0,true);
            case 5:return new ChannelEffect(difference,DifferenceAlpha,0,true);
            default:throw new ArgumentOutOfRangeException();
        }
    }
    CompositionEffectBrush StagePreview(int index) {
        // Preview the same nested brush as the final graph, with an identity outer matrix.
        var inner=MakeStair(index);
        var source=new CompositionEffectSourceParameter("Stage");
        using(var f=compositor.CreateEffectFactory(new ChannelEffect(source,1,0))) {
            if(f.ExtendedError!=null) throw f.ExtendedError;
            var b=f.CreateBrush();
            try {
                b.SetSourceParameter("Stage",inner);
                if(b.GetSourceParameter("Stage")!=inner) throw new Exception("Stage binding failed");
                return b;
            } catch { b.Dispose(); throw; }
        }
    }
    SpriteVisual beacon;
    CompositionColorBrush beaconInk;
    Timer firstFrame;
    bool rebound;
    void InitBeacon(ContainerVisual root) {
        beacon=compositor.CreateSpriteVisual();
        beaconInk=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255,0,222,184));
        beacon.Brush=beaconInk; beacon.Size=new Vector2(18,3);
        beacon.Offset=new Vector3(292,35,0);
        beacon.IsVisible=false;
        root.Children.InsertAtTop(beacon);
    }
    void PrepareFirstFrame() {
        rebound=false;
        beacon.IsVisible=false;
        foreach(var p in panels) p.Brush=glass;
        Log("startup: plain backdrop before pane show");
    }
    void ScheduleFirstFrame(bool hiddenCheck=false) {
        firstFrame=new Timer {Interval=180};
        firstFrame.Tick+=delegate {
            if(target==null || (!hiddenCheck && (!Visible || !pane.Visible || WindowState==FormWindowState.Minimized))) return;
            firstFrame.Stop();
            if(!hiddenCheck) AlignPane();
            RebindFrame();
        };
        firstFrame.Start();
    }
    void RebindFrame() {
        // Bind the current selection, never change direction, chart or input focus.
        if(chart==3) ShowOverview(true);
        else SelectInterlace(mode);
        rebound=true;
        beacon.IsVisible=true;
        Invalidate();
        Log("startup: rebound chart="+chart+" dir="+direction+" pane="+pane.Bounds+
            " visible="+pane.Visible+" DwmFlush="+DwmFlush()+"; pixel inspection required");
    }
    void ReleaseFirstFrame() {
        if(firstFrame!=null) { firstFrame.Stop(); firstFrame.Dispose(); }
        if(beacon!=null) beacon.Dispose();
        if(beaconInk!=null) beaconInk.Dispose();
    }
    void CheckDiagnostic() {
        if(nested.Count!=10 || chart!=3) throw new Exception("Stages incomplete");
        PrepareFirstFrame();
        foreach(var p in panels) if(p.Brush!=glass) throw new Exception("Initial binding");
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        ScheduleFirstFrame(true);
        while(!rebound && elapsed.ElapsedMilliseconds<2000) {
            Application.DoEvents();
            System.Threading.Thread.Sleep(5);
        }
        if(firstFrame.Enabled || pane.Visible || Visible) throw new Exception("Timer state mismatch");
        Log("hidden timer elapsed ms="+elapsed.ElapsedMilliseconds);
        if(!beacon.IsVisible || !rebound) throw new Exception("Missing startup marker");
        for(int i=0;i<panels.Length;i++) if(panels[i].Brush!=variants[direction,i])
            throw new Exception("First frame brush mismatch");
        Log("PASS hidden plain-to-effect transition; visible first presentation unverified");
        int total=0;
        for(int i=0;i<knots.Length;i++) total+=Rise(i);
        if(total!=127) throw new Exception("Alpha prediction changed");
        for(int v=0;v<256;v++) {
            int deduction=0;
            for(int i=0;i<knots.Length;i++) if(v>=knots[i]) deduction+=Rise(i);
            double raw=Math.Max(0,v-deduction);
            if(Math.Abs(raw-OriginalTerm(v,2))>.0001 ||
                Math.Abs(raw*255/(255-total)*DifferenceAlpha-raw)>.0001)
                throw new Exception("Stage reference mismatch");
        }
        Log("PASS 256 CPU reference levels. Gray 96 even/odd: B 44/0, C 52/96, D even ~148, E/F even ~96");
    }
}
