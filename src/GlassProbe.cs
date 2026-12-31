using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Numerics;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

[ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDesktopInterop {
    void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
}

partial class Probe : Form {
    [StructLayout(LayoutKind.Sequential)]
    struct Options { public int size, thread, apartment; }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(Options options, out IntPtr controller);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
    static IntPtr queue;
    Compositor compositor;
    DesktopWindowTarget target;
    SpriteVisual surface;
    CompositionBackdropBrush glass,host;
    CompositionEffectBrush inverse,shift;
    int mode;
    string error;
    static readonly string[] modes={"普通画刷","局部反色","右移 13 px","旧版磨砂"};
    Form pane;
    const int W=780,H=544;
    static readonly string log = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"probe-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".log");
    static void Log(string line) { File.AppendAllText(log,line+Environment.NewLine); }
    protected override bool ShowWithoutActivation { get { return true; } }
    class Pane : Form {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p=base.CreateParams; p.ExStyle |= 0x00200000 | 0x08000000 | 0x80; return p; }
        }
    }
    readonly bool relay, diffusion, weighted, sharpen, packed, channels, interlace, grayProbe, tuning;
    public Probe(bool relay, bool diffusion, bool weighted, bool sharpen,bool packed,bool channels,bool interlace,bool grayProbe,int tuningRound) {
        this.relay=relay; this.diffusion=diffusion;
        this.weighted=weighted;
        this.sharpen=sharpen;
        this.packed=packed;
        this.channels=channels; this.interlace=interlace; this.grayProbe=grayProbe; tuning=tuningRound>=12;
        fineScan=tuningRound==13;
        diagnose=tuningRound==16;
        nonlinear=tuningRound>=15;
        compensate=tuningRound>=14;
        tuningCases=diagnose?diagnosticCases:nonlinear?curveCases:compensate?correctionCases:fineScan?scanCases:baselineCases;
        panels=new SpriteVisual[tuningCases.Length];
        variants=new CompositionEffectBrush[2,tuning?tuningCases.Length:3];
        Text=diagnose?"液态玻璃   /   16   补偿分步验证":nonlinear?"液态玻璃   /   15   分段亮度补偿":compensate?"液态玻璃   /   14   奇偶列亮度补偿":fineScan?"液态玻璃   /   13   半像素折射精细扫描":tuning?"液态玻璃   /   12   半像素折射对照":grayProbe?"液态玻璃   /   11   灰阶竖纹验证":interlace?"液态玻璃   /   10   交错采样验证":channels?"液态玻璃   /   09   RG 双路锐化":weighted?"液态玻璃   /   06   单路加权验证":diffusion?"液态玻璃   /   04   定向像素偏移":relay?"液态玻璃   /   03   独立图层转绘验证":"液态玻璃   /   02   画刷与像素位移验证";
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        AutoScaleMode=AutoScaleMode.None;
        ClientSize=new Size(W,H);
        StartPosition=FormStartPosition.Manual;
        var area=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(area.Left+Math.Max(0,(area.Width-Width)/2),area.Top+Math.Max(0,(area.Height-Height)/2));
        DoubleBuffered=true;
        BackColor=Color.FromArgb(18,25,36);
        pane=new Pane { FormBorderStyle=FormBorderStyle.None, ShowInTaskbar=false,
            StartPosition=FormStartPosition.Manual, AutoScaleMode=AutoScaleMode.None, Size=new Size(relay?688:320,260) };
        pane.Owner=this;
        Move += delegate { AlignPane(); };
    }
    void AlignPane(){
        if(IsHandleCreated && WindowState!=FormWindowState.Minimized)
            pane.Location=PointToScreen(new Point(relay?46:414,116));
    }
    void InitGlass() {
        AlignPane();
        compositor=new Compositor();
        IntPtr ptr;
        ((IDesktopInterop)(object)compositor).CreateDesktopWindowTarget(pane.Handle,false,out ptr);
        try { target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(ptr); }
        finally { Marshal.Release(ptr); }
        var root=compositor.CreateContainerVisual();
        root.Size=new Vector2(pane.Width,260);
        surface=compositor.CreateSpriteVisual();
        surface.Size=new Vector2(320,260);
        glass=compositor.CreateBackdropBrush();
        surface.Brush=glass;
        if(weighted) { InitWeighted(root); target.Root=root; return; }
        if(diffusion) { InitDiffusion(root); target.Root=root; return; }
        if(relay) {
            InitRelay(root);
            target.Root=root;
            return;
        }
        root.Children.InsertAtBottom(surface);
        // Independent fiducial: presence confirms composition, not background fidelity.
        var marker=compositor.CreateSpriteVisual();
        marker.Size=new Vector2(12,12);
        marker.Brush=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255,0,224,180));
        root.Children.InsertAtTop(marker);
        target.Root=root;
        Log("distinct HWND="+(Handle!=pane.Handle)+"; CreateBackdropBrush; root="+target.Root.Size);
    }
    CompositionEffectBrush BuildEffect(bool move,CompositionBrush source) {
        using(var factory=compositor.CreateEffectFactory(new ProbeEffect(move))) {
            if(factory.ExtendedError!=null) throw factory.ExtendedError;
            Log("factory OK: "+(move?"translation":"invert")+" input="+source.GetType().Name);
            var brush=factory.CreateBrush();
            try { brush.SetSourceParameter("Background",source); }
            catch { brush.Dispose(); throw; }
            return brush;
        }
    }
    void SelectMode(int selected) {
        int enabled=selected==3?1:0;
        surface.Brush=null;
        surface.Clip=null;
        if(mode==3 || enabled==1)
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(pane.Handle,17,ref enabled,4));
        mode=selected;
        error=null;
        Log("mode="+modes[mode]+" host="+enabled);
        if(mode==3) {
            if(host==null) host=compositor.CreateHostBackdropBrush();
            surface.Brush=host;
        } else if(mode==1) {
            if(inverse==null) inverse=BuildEffect(false,glass);
            surface.Clip=compositor.CreateInsetClip(40,16,40,24);
            surface.Brush=inverse;
        } else if(mode==2) {
            if(shift==null) shift=BuildEffect(true,glass);
            surface.Clip=compositor.CreateInsetClip(24,136,24,108);
            surface.Brush=shift;
        } else surface.Brush=glass;
        Log("bound="+surface.Brush.GetType().Name);
    }
    bool CheckModes() {
        bool failed=false;
        using(var solid=compositor.CreateColorBrush(Windows.UI.Color.FromArgb(255,40,110,220)))
        using(var control=BuildEffect(true,solid)) {
            surface.Brush=control;
            Application.DoEvents();
            Marshal.ThrowExceptionForHR(DwmFlush());
            surface.Brush=null;
            Log("PASS control: same 13 px transform bound to color brush");
        }
        foreach(int i in new int[]{0,1,2,3,0}) {
            try {
                SelectMode(i);
                Application.DoEvents();
                Marshal.ThrowExceptionForHR(DwmFlush());
                if(surface.Brush==null || (surface.Clip!=null)!=(i==1 || i==2)) throw new Exception("brush/clip mismatch");
            } catch(Exception e) { Log("FAIL 0x"+e.HResult.ToString("X8")+" "+e); failed=true; }
        }
        Log(failed?"FAIL mode check; see failed binding above":"PASS hidden mode switches");
        return !failed;
    }
    readonly Timer clock=new Timer { Interval=40 };
    int phase;
    bool running=true;
    static readonly Rectangle toggle=new Rectangle(46,477,140,40);
    static readonly Rectangle motion=new Rectangle(198,477,140,40);
    static Rectangle Tab(int index) { return new Rectangle(46+174*index,393,166,44); }
    static readonly SolidBrush Mint=new SolidBrush(Color.FromArgb(0,224,180));
    static readonly SolidBrush Muted=new SolidBrush(Color.FromArgb(179,196,215));
    void SetupControls() {
        clock.Tick+=delegate {
            if(!running || WindowState==FormWindowState.Minimized) return;
            phase=(phase+1)%128;
            Invalidate(new Rectangle(46,116,relay?320:688,260));
            if(weighted) Invalidate(new Rectangle(520,477,215,42));
        };
        Shown+=delegate {
            AlignPane();
            if(diagnose) PrepareFirstFrame();
            pane.Show(this); Invalidate(); clock.Start();
            if(diagnose) ScheduleFirstFrame();
            Log("visible pair; user inspection required");
        };
        FormClosed+=delegate {clock.Dispose();};
        MouseClick+=delegate(object sender,MouseEventArgs e) {
            if(e.Button!=MouseButtons.Left) return;
            if(weighted) { WeightClick(e.Location); return; }
            if(diffusion) { DiffusionClick(e.Location); return; }
            if(relay) { RelayClick(e.Location); return; }
            for(int i=0;i<modes.Length;i++) {
                if(!Tab(i).Contains(e.Location)) continue;
                try {
                    SelectMode(i);
                    if(!pane.Visible){ AlignPane(); pane.Show(this); }
                } catch(Exception ex) {
                    Log("FAIL 0x"+ex.HResult.ToString("X8")+" "+ex);
                    error="不可用  0x"+ex.HResult.ToString("X8")+"    已关闭画刷，右侧显示原图";
                    pane.Hide();
                }
            }
            if(toggle.Contains(e.Location)){
                if(pane.Visible) pane.Hide(); else if(error==null) { AlignPane(); pane.Show(this); }
                Log("brush window visible="+pane.Visible);
            } else if(motion.Contains(e.Location)) {
                running=!running; Log("scroll="+running+"; phase="+phase);
            }
            Invalidate();
        };
    }
    static void LabelAt(Graphics g,string s,int x,int y,float size,Brush ink,bool bold=false) {
        using(var f=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
            g.DrawString(s,f,ink,x,y);
    }
    static void Pattern(Graphics g,int x,int y,int shift) {
        var state=g.Save();
        g.TranslateTransform(x,y);
        g.SetClip(new Rectangle(0,0,320,260),System.Drawing.Drawing2D.CombineMode.Intersect);
        g.FillRectangle(Brushes.White,0,0,320,260);
        int top=20;
        foreach(int width in new int[]{2,4,8,16}) {
            for(int i=shift%(2*width)-2*width;i<320;i+=2*width)
                g.FillRectangle(Brushes.Black,i,top,width,30);
            top+=36;
        }
        // Non-periodic vertical reference through the horizontal test strip.
        g.FillRectangle(Brushes.OrangeRed,53+shift,111,5,59);
        g.FillRectangle(Brushes.DodgerBlue,64+shift,121,2,49);
        LabelAt(g,"液态玻璃   Aa  0123456789",14+shift/4,169,20,Brushes.Black,true);
        LabelAt(g,"细节测试   |   Windows   11",14,207,14,Brushes.Black);
        g.FillRectangle(Brushes.Black,0,240,320,20);
        g.Restore(state);
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics;

        if(weighted) { PaintWeighted(g); return; }
        if(diffusion) { PaintDiffusion(g); return; }
        if(relay) { PaintRelay(g); return; }
        LabelAt(g,"02    /    跨窗口画刷与像素位移",42,20,24,Brushes.White,true);
        LabelAt(g,"比较两侧条纹和文字。右侧测试区内的绿色方块表示合成层已开启。",44,58,15,Muted);
        LabelAt(g,"原图",43,87,16,Mint,true);
        LabelAt(g,pane.Visible?modes[mode]:"原图    ·    画刷已关闭",411,87,15,Mint,true);
        Pattern(g,46,116,phase);
        Pattern(g,414,116,phase);
        for(int i=0;i<modes.Length;i++) {
            Rectangle tab=Tab(i);
            g.FillRectangle(mode==i?Mint:Brushes.White,tab);
            LabelAt(g,modes[i],tab.X+35,404,16,Brushes.Black,true);
        }
        string[] hints={"检查细线和小字能否看清。","中间区域应黑白互换，彩线也应变色。","彩线中间一段应向右错开 13 像素。","第一轮使用的 Host 画刷。"};
        LabelAt(g,error??hints[mode],43,444,15,error==null?Muted:Brushes.Salmon,true);
        g.FillRectangle(error==null?Mint:Muted,toggle);
        g.FillRectangle(Brushes.White,motion);
        LabelAt(g,error!=null?"请选择其他项":pane.Visible?"关闭画刷":"开启画刷",62,486,16,Brushes.Black,true);
        LabelAt(g,running?"暂停滚动":"继续滚动",234,486,16,Brushes.Black,true);
        LabelAt(g,"条纹宽度    2   /   4   /   8   /   16 px",410,487,15,Muted);
    }
    static void CheckPattern() {
        using(var bitmap=new Bitmap(780,500))
        using(var g=Graphics.FromImage(bitmap)) {
            foreach(int tick in new int[]{0,1,31,127}) {
                Pattern(g,46,116,tick);
                Pattern(g,414,116,tick);
                for(int y=116;y<376;y++)
                    for(int x=0;x<320;x++)
                        if(bitmap.GetPixel(46+x,y)!=bitmap.GetPixel(414+x,y))
                            throw new Exception("Pattern mismatch");
                for(int row=0;row<4;row++)
                    for(int x=0;x<320;x++){
                        if(row==3 && x>=53+tick && x<66+tick) continue;
                        int width=2<<row;
                        int expected=((x+128-tick)%(2*width)<width)?0:255;
                        if(bitmap.GetPixel(46+x,137+36*row).R!=expected) throw new Exception("Stripe width");
                    }
            }
        }
        Log("PASS source pattern: four phases, 332800 paired pixels; stripe widths 2/4/8/16");
    }
    void ReleaseTarget() {
        if(target==null) return;
        if(diagnose) ReleaseFirstFrame();
        target.Root=null;
        if(weighted) ReleaseWeighted();
        else if(diffusion) ReleaseDiffusion();
        if(relay) ReleaseRelay();
        target.Dispose();
        target=null;
        surface.Dispose();
        if(inverse!=null) inverse.Dispose();
        if(shift!=null) shift.Dispose();
        if(host!=null) host.Dispose();
        glass.Dispose();
        compositor.Dispose();
    }
    static void ShutdownQueue() {
        var controller=(Windows.System.DispatcherQueueController)Marshal.GetObjectForIUnknown(queue);
        Marshal.Release(queue);
        var close=controller.ShutdownQueueAsync();
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        while(close.Status==Windows.Foundation.AsyncStatus.Started && elapsed.ElapsedMilliseconds<2500) {
            Application.DoEvents();
            System.Threading.Thread.Sleep(1);
        }
        Log("queue shutdown="+close.Status);
        close.GetResults();
    }
    [STAThread] static int Main(string[] args) {
        try {
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Options{size=12,thread=2,apartment=2},out queue));
            int result=0;
            bool old2=Array.IndexOf(args,"--round2")>=0, old3=Array.IndexOf(args,"--round3")>=0;
            bool latest=!old2 && !old3 && Array.IndexOf(args,"--round4")<0 &&
                Array.IndexOf(args,"--round5")<0 && Array.IndexOf(args,"--full")<0;
            bool check=Array.IndexOf(args,"--check")>=0;
            bool old7=Array.IndexOf(args,"--round7")>=0;
            bool old8=Array.IndexOf(args,"--round8")>=0;
            bool packed=latest && !old7 && Array.IndexOf(args,"--round6")<0 && (check || !old8);
            bool channels=packed && !old8;
            bool tenth=channels && Array.IndexOf(args,"--round9")<0;
            bool eleventh=tenth && Array.IndexOf(args,"--round10")<0;
            int tuningRound=!eleventh || Array.IndexOf(args,"--round11")>=0 ? 0 :
                Array.IndexOf(args,"--round12")>=0 ? 12 : Array.IndexOf(args,"--round13")>=0 ? 13 :
                Array.IndexOf(args,"--round14")>=0 ? 14 : Array.IndexOf(args,"--round15")>=0 ? 15 : 16;
            using(var p=new Probe(old3,!latest && !old2 && !old3,latest,check && latest && old7,packed,channels,tenth,eleventh,tuningRound)) {
                p.InitGlass();
                if(check) {
                    if(p.interlace) { if(!p.CheckInterlace()) result=p.tuning?tuningRound:p.grayProbe?11:10; }
                    else if(p.packed) { if(!p.CheckPacked()) result=channels?9:8; }
                    else if(p.sharpen) { if(!p.CheckSharp()) result=7; }
                    else if(p.weighted) { if(!p.CheckWeighted()) result=6; }
                    else if(p.diffusion && Array.IndexOf(args,"--round4")<0 && Array.IndexOf(args,"--full")<0) {
                        if(!p.CheckMerge()) result=5;
                    }
                    else if(p.diffusion) { if(!p.CheckDiffusion(Array.IndexOf(args,"--full")>=0)) result=4; }
                    else if(p.relay) p.CheckRelay();
                    else { CheckPattern(); if(!p.CheckModes()) result=3; }
                    Application.DoEvents();
                    int flush=DwmFlush(); Log("hidden="+(!p.Visible && !p.pane.Visible)+"; DwmFlush="+flush); Marshal.ThrowExceptionForHR(flush);
                    if(p.Visible || p.pane.Visible || p.Handle==p.pane.Handle || p.surface.Brush==null) return 2;
                    Log("PASS initialization only");
                } else {
                    if(p.interlace) p.StartInterlace(); else if(channels) p.StartChannelComparison();
                    p.FormClosing+=delegate { p.ReleaseTarget(); }; p.SetupControls();
                    Application.Run(p);
                }
                p.ReleaseTarget();

                p.pane.Dispose();
            }
            ShutdownQueue(); Log("Shutdown complete"); return result;
        } catch(Exception e) { Log(e.ToString()); return 1; }
    }
}
