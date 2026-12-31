using System;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Windows.UI.Composition;

partial class Probe {
    ContainerVisual sourceGroup;
    SpriteVisual destination;
    CompositionVisualSurface relaySurface;
    CompositionSurfaceBrush copyBrush;
    static readonly SolidBrush BaseBlue=new SolidBrush(Color.FromArgb(37,73,126));
    static readonly string[] relayModes={"仅看底图","只看反色源","副本  0 px","副本  +13 px"};
    static readonly string[] relayHints={
        "左侧有原图，右侧应为纯蓝。两个区域的底图互不相同。",
        "左侧应有反色文字与彩线。右侧应保持纯蓝。",
        "检查右侧是否同步显示左侧的反色文字、彩线和绿色刻度。",
        "右侧边框不动。对比 0 px，文字、彩线和刻度应一起向右移动。"
    };

    void InitRelay(ContainerVisual root) {
        inverse=BuildEffect(false,glass);
        surface.Brush=inverse;
        sourceGroup=compositor.CreateContainerVisual();
        sourceGroup.Size=surface.Size;
        sourceGroup.Children.InsertAtBottom(surface);
        // These ticks are the only graphics drawn directly into the source group.
        // They may survive redirection even when the external backdrop does not.
        var ink=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255,0,224,180));
        for(int i=0;i<5;i++){
            var tick=compositor.CreateSpriteVisual();
            tick.Brush=ink;
            tick.Offset=new Vector3(40+13*i,0,0);
            tick.Size=new Vector2(i==0?5:2,i==0?18:9);
            sourceGroup.Children.InsertAtTop(tick);
        }
        root.Children.InsertAtBottom(sourceGroup);
        destination=compositor.CreateSpriteVisual();
        destination.Size=surface.Size;
        destination.Offset=new Vector3(368,0,0);
        root.Children.InsertAtTop(destination);
        Log("round 3: independent source and destination; two HWND="+(Handle!=pane.Handle));
        TryRelay(2);
    }

    void SetRelay(int selected) {
        error=null;
        mode=selected;
        Log("mode="+relayModes[mode]);
        if(selected<2) {
            destination.Brush=null;
            if(relaySurface!=null) relaySurface.SourceVisual=null;
            sourceGroup.IsVisible=selected==1;
            return;
        }
        sourceGroup.IsVisible=true;
        if(relaySurface==null) {
            relaySurface=compositor.CreateVisualSurface();
            relaySurface.SourceSize=surface.Size;
            relaySurface.SourceOffset=Vector2.Zero;
        }
        relaySurface.SourceVisual=sourceGroup;
        if(copyBrush==null) {
            copyBrush=compositor.CreateSurfaceBrush(relaySurface);
            copyBrush.Stretch=CompositionStretch.None;
            copyBrush.HorizontalAlignmentRatio=0;
            copyBrush.VerticalAlignmentRatio=0;
            copyBrush.BitmapInterpolationMode=CompositionBitmapInterpolationMode.NearestNeighbor;
        }
        copyBrush.Offset=new Vector2(selected==3?ProbeEffect.Shift:0,0);
        destination.Brush=copyBrush;
        Log("source="+relaySurface.SourceSize+" frame="+destination.Offset+" offset="+copyBrush.Offset);
    }
    void TryRelay(int selected) {
        try { SetRelay(selected); }
        catch(Exception ex) {
            Log("FAIL "+ex);
            destination.Brush=null;
            error="转绘失败  0x"+ex.HResult.ToString("X8")+"    请查看 out 目录的最新日志";
        }
    }
    void ReleaseRelay() {
        destination.Brush=null;
        if(relaySurface!=null) relaySurface.SourceVisual=null;
        destination.Dispose();
        if(copyBrush!=null) copyBrush.Dispose();
        if(relaySurface!=null) relaySurface.Dispose();
        sourceGroup.Dispose();
    }
    void RelayClick(Point point) {
        for(int i=0;i<4;i++) if(Tab(i).Contains(point)) TryRelay(i);
        if(toggle.Contains(point)) running=!running;
        if(motion.Contains(point)) { running=false; phase=(phase+1)%128; }
        Log("scroll="+running+" phase="+phase);
        Invalidate();
    }
    static void RelayBackground(Graphics g,int frame) {
        Pattern(g,46,116,frame);
        g.FillRectangle(BaseBlue,414,116,320,260);
    }
    void PaintRelay(Graphics g) {
        LabelAt(g,"03    /    独立图层转绘与位移",42,17,24,Brushes.White,true);
        LabelAt(g,"反色文字来自后窗，绿色刻度由前窗绘制。仅有刻度移动不算通过。",44,54,15,Muted);
        LabelAt(g,"A    源区",43,84,16,Mint,true);
        LabelAt(g,"B    副本区    /    蓝色底图",411,84,16,Mint,true);
        RelayBackground(g,phase);
        foreach(int left in new int[]{46,414}) {
            g.DrawRectangle(Pens.SlateGray,left-1,115,321,261);
            // A stationary ruler outside the composition window, spaced 13 px.
            for(int i=0;i<=5;i++) g.FillRectangle(Mint,left+40+13*i,378,i==0?5:2,8);
        }
        for(int i=0;i<4;i++) {
            Rectangle tab=Tab(i);
            g.FillRectangle(mode==i?Mint:Brushes.White,tab);
            LabelAt(g,relayModes[i],tab.X+27,404,16,Brushes.Black,true);
        }
        LabelAt(g,error??relayHints[mode],43,445,15,error==null?Muted:Brushes.Salmon,true);
        g.FillRectangle(Mint,toggle);
        g.FillRectangle(Brushes.White,motion);
        LabelAt(g,running?"暂停滚动":"继续滚动",82,486,16,Brushes.Black,true);
        LabelAt(g,"单步前进",234,486,16,Brushes.Black,true);
        LabelAt(g,"下方固定刻度间距 13 px    /    "+phase.ToString("D3"),410,486,15,Muted);
    }
    void CheckRelay() {
        if(error!=null) throw new Exception(error);
        using(var bitmap=new Bitmap(W,H))
        using(var g=Graphics.FromImage(bitmap)) {
            foreach(int frame in new int[]{0,1,31,127}) {
                RelayBackground(g,frame);
                for(int y=116;y<376;y++)
                    for(int x=414;x<734;x++)
                        if(bitmap.GetPixel(x,y).ToArgb()!=BaseBlue.Color.ToArgb())
                            throw new Exception("Destination underlay is not uniform");
                if(bitmap.GetPixel(46+53+frame,130+116).ToArgb()!=Color.OrangeRed.ToArgb())
                    throw new Exception("Moving reference missing");
            }
        }
        Log("PASS underlays: 332800 blue pixels and moving source markers");
        foreach(int i in new int[]{0,1,2,3,2,0,3,1,2}) {
            SetRelay(i);
            Application.DoEvents();
            Marshal.ThrowExceptionForHR(DwmFlush());
            if(sourceGroup.IsVisible!=(i!=0) || destination.Offset!=new Vector3(368,0,0)
                || sourceGroup.Offset!=Vector3.Zero || sourceGroup.Size!=destination.Size
                || (destination.Brush!=null)!=(i>=2) || (relaySurface.SourceVisual!=null)!=(i>=2))
                throw new Exception("Relay geometry or binding mismatch");
            if(i>=2 && (copyBrush.Offset!=new Vector2(i==3?13:0,0)
                || relaySurface.SourceVisual!=sourceGroup || copyBrush.Surface!=relaySurface
                || destination.Brush!=copyBrush || surface.Brush!=inverse))
                throw new Exception("Relay offset or source mismatch");
        }
        Log("PASS nine state transitions; composition output requires visual inspection");
    }
}
