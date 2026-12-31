using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static partial class Observer {
    [StructLayout(LayoutKind.Sequential)]
    struct CursorInfo { internal int size,flags; internal IntPtr handle; internal Point pt; }
    [StructLayout(LayoutKind.Sequential)]
    struct GuiInfo {
        internal int size,flags;
        internal IntPtr active,focus,capture,menu,move,caret;
        internal Rectangle caretRect;
    }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
    [DllImport("user32.dll")] static extern IntPtr LoadCursorW(IntPtr instance,IntPtr id);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id,ref GuiInfo info);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    enum Shape { Arrow, Text, Resize, Hand, Busy, Move, Forbidden, Other, Hidden, Suppressed, Unknown }
    enum Decision { Candidate, Pending, Menu, MoveSize, Capture, Excluded, Self, Uncertain, Mismatch, NonArrow }
    static readonly uint self=(uint)Process.GetCurrentProcess().Id;
    static readonly IntPtr systemHand=LoadCursorW(IntPtr.Zero,new IntPtr(32649)); // IDC_HAND
    static readonly int ciSize=Marshal.SizeOf(typeof(CursorInfo)),guiSize=Marshal.SizeOf(typeof(GuiInfo));
    static Shape Identify(CursorInfo c){
        if((c.flags&2)!=0)return Shape.Suppressed;
        if(c.flags==0)return Shape.Hidden;
        IntPtr h=c.handle;
        if(c.flags!=1 || h==IntPtr.Zero)return Shape.Unknown;
        if(h==Cursors.Arrow.Handle)return Shape.Arrow;
        if(h==Cursors.IBeam.Handle)return Shape.Text;
        if(h==Cursors.SizeWE.Handle || h==Cursors.SizeNS.Handle || h==Cursors.SizeNESW.Handle || h==Cursors.SizeNWSE.Handle)return Shape.Resize;
        if(h==systemHand || h==Cursors.Hand.Handle)return Shape.Hand;
        if(h==Cursors.WaitCursor.Handle || h==Cursors.AppStarting.Handle)return Shape.Busy;
        if(h==Cursors.SizeAll.Handle)return Shape.Move;
        if(h==Cursors.No.Handle)return Shape.Forbidden;
        return Shape.Other;
    }
    [Flags] enum Difference { None=0, Process=1, Root=2, Thread=4, Active=8 }
    static Difference Compare(IntPtr fg,IntPtr active,IntPtr root,uint fgPid,uint hitPid,uint ft,uint ht){
        Difference d=Difference.None;
        if(fgPid!=hitPid)d|=Difference.Process;
        if(fg!=root)d|=Difference.Root;
        if(ft!=ht)d|=Difference.Thread;
        if(active!=fg)d|=Difference.Active;
        return d;
    }
    struct Sample {
        internal Shape shape;
        internal IntPtr root;
        internal uint pid;
        internal bool valid,menu,moving,capture;
        internal bool nativeMenu,classMenu,eventMenu,uiaMenu;
        internal Relax alternative;
        internal Difference difference;
        // GUITHREADINFO.flags in WinUser.h. Handle fields provide independent evidence.
        const int InMoveSize=0x02,InMenu=0x04,SystemMenu=0x08,PopupMenu=0x10;
        internal void Inspect(GuiInfo g){
            menu|=(g.flags&(InMenu|SystemMenu|PopupMenu))!=0 || g.menu!=IntPtr.Zero;
            moving|=(g.flags&InMoveSize)!=0 || g.move!=IntPtr.Zero;
            capture|=g.capture!=IntPtr.Zero;
        }
    }
    static Sample Read(){
        var c=new CursorInfo{size=ciSize};
        var s=new Sample{shape=Shape.Unknown};
        if(!GetCursorInfo(ref c))return s;
        s.shape=Identify(c);
        var fg=GetForegroundWindow();
        var hit=WindowFromPoint(c.pt);
        s.classMenu=MenuClass(hit);
        if(fg==IntPtr.Zero || hit==IntPtr.Zero)return s;
        s.root=GetAncestor(hit,2); // GA_ROOT
        if(hit!=s.root)s.classMenu|=MenuClass(s.root);
        uint fgPid;
        uint ft=GetWindowThreadProcessId(fg,out fgPid),ht=GetWindowThreadProcessId(hit,out s.pid);
        if(s.root==IntPtr.Zero || ft==0 || ht==0 || fgPid==0 || s.pid==0)return s;
        var g=new GuiInfo{size=guiSize};
        if(!GetGUIThreadInfo(ft,ref g))return s;
        s.Inspect(g);
        if(ht!=ft){
            var hover=new GuiInfo{size=guiSize};
            if(!GetGUIThreadInfo(ht,ref hover))return s;
            s.Inspect(hover);
        }
        s.difference=Compare(fg,g.active,s.root,fgPid,s.pid,ft,ht);
        s.valid=IsWindowVisible(s.root) && IsWindowEnabled(s.root) && IsWindowEnabled(hit)
            && !IsIconic(s.root) && GetForegroundWindow()==fg && GetAncestor(hit,2)==s.root;
        s.alternative=CheckWindow(s,fg,hit);
        return s;
    }

    sealed class Policy {
        IntPtr previous,excluded;
        uint previousPid;
        internal bool Blocked(Sample s){return armed || (HasExclusion && excluded==s.root);}
        internal bool armed;
        internal bool HasExclusion {get{return excluded!=IntPtr.Zero;}}
        internal void ResetConfirmation(){previous=IntPtr.Zero;}
        internal void Toggle(){
            if(HasExclusion){excluded=IntPtr.Zero;}
            else armed=!armed;
            previous=IntPtr.Zero;
        }
        internal Decision Decide(Sample s){
            bool repeated=s.root==previous && s.pid==previousPid;
            previous=IntPtr.Zero;
            if(s.pid==self)return Decision.Self;
            if(s.menu)return Decision.Menu;
            if(s.moving)return Decision.MoveSize;
            if(s.capture)return Decision.Capture;
            if(!s.valid || s.shape==Shape.Unknown || s.root==IntPtr.Zero || s.pid==0)return Decision.Uncertain;
            if(s.difference!=Difference.None)return Decision.Mismatch;
            if(s.shape!=Shape.Arrow)return Decision.NonArrow;
            if(armed){
                excluded=s.root;armed=false;
            }
            if(s.root==excluded)return Decision.Excluded;
            previous=s.root;previousPid=s.pid;
            return repeated?Decision.Candidate:Decision.Pending;
        }
    }
    static readonly string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
        "observer-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".log");
    sealed class Stats {
        internal readonly Policy policy=new Policy();
        internal readonly int[] shapes=new int[Enum.GetValues(typeof(Shape)).Length];
        internal readonly int[] reasons=new int[Enum.GetValues(typeof(Decision)).Length];
        internal readonly int[,] cross=new int[Enum.GetValues(typeof(Shape)).Length,Enum.GetValues(typeof(Decision)).Length];
        internal readonly int[] differences=new int[16];
        internal int unsafeCandidates;
        internal MenuSignals signals;
        internal int nativeMenus,classMenus,eventMenus,uiaMenus,extraMenus;
        internal int extraWindow,extraChild;
        IntPtr lastRoot;
        uint lastPid;
        Relax lastKind;
        int streak;
        internal int Moderate {get{return N(Decision.Candidate)+extraWindow+extraChild;}}
        internal int count,changes,shapeChanges,menu,moving,capture;
        internal long ticks,worst,lastStart;
        internal int gaps;
        internal Shape shape;
        internal Decision reason;
        internal void Tick(){
            long start=Stopwatch.GetTimestamp();
            if(count>0 && start-lastStart>Stopwatch.Frequency/5){
                gaps++;policy.ResetConfirmation();streak=0;
            }
            lastStart=start;
            Sample s=Read();
            if(signals!=null)signals.Apply(ref s);
            Record(s);
            long elapsed=Stopwatch.GetTimestamp()-start;
            ticks+=elapsed;worst=Math.Max(worst,elapsed);
        }
        internal void Record(Sample s){
            var d=policy.Decide(s);
            if(s.nativeMenu)nativeMenus++;
            if(s.classMenu)classMenus++;
            if(s.eventMenu)eventMenus++;
            if(s.uiaMenu)uiaMenus++;
            if(d==Decision.Menu && !s.nativeMenu)extraMenus++;
            // Compare on the same sample. The strict decision remains the only primary result.
            if(d==Decision.Mismatch && s.shape==Shape.Arrow && s.alternative!=Relax.None && !policy.Blocked(s)){
                streak=lastRoot==s.root && lastPid==s.pid && lastKind==s.alternative?streak+1:1;
                lastRoot=s.root;lastPid=s.pid;lastKind=s.alternative;
                if(streak>=3){
                    if(lastKind==Relax.SameProcessWindow)extraWindow++;else extraChild++;
                }
            }else streak=0;
            if(count>0 && shape!=s.shape)shapeChanges++;
            if(count>0 && reason!=d)changes++;
            shape=s.shape;reason=d;
            shapes[(int)shape]++;reasons[(int)d]++;count++;
            cross[(int)shape,(int)d]++;
            if(d==Decision.Mismatch)differences[(int)s.difference]++;
            if(d==Decision.Candidate && (s.shape!=Shape.Arrow || s.menu || s.moving || s.capture ||
                !s.valid || s.difference!=Difference.None || s.pid==self))unsafeCandidates++;
            if(s.menu)menu++;
            if(s.capture)capture++;
            if(s.moving)moving++;
        }
        internal int N(Shape s){return shapes[(int)s];}
        internal int N(Decision d){return reasons[(int)d];}
        internal double Mean {get{return ticks*1e6/Stopwatch.Frequency/Math.Max(1,count);}}
        internal void Save(string state,long ms){
            var b=new StringBuilder();
            b.AppendLine("readonly "+state+" elapsedMs="+ms+" samples="+count+" shapeChanges="+shapeChanges+" decisionChanges="+changes+" gapsOver200ms="+gaps);
            foreach(Shape s in Enum.GetValues(typeof(Shape)))b.Append(s+"="+N(s)+" ");
            b.AppendLine();
            foreach(Decision d in Enum.GetValues(typeof(Decision)))b.Append(d+"="+N(d)+" ");
            b.AppendLine();
            b.AppendLine("independent menu="+menu+" moving="+moving+" capture="+capture+
                " queryMeanUs="+Mean.ToString("F2")+" queryMaxUs="+(worst*1e6/Stopwatch.Frequency).ToString("F2"));
            int mismatchTotal=0;
            for(int i=1;i<differences.Length;i++){
                if(differences[i]==0)continue;
                mismatchTotal+=differences[i];
                b.AppendLine("mismatch "+((Difference)i).ToString().Replace(", ","+")+"="+differences[i]);
            }
            int total=0;
            bool balanced=mismatchTotal==N(Decision.Mismatch);
            var columns=new int[reasons.Length];
            foreach(Shape s in Enum.GetValues(typeof(Shape))){
                int row=0;
                if(N(s)>0)b.Append("cross "+s);
                foreach(Decision d in Enum.GetValues(typeof(Decision))){
                    int n=cross[(int)s,(int)d];
                    row+=n;columns[(int)d]+=n;
                    if(n>0)b.Append(" "+d+"="+n);
                }
                if(N(s)>0)b.AppendLine();
                balanced&=row==N(s);total+=row;
            }
            for(int i=0;i<columns.Length;i++)balanced&=columns[i]==reasons[i];
            if(signals!=null)b.AppendLine(signals.Summary());
            b.AppendLine("menuSources native="+nativeMenus+" class="+classMenus+" event="+eventMenus+" uia="+uiaMenus+" added="+extraMenus);
            b.AppendLine("compare strict="+N(Decision.Candidate)+" moderate="+Moderate+" sameProcessWindow="+extraWindow+" embeddedChild="+extraChild);
            balanced&=Moderate-N(Decision.Candidate)<=cross[(int)Shape.Arrow,(int)Decision.Mismatch];
            b.AppendLine("audit version=3 balanced="+(balanced && total==count)+" unsafeCandidates="+unsafeCandidates);
            File.WriteAllText(path,b.ToString());
        }
    }
    sealed class PanelForm:Form {
        readonly Stats stats=new Stats();
        readonly Timer timer=new Timer{Interval=50};
        readonly Stopwatch clock=new Stopwatch();
        long nextSave,nextDraw;
        bool failed;
        readonly Rectangle exclude=new Rectangle(18,259,195,38),finish=new Rectangle(223,259,140,38);
        static readonly string[] shapeNames={"普通箭头","文本","调整大小","链接手形","忙碌","移动","禁止","其他形状","隐藏","系统抑制","未知"};
        static readonly string[] decisionNames={"候选","等待确认","菜单","移动或缩放","鼠标捕获","已排除","检测窗口","状态不确定","窗口不一致","非普通箭头"};
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {
            get{var cp=base.CreateParams;cp.ExStyle|=0x08000000;return cp;}
        }
        internal PanelForm(){
            Text="LiquidCursor   /   只读检测";
            AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedSingle;
            MaximizeBox=false;ClientSize=new Size(381,316);
            StartPosition=FormStartPosition.Manual;
            var r=Screen.PrimaryScreen.WorkingArea;
            Location=new Point(Math.Max(r.Left,r.Right-Width-18),Math.Max(r.Top,r.Bottom-Height-18));
            DoubleBuffered=true;BackColor=Color.FromArgb(242,246,250);
            timer.Tick+=delegate{
                long now=clock.ElapsedMilliseconds;
                if(now>=300000){Close();return;}
                stats.Tick();
                if(now>=nextSave){Save("running");nextSave=now+5000;}
                if(now>=nextDraw){Invalidate();nextDraw=now+200;}
            };
            Shown+=delegate{stats.signals=new MenuSignals();clock.Start();timer.Start();};
            FormClosed+=delegate{timer.Stop();timer.Dispose();stats.signals.Dispose();Save("complete");};
        }
        void Save(string state){
            try{stats.Save(state,clock.ElapsedMilliseconds);failed=false;}
            catch(IOException){failed=true;}
            catch(UnauthorizedAccessException){failed=true;}
        }
        protected override void WndProc(ref Message m){
            if(m.Msg==0x21){m.Result=new IntPtr(3);return;} // MA_NOACTIVATE
            base.WndProc(ref m);
        }
        protected override void OnMouseClick(MouseEventArgs e){
            base.OnMouseClick(e);
            if(e.Button!=MouseButtons.Left)return;
            if(exclude.Contains(e.Location)){stats.policy.Toggle();Invalidate();}
            if(finish.Contains(e.Location))Close();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            var ink=Color.FromArgb(22,39,61);
            using(var big=new Font("Microsoft YaHei UI",19,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var small=new Font("Microsoft YaHei UI",14,FontStyle.Regular,GraphicsUnit.Pixel))
            using(var dark=new SolidBrush(ink)){
                g.DrawString("02C    /    菜单与窗口检测",big,dark,16,14);
                g.DrawString(Math.Max(0,300-clock.ElapsedMilliseconds/1000)+" 秒后结束",small,dark,263,19);
                g.FillRectangle(dark,18,55,345,48);
                g.DrawString(stats.count==0?"等待采样":shapeNames[(int)stats.shape]+"    /    "+decisionNames[(int)stats.reason],big,Brushes.Turquoise,30,66);
                g.DrawString("仅记录统计，不替换指针。移到其他窗口试试。",small,dark,16,115);
                g.DrawString("严格  "+stats.N(Decision.Candidate)+"      适中  "+stats.Moderate+"      补检  "+stats.extraMenus,small,dark,16,149);
                g.DrawString("菜单 "+stats.menu+"    移动 "+stats.moving+"    捕获 "+stats.capture+"    排除 "+stats.N(Decision.Excluded),small,dark,16,179);
                g.DrawString(failed?"日志写入失败，请检查工作目录":"共 "+stats.count+" 次采样    每次平均 "+stats.Mean.ToString("F1")+" 微秒",small,failed?Brushes.Firebrick:dark,16,218);
                g.FillRectangle(Brushes.White,exclude);g.FillRectangle(dark,finish);
                g.DrawString(stats.policy.HasExclusion?"取消排除":stats.policy.armed?"等待普通箭头 · 取消":"排除下一个前台窗口",small,dark,41,268);
                g.DrawString("结束并保存",small,Brushes.White,255,268);
            }
        }
    }
    static void Expect(bool ok,string label){if(!ok)throw new InvalidOperationException(label);}
    static void Check(){
        Expect(ciSize==24 && guiSize==72,"x64 native sizes");
        Expect(systemHand!=IntPtr.Zero && Identify(new CursorInfo{flags=1,handle=systemHand})==Shape.Hand,"system hand");
        var cursors=new[]{Cursors.Arrow,Cursors.IBeam,Cursors.SizeNS,Cursors.Hand,Cursors.WaitCursor,Cursors.SizeAll,Cursors.No,Cursors.Cross};
        for(int i=0;i<cursors.Length;i++)Expect(Identify(new CursorInfo{flags=1,handle=cursors[i].Handle})==(Shape)i,"shape "+i);
        Expect(Identify(new CursorInfo())==Shape.Hidden && Identify(new CursorInfo{flags=2})==Shape.Suppressed &&
               Identify(new CursorInfo{flags=1})==Shape.Unknown,"invisible");
        var p=new Policy();
        var a=new Sample{valid=true,shape=Shape.Arrow,root=new IntPtr(1),pid=uint.MaxValue};
        Expect(p.Decide(a)==Decision.Pending && p.Decide(a)==Decision.Candidate,"confirm");
        p.ResetConfirmation();Expect(p.Decide(a)==Decision.Pending,"gap");
        var b=a;b.root=new IntPtr(2);
        Expect(p.Decide(b)==Decision.Pending,"root change");
        foreach(var k in new[]{2,8,16,4,0}){
            var s=a;s.Inspect(new GuiInfo{flags=k,capture=new IntPtr(1)});
            Expect(s.moving==(k==2) && s.menu==(k==4 || k==8 || k==16),"independent GUI flags");
            Expect(p.Decide(s)==(k==2?Decision.MoveSize:k==0?Decision.Capture:Decision.Menu),"GUI flags");
            Expect(p.Decide(a)==Decision.Pending,"fallback clears confirmation");
        }
        foreach(Shape shape in Enum.GetValues(typeof(Shape))){
            if(shape==Shape.Arrow)continue;
            var s=a;s.shape=shape;
            Expect(p.Decide(s)==(shape==Shape.Unknown?Decision.Uncertain:Decision.NonArrow),"not arrow");
        }
        var other=a;other.pid=self;
        Expect(p.Decide(other)==Decision.Self,"self");
        other=a;other.difference=Difference.Active;
        Expect(p.Decide(other)==Decision.Mismatch && p.Decide(default(Sample))==Decision.Uncertain,"uncertain");
        p.Toggle();
        Expect(p.Decide(a)==Decision.Excluded && p.Decide(b)==Decision.Pending && p.Decide(a)==Decision.Excluded,"exclude");
        p.Toggle();Expect(p.Decide(a)==Decision.Pending,"resume");
        var cases=new Stats();
        cases.Record(a);cases.Record(a);
        for(int mask=0;mask<16;mask++){
            var s=a;
            s.difference=Compare(a.root,(mask&8)!=0?b.root:a.root,(mask&2)!=0?b.root:a.root,
                1,(mask&1)!=0?2u:1u,3,(mask&4)!=0?4u:3u);
            Expect((int)s.difference==mask,"comparison bits");
            if(mask==0)continue;
            cases.Record(s);
            Expect(cases.differences[mask]==1,"mismatch grouping");
        }
        var drag=a;drag.Inspect(new GuiInfo{flags=2,move=b.root,capture=b.root});
        cases.Record(drag);
        var menu=a;menu.shape=Shape.Text;menu.Inspect(new GuiInfo{flags=4,menu=b.root});
        cases.Record(menu);
        Expect(cases.N(Decision.Mismatch)==15 && cases.N(Decision.Candidate)==1 &&
            cases.cross[(int)Shape.Text,(int)Decision.Menu]==1 && cases.cross[(int)Shape.Arrow,(int)Decision.MoveSize]==1 &&
            cases.menu==1 && cases.moving==1 && cases.capture==1 && cases.unsafeCandidates==0,"cross counts");
        var signal=new MenuSignals.Signal();
        signal.Set(true,1);Expect(signal.Live(2),"menu event");
        signal.Set(false,3);Expect(!signal.Live(4),"menu closed");
        signal.Set(true,5);Expect(!signal.Live(5+15*Stopwatch.Frequency),"stale event");
        var trial=new Stats();
        var x=a;x.difference=Difference.Root;x.alternative=Alternative(x.difference,true,false);
        trial.Record(x);trial.Record(x);Expect(trial.Moderate==0,"too early");
        trial.Record(x);Expect(trial.extraWindow==1,"window");
        x.menu=true;trial.Record(x);x.menu=false;
        trial.Record(x);trial.Record(x);Expect(trial.Moderate==1,"menu reset");
        x.difference=Difference.Process|Difference.Thread;x.alternative=Alternative(x.difference,true,true);
        trial.Record(x);trial.Record(x);trial.Record(x);Expect(trial.extraChild==1,"child");
        x.shape=Shape.Hand;trial.Record(x);x.shape=Shape.Arrow;
        trial.policy.Toggle();trial.Record(a);trial.Record(x);trial.Record(x);trial.Record(x);
        Expect(trial.Moderate==2 && trial.N(Decision.Candidate)==0,"exclude or non-arrow");
        Expect(Alternative(Difference.Root,false,false)==Relax.None &&
            Alternative(Difference.Process|Difference.Root|Difference.Thread,true,true)==Relax.None &&
            Alternative(Difference.Thread,true,false)==Relax.None,"unsafe relaxation");
        var test=new Stats();
        using(test.signals=new MenuSignals()){
            var sw=Stopwatch.StartNew();
            for(int i=0;i<20;i++){Application.DoEvents();test.Tick();System.Threading.Thread.Sleep(50);}
            Expect(test.count==20 && test.N(Shape.Unknown)<20,"cursor queries");
            test.Save("check-pass",sw.ElapsedMilliseconds);
        }
    }
    [STAThread] public static int Main(string[] args){
        try{
            // Match the physical coordinate space of the current desktop, for this process only.
            if(!SetProcessDpiAwarenessContext(new IntPtr(-4)))throw new InvalidOperationException("DPI context");
            if(args.Length==1 && args[0]=="--check"){Check();return 0;}
            bool created;
            using(var gate=new System.Threading.Mutex(false,@"Local\LiquidCursor.ReadOnly.Observer",out created)){
                if(!created)return 2;
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                using(var window=new PanelForm())Application.Run(window);
            }
            return 0;
        }catch(Exception ex){
            try{File.AppendAllText(path,"FAIL "+ex.GetType().Name+" "+(args.Length==1 && args[0]=="--check"?ex.Message:"")+Environment.NewLine);}catch(IOException){}catch(UnauthorizedAccessException){}
            return 1;
        }
    }
}
