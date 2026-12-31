using System;
using System.Drawing;
using System.Numerics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WC=Windows.UI.Color;
using static System.Math;

static class DesktopEntry {
    [STAThread] public static int Main(string[] args) {
        return Probe.DesktopMain(Array.IndexOf(args,"--check")>=0);
    }
}
partial class Probe {
    const int Tile=96, Pad=16, Directions=16;
    const int PassStyle=0x20|0x08000000|0x80|0x00200000; // transparent, no activate, tool, no redirection
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point pt);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    sealed class LensPane : Form {
        public LensPane() {
            AutoScaleMode=AutoScaleMode.None; ShowInTaskbar=false;
            FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.Manual;
            ClientSize=new Size(Tile,Tile); Text="液态玻璃指针";
        }
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {
            get { var cp=base.CreateParams; cp.ExStyle|=PassStyle; return cp; }
        }
        protected override void WndProc(ref Message m) {
            if(m.Msg==0x84){m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;} // MA_NOACTIVATE
            base.WndProc(ref m);
        }
    }
    // Only construct the desktop renderer. Do not initialize any probe controls.
    Probe(LensPane overlay) { pane=overlay; diagnose=true; }
    readonly CompositionEffectBrush[] optical=new CompositionEffectBrush[4];
    readonly List<IDisposable> assets=new List<IDisposable>();
    readonly List<IDisposable> geometry=new List<IDisposable>();
    ContainerVisual lensRoot,refraction;
    int lensSize=32, lightIndex=10;
    bool useOptics=true,paused,ready;
    Point? lastPointer;
    T Track<T>(T item) where T:IDisposable {assets.Add(item);return item;}
    T Part<T>(T item) where T:IDisposable {geometry.Add(item);return item;}
    static void ClearResources(List<IDisposable> owned) {
        for(int i=owned.Count-1;i>=0;i--) owned[i].Dispose();
        owned.Clear();
    }
    void CreateAxis(bool vertical) {
        // The blur is isotropic. Rotate only the four-phase tag field for top/bottom edges.
        var tags=Track(compositor.CreateContainerVisual());tags.Size=new Vector2(Tile,Tile);
        var inks=new CompositionColorBrush[4];
        for(int k=0;k<4;k++)inks[k]=Track(compositor.CreateColorBrush(WC.FromArgb(255,
            (byte)(k==0?255:0),(byte)(k==1?255:0),(byte)(k==2?255:0))));
        for(int i=0;i<Tile;i++) {
            var stripe=Track(compositor.CreateSpriteVisual());
            stripe.Size=vertical?new Vector2(Tile,1):new Vector2(1,Tile);
            stripe.Offset=vertical?new Vector3(0,i,0):new Vector3(i,0,0);
            stripe.Brush=inks[i%4];tags.Children.InsertAtTop(stripe);
        }
        var map=Track(compositor.CreateVisualSurface());
        map.SourceVisual=tags;map.SourceSize=tags.Size;
        tagBrush=Track(compositor.CreateSurfaceBrush(map));
        tagBrush.BitmapInterpolationMode=CompositionBitmapInterpolationMode.NearestNeighbor;
        tagBrush.Stretch=CompositionStretch.None;
        for(int d=0;d<2;d++){
            int k=(vertical?2:0)+d;
            optical[k]=CompileInterlace(d,.62f,66f/255,20,-2,4);
            if(optical[k]==null) useOptics=false;
        }
    }
    void StartLens(){
        compositor=new Compositor();
        IntPtr ptr;
        ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(pane.Handle,false,out ptr);
        try{target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr);}
        finally{Marshal.Release(ptr);}
        glass=Track(compositor.CreateBackdropBrush());
        wideBackground=Track(compositor.CreateBackdropBrush());
        direct=Track(compositor.CreateBackdropBrush());
        CreateAxis(false);CreateAxis(true);
        InitTextures();BuildLens(32);
    }
    static int Axis(LensPreview.Ray r){
        if(Abs(r.nx)>=Abs(r.ny))return r.nx<0?0:1;
        return r.ny<0?2:3;
    }
    // The approved shader is affine in the background color. Recover source-over RGBA
    // from its black and white endpoints, without reading any pixels from the desktop.
    static WC Tint(LensPreview.Ray r,int size,int light) {
        double angle=light*2*PI/Directions;
        double x=Cos(angle),y=Sin(angle);
        int lo=LensPreview.Shade(r,size,x,y,0,0);
        int hi=LensPreview.Shade(r,size,x,y,0xffffff,0xffffff);
        int alpha=255-(((hi&255)-(lo&255))+(((hi>>8)&255)-((lo>>8)&255))+(((hi>>16)&255)-((lo>>16)&255))+1)/3;
        if(alpha<=1)return WC.FromArgb(0,0,0,0);
        return WC.FromArgb((byte)alpha,Channel(lo>>16,alpha),Channel(lo>>8,alpha),Channel(lo,alpha));
    }
    static byte Channel(int c,int a){return (byte)Min(255,((c&255)*255+a/2)/a);}
    void ChangeLight(int next){
        if(next==lightIndex)return;
        skin.Brush=lights[next];
        lightIndex=next;
    }
    readonly int[] edgeCounts=new int[4];
    void BuildLens(int size){
        if(target.Root!=null)target.Root=null;
        ClearResources(geometry);Array.Clear(edgeCounts,0,4);
        lensSize=size;
        lensRoot=Part(compositor.CreateContainerVisual());lensRoot.Size=new Vector2(Tile,Tile);
        refraction=Part(compositor.CreateContainerVisual());refraction.Size=lensRoot.Size;
        lensRoot.Children.InsertAtTop(refraction);
        int[,] region=new int[Tile,Tile];
        foreach(var r in LensPreview.Shape(size)) {
            int x=Pad+r.x,y=Pad+r.y;
            if(x<0 || x>=Tile || y<0 || y>=Tile)throw new Exception("Geometry outside lens tile");
            if(r.d>=0) {
                int opacity=(int)Round(4*LensPreview.Profile(r.d,size));
                if(opacity>0){int axis=Axis(r);region[x,y]=4*(opacity-1)+axis+1;edgeCounts[axis]++;}
            }
        }
        CacheLighting();MaskEdges(region);
        lensRoot.IsVisible=!paused;refraction.IsVisible=ready && useOptics;
        target.Root=lensRoot;
        Log("desktop size="+size+" edge counts L/R/U/D="+string.Join(",",edgeCounts)+" masks=4 frames="+lights.Length);
    }
    static Point Placement(Point cursor,Rectangle monitor,int size) {
        int x=cursor.X+36, y=cursor.Y;
        if(x+size+9>monitor.Right)x=cursor.X-(Tile-Pad+8);
        y=Max(monitor.Top+5,Min(y,monitor.Bottom-size-10));
        return new Point(x-Pad,y-Pad);
    }
    void Follow(bool force=false){
        Point now;
        if(paused || !GetCursorPos(out now))return;
        if(!force && lastPointer.HasValue && lastPointer.Value==now){UpdateGlint();return;}
        var prev=lastPointer;
        lastPointer=now;
        if(!monitorBounds.Contains(now) || force)monitorBounds=Screen.FromPoint(now).Bounds;
        var pt=Placement(now,monitorBounds,lensSize);
        // Apply position before any lighting work. Never change focus or stacking order.
        if(!SetWindowPos(pane.Handle,IntPtr.Zero,pt.X,pt.Y,0,0,0x1|0x4|0x10|0x200))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        movedFrames++;
        if(prev.HasValue && prev.Value!=now){
            var old=prev.Value;
            int next=(int)Round(Atan2(now.Y-old.Y,now.X-old.X)*Directions/(2*PI));
            queuedLight=(next+Directions)%Directions;
        }
        UpdateGlint();
    }
    Rectangle monitorBounds;
    int queuedLight=10;
    long lastGlint,movedFrames;
    void UpdateGlint(){
        if(queuedLight==lightIndex)return;
        long now=System.Diagnostics.Stopwatch.GetTimestamp();
        if(now-lastGlint<System.Diagnostics.Stopwatch.Frequency/60)return;
        ChangeLight(queuedLight);lastGlint=now;
    }
    void EnableRefraction(){
        ready=true;
        refraction.IsVisible=useOptics;
        Log("desktop composition ready; E="+useOptics+" sync="+DwmFlush()+"; visible result unverified");
    }
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    static Icon LensIcon(){
        using(var bitmap=new Bitmap(32,32)){
            using(var g=Graphics.FromImage(bitmap)){
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var fill=new System.Drawing.Drawing2D.LinearGradientBrush(
                    new Point(0,0),new Point(31,31),Color.FromArgb(39,201,213),Color.FromArgb(47,60,176)))
                    g.FillEllipse(fill,0,0,32,32);
                Point[] points={new Point(7,5),new Point(26,18),new Point(17,19),new Point(13,26)};
                g.FillPolygon(Brushes.White,points);
                g.DrawPolygon(Pens.MidnightBlue,points);
            }
            var h=bitmap.GetHicon();
            try{using(var temp=Icon.FromHandle(h))return (Icon)temp.Clone();}
            finally{DestroyIcon(h);}
        }
    }
    void RunLens(){
        using(var symbol=LensIcon())
        using(var menu=new ContextMenuStrip())
        using(var icon=new NotifyIcon())
        using(var follow=new FramePulse(delegate{Follow();}))
        using(var delay=new Timer {Interval=180}) {
            icon.Icon=symbol;icon.Text="液态玻璃指针 · 右键设置";icon.ContextMenuStrip=menu;
            var togglePause=new ToolStripMenuItem("暂停显示");
            Action pause=delegate{
                paused=!paused;togglePause.Text=paused?"恢复显示":"暂停显示";
                follow.Paused=paused;
                if(!paused)Follow(true);
                lensRoot.IsVisible=!paused;
            };
            togglePause.Click+=delegate{pause();};menu.Items.Add(togglePause);
            icon.DoubleClick+=delegate{pause();};
            menu.Items.Add(new ToolStripSeparator());
            var choices=new List<ToolStripMenuItem>();
            foreach(int size in new[]{32,48,64}){
                int s=size;var item=new ToolStripMenuItem(s+" px"){Checked=lensSize==s};
                item.Click+=delegate{
                    if(lensSize!=s){BuildLens(s);Follow(true);}
                    foreach(var other in choices)other.Checked=other==item;
                };
                menu.Items.Add(item);choices.Add(item);
            }
            menu.Items.Add(new ToolStripSeparator());
            var optics=new ToolStripMenuItem(useOptics?"E 档折射":"折射不可用 · 仅显示玻璃"){Checked=useOptics,Enabled=useOptics};
            optics.Click+=delegate{useOptics=!useOptics;optics.Checked=useOptics;refraction.IsVisible=ready && useOptics;};
            menu.Items.Add(optics);
            menu.Items.Add("退出玻璃指针",null,delegate{pane.Close();});

            delay.Tick+=delegate{delay.Stop();EnableRefraction();};
            pane.Shown+=delegate{Follow(true);delay.Start();};
            pane.FormClosing+=delegate{
                follow.Stop();delay.Stop();icon.Visible=false;
                if(target!=null)target.Root=null;
            };
            Follow(true);
            icon.Visible=true;
            try{pane.Show();follow.Run();}
            finally{follow.Stop();delay.Stop();icon.Visible=false;Log("moves="+movedFrames+" "+follow.Stats());}
        }
    }
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int DesktopStyle(IntPtr hwnd,int index);
    void CheckLens(){
        using(var symbol=LensIcon())if(symbol.Width!=32)throw new Exception("Tray icon");
        if(pane.ClientSize!=new Size(Tile,Tile))throw new Exception("Tile size");
        int ex=DesktopStyle(pane.Handle,-20);
        if((ex&PassStyle)!=PassStyle || (ex&8)!=0 || pane.Visible || Visible)
            throw new Exception("Unexpected overlay style 0x"+ex.ToString("X"));
        if(!useOptics || nested.Count!=4 || Array.Exists(optical,b=>b==null))throw new Exception("Missing E brushes");
        Log("PASS four E brushes + inner layers; no activation or topmost style; hidden");
        EnableRefraction();
        foreach(int s in new[]{32,48,64,32}){
            if(s!=lensSize)BuildLens(s);
            if(Array.Exists(edgeCounts,v=>v==0) || Array.Exists(lights,b=>b==null))throw new Exception("Incomplete shape");
            if(refraction.Children.Count!=4 || lensRoot.Children.Count!=2)throw new Exception("Layer count");
            for(int angle=0;angle<Directions;angle++){
                ChangeLight(angle);
                if(skin.Brush!=lights[angle])throw new Exception("Coating selection failed");
            }
            foreach(var bounds in new[]{new Rectangle(-1920,0,1920,1080),new Rectangle(0,0,2560,1440)}){
                foreach(int x in new[]{bounds.Left,bounds.Right-1,bounds.Left+990})
                foreach(int y in new[]{bounds.Top,bounds.Bottom-1}){
                    var tip=new Point(x,y);var pos=Placement(tip,bounds,s);
                    if(new Rectangle(pos,new Size(Tile,Tile)).Contains(tip) ||
                        !bounds.Contains(new Rectangle(pos.X+Pad,pos.Y+Pad,s,s)))
                        throw new Exception("Overlay would cover system pointer or clip arrow");
                }
            }
            refraction.IsVisible=false;lensRoot.IsVisible=false;
            Application.DoEvents();Marshal.ThrowExceptionForHR(DwmFlush());
            refraction.IsVisible=true;lensRoot.IsVisible=true;
            Application.DoEvents();Marshal.ThrowExceptionForHR(DwmFlush());
            if(target.Root!=lensRoot || pane.Visible || !refraction.IsVisible)throw new Exception("Binding failed");
        }
        MeasureDispatch();
        Log("PASS hidden sizes/directions/placement/visibility; no real input or desktop capture");
    }
    void StopLens(){
        if(target!=null && pane.IsHandleCreated)target.Root=null;
        ClearResources(geometry);
        foreach(var b in optical)if(b!=null)b.Dispose();
        foreach(var b in nested)b.Dispose();
        ClearResources(assets);
        if(target!=null)target.Dispose();
        ReleaseTextures();
        if(compositor!=null)compositor.Dispose();
    }
    internal static int DesktopMain(bool checkOnly) {
        bool created;
        using(var gate=new System.Threading.Mutex(false,checkOnly?null:@"Local\LiquidCursor.Desktop.Prototype",out created)){
        if(!checkOnly && !created)return 0;
        try{
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Options{size=12,thread=2,apartment=2},out queue));
            try{
                using(var window=new LensPane())
                using(var p=new Probe(window)){
                    try{p.StartLens();if(checkOnly)p.CheckLens();else p.RunLens();}
                    finally{p.StopLens();}
                }
            }finally{ShutdownQueue();}
            return 0;
        }catch(Exception e){Log("FAIL desktop: "+e);return 1;}
        }
    }
}
