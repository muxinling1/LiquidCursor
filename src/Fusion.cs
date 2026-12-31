using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using static System.Math;

static class FusionEntry {
    [STAThread] public static int Main(string[] args) {
        return Probe.FusionMain(Array.IndexOf(args,"--check")>=0);
    }
}
partial class Probe {
    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out NativeBounds rect);
    [StructLayout(LayoutKind.Sequential)]
    struct NativeBounds {public int left,top,right,bottom;}

    // Closest fully covered pixel to the nominal vertex, excluding the shadow.
    static Point Tip(int size){
        double best=double.MaxValue;Point tip=Point.Empty;
        foreach(var r in LensPreview.Shape(size)){
            if(r.d<.5)continue;
            double dist=(r.x+.5)*(r.x+.5)+(r.y+.5)*(r.y+.5);
            if(dist<best){best=dist;tip=new Point(Pad+r.x,Pad+r.y);}
        }
        if(best==double.MaxValue)throw new Exception("Missing arrow tip");
        return tip;
    }
    static Point FusedPosition(Point p,Point tip){return new Point(p.X-tip.X,p.Y-tip.Y);}
    static Point OffsetAtClick(Point origin,Point tip,Point actual){
        return new Point(origin.X+tip.X-actual.X,origin.Y+tip.Y-actual.Y);
    }
    // Classify from observations made before the press. A miss never changes its own group.
    sealed class Tracking {
        internal const int SettleMs=100;
        Point? observed;
        long changed,nextCheck;
        internal void Reset(){observed=null;}
        internal void Observe(Point p,long ms){
            if(observed.HasValue && observed.Value==p)return;
            observed=p;changed=ms;nextCheck=ms+24;
        }
        internal bool Stable(long ms){return observed.HasValue && ms-changed>=SettleMs;}
        internal bool VerifyDue(long ms){
            if(!observed.HasValue || ms<nextCheck)return false;
            nextCheck=ms+60;
            return true;
        }
    }
    sealed class Accuracy {
        internal int total,hits,unknown;
        internal double worst;
        internal void Record(Point? error){
            total++;
            if(!error.HasValue){unknown++;return;}
            var p=error.Value;
            if(p==Point.Empty)hits++;
            worst=Max(worst,Sqrt((double)p.X*p.X+(double)p.Y*p.Y));
        }
        internal string Ratio(){return hits+" / "+total;}
        public override string ToString(){return hits+"/"+total+" maxPx="+worst.ToString("F2")+" unavailable="+unknown;}
    }
    sealed partial class FusionWindow:Form {
        readonly Probe engine;
        readonly Rectangle field=new Rectangle(28,100,784,318);
        readonly Rectangle[] controls={new Rectangle(28,498,85,38),new Rectangle(120,498,85,38),
            new Rectangle(212,498,85,38),new Rectangle(318,498,155,38),new Rectangle(485,498,155,38),new Rectangle(654,498,158,38)};
        readonly int[] sizes={32,48,64};
        readonly Point[] marks={new Point(148,181),new Point(343,309),new Point(473,185),new Point(666,297)};
        readonly Color ink=Color.FromArgb(23,37,59),secondary=Color.FromArgb(78,96,117);
        readonly Stopwatch since=new Stopwatch();
        readonly FramePulse cadence;
        Point tip,click;
        Windows.UI.Composition.InsetClip border;
        Rectangle lastField,lastClip;
        Point? last,delta;
        double aim;
        readonly Tracking motionState=new Tracking();
        Accuracy still=new Accuracy(),moving=new Accuracy();
        long lastWrite;
        int eventMoves,pollMoves,repairs;
        bool lastStill;
        bool active,enabled=true,showClick;
        string warning;
        protected override bool ShowWithoutActivation {get{return true;}}
        internal FusionWindow(Probe p) {
            engine=p;tip=Tip(engine.lensSize);
            Text="LiquidCursor   /   指针融合验证";
            ClientSize=new Size(840,562);AutoScaleMode=AutoScaleMode.None;
            FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
            DoubleBuffered=true;BackColor=Color.FromArgb(241,245,250);
            cadence=new FramePulse(Poll);
            if(!engine.useOptics)warning="E 档加载失败，已保留系统指针。";
        }
        bool InField(Point p){return field.Contains(p) && enabled && engine.ready && warning==null;}
        void LeaveGlass(){
            if(!active)return;
            active=false;last=null;motionState.Reset();engine.lensRoot.IsVisible=false;
            // Restore only a cursor hidden by this window, without touching the system scheme.
            if(pair)ReleaseLocal();
            else if(!IsDisposed)SetCursor(Cursors.Arrow.Handle);
        }
        bool PositionGlass(Point screen,bool fromMove=false){
            if((!engine.pane.Visible && (!pair || active)) || !InField(PointToClient(screen))) {LeaveGlass();return false;}
            long ms=since.ElapsedMilliseconds;
            motionState.Observe(screen,ms);
            // Bound window moves on high-report-rate devices. The pulse picks up the final sample.
            if(fromMove && last.HasValue && ms-lastWrite<2)return true;
            var bounds=RectangleToScreen(field);
            Point pos=FusedPosition(screen,tip);
            if(last.HasValue && last.Value==screen && lastField==bounds){
                engine.UpdateGlint();
                if(fromMove || !motionState.VerifyDue(ms))return true;
                NativeBounds observed;
                if(!GetWindowRect(engine.pane.Handle,out observed) ||
                   (observed.left==pos.X && observed.top==pos.Y))return true;
                repairs++;
            }
            lastField=bounds;
            if(!PlaceOverlay(pos)){
                warning="定位失败，已恢复系统指针。";LeaveGlass();Invalidate();return false;
            }
            lastWrite=ms;
            if(fromMove)eventMoves++;else pollMoves++;
            ClipLens(pos,bounds);
            if(pair && !engine.pane.Visible)engine.pane.Show(this);
            if(last.HasValue && last.Value!=screen){
                Point prev=last.Value;
                int n=(int)Round(Atan2(screen.Y-prev.Y,screen.X-prev.X)*Directions/(2*PI));
                engine.queuedLight=(n+Directions)%Directions;
            }
            last=screen;engine.UpdateGlint();
            if(!active){engine.lensRoot.IsVisible=true;active=true;}
            return true;
        }
        bool PlaceOverlay(Point origin){
            return SetWindowPos(engine.pane.Handle,IntPtr.Zero,origin.X,origin.Y,0,0,0x1|0x4|0x10|0x200);
        }
        Point? ReadOffset(Point screen){
            NativeBounds rect;
            if(!GetWindowRect(engine.pane.Handle,out rect))return null;
            return OffsetAtClick(new Point(rect.left,rect.top),tip,screen);
        }
        protected override void OnMouseMove(MouseEventArgs e){
            // Queued WM_MOUSEMOVE coordinates can be older than the latest timer sample.
            Point screen;
            if(active && GetCursorPos(out screen)){
                if(pair && Capture && !pressBounds.Contains(screen)){LeaveGlass();base.OnMouseMove(e);return;}
                if(last.HasValue && screen==last.Value)motionState.Observe(screen,since.ElapsedMilliseconds);
                else PositionGlass(screen,true);
            }
            base.OnMouseMove(e);
        }
        void ClipLens(Point pos,Rectangle bounds){
            if(border==null){
                lastClip=Rectangle.Empty;
                border=engine.Part(engine.compositor.CreateInsetClip());
                engine.lensRoot.Clip=border;
            }
            var clip=Rectangle.Intersect(bounds,new Rectangle(pos,new Size(Tile,Tile)));
            clip.Offset(-pos.X,-pos.Y);
            if(clip==lastClip)return;
            lastClip=clip;
            if(pair)engine.pane.Region=new Region(clip);
            border.LeftInset=clip.Left;
            border.TopInset=clip.Top;
            border.RightInset=Tile-clip.Right;
            border.BottomInset=Tile-clip.Bottom;
        }
        protected override void WndProc(ref Message m){
            // Only answer WM_SETCURSOR in our own client area. No global hide count.
            if(m.Msg==0x20 && (m.LParam.ToInt64()&0xffff)==1 && engine!=null && Visible){
                Point screen;
                bool move=((m.LParam.ToInt64()>>16)&0xffff)==0x200;
                if(pair){
                    if(m.WParam==Handle && GetCursorPos(out screen) && TryLocal(screen,move)){
                        m.Result=new IntPtr(1);return;
                    }
                    LeaveGlass();base.WndProc(ref m);return;
                }
                if(GetCursorPos(out screen) && InField(PointToClient(screen)) && (active || (move && PositionGlass(screen)))){
                    SetCursor(IntPtr.Zero);m.Result=new IntPtr(1);return;
                }
                LeaveGlass();
            }
            base.WndProc(ref m);
        }
        void Poll(){
            if(!Visible || WindowState==FormWindowState.Minimized){LeaveGlass();return;}
            if(!engine.ready && since.ElapsedMilliseconds>=180){
                engine.EnableRefraction();Invalidate();
            }
            if(pair)SampleCursor();
            if(!active)return;
            Point screen;
            if(!GetCursorPos(out screen)){LeaveGlass();return;}
            var over=WindowFromPoint(screen);
            if(over!=Handle && over!=engine.pane.Handle){LeaveGlass();return;}
            if(pair && !StillLocal(screen)){LeaveGlass();return;}
            PositionGlass(screen);
        }
        protected override void OnMouseLeave(EventArgs e){LeaveGlass();base.OnMouseLeave(e);}
        protected override void OnDeactivate(EventArgs e){LeaveGlass();base.OnDeactivate(e);}
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Left && InField(e.Location)){
                if(pair)CheckReceiver(PointToScreen(e.Location));
                // No positioning in this handler. Count missing overlays separately, never as hits.
                lastStill=motionState.Stable(since.ElapsedMilliseconds);
                delta=active?ReadOffset(PointToScreen(e.Location)):null;
                (lastStill?still:moving).Record(delta);
                click=e.Location;showClick=true;aim=double.MaxValue;
                foreach(var center in marks){
                    double x=center.X-e.X,y=center.Y-e.Y;aim=Min(aim,Sqrt(x*x+y*y));
                }
                Invalidate();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(pair)pressBounds=Rectangle.Empty;
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Left && !InField(e.Location))LeaveGlass();
        }
        protected override void OnMouseClick(MouseEventArgs e){
            base.OnMouseClick(e);if(e.Button!=MouseButtons.Left)return;
            for(int i=0;i<controls.Length;i++)if(controls[i].Contains(e.Location)){
                LeaveGlass();
                if(i<3 && engine.lensSize!=sizes[i]){
                    ResetStats();
                    border=null;engine.paused=true;
                    try{engine.BuildLens(sizes[i]);}finally{engine.paused=false;}
                    tip=Tip(sizes[i]);
                }else if(i==3 && warning==null){
                    ResetStats();
                    engine.useOptics=!engine.useOptics;engine.refraction.IsVisible=engine.ready && engine.useOptics;
                }else if(i==4)enabled=!enabled;
                else if(i==5)ResetStats();
                Invalidate();break;
            }
        }
        void Report(){
            if(still.total+moving.total>0)Log("fusion size="+engine.lensSize+" E="+engine.useOptics+
                " stationary="+still+" moving="+moving+" eventMoves="+eventMoves+
                " otherMoves="+pollMoves+" corrections="+repairs);
        }
        void ResetStats(){
            Report();still=new Accuracy();moving=new Accuracy();
            eventMoves=pollMoves=repairs=0;delta=null;showClick=false;
        }
        static void Write(Graphics g,string s,int x,int y,int size,Color c,bool bold=false){
            using(var b=new SolidBrush(c))LabelAt(g,s,x,y,size,b,bold);
        }
        void PaintTargets(Graphics g){
            var dark=Color.FromArgb(20,32,52);
            g.FillRectangle(Brushes.White,field);
            using(var b=new SolidBrush(dark))g.FillRectangle(b,420,100,392,318);
            for(int i=0;i<2;i++){
                int x=28+i*392;var fg=i==0?ink:Color.White;
                using(var grid=new Pen(Color.FromArgb(26,fg))){
                    for(int a=12;a<392;a+=20)g.DrawLine(grid,x+a,100,x+a,417);
                    for(int a=10;a<318;a+=20)g.DrawLine(grid,x,100+a,x+391,100+a);
                }
                Write(g,i==0?"01    浅色文档":"02    深色界面",x+15,113,14,fg,true);
                Write(g,"Glass    0123456789    玻璃边缘",x+26,226,21,fg,true);
                Write(g,"Aa Bb  ·  细线与文字  /  16 px",x+26,361,16,fg);
                for(int k=0;k<4;k++)using(var p=new Pen(Color.FromArgb(175,fg),1))
                    g.DrawLine(p,x+20,266+3*k,x+372,266+3*k);
            }
            g.SmoothingMode=SmoothingMode.AntiAlias;
            foreach(var mark in marks){
                int x=mark.X,y=mark.Y;
                using(var p=new Pen(x<420?Color.FromArgb(0,114,134):Color.Turquoise,1.5f)){
                    g.DrawEllipse(p,x-17,y-17,34,34);g.DrawEllipse(p,x-6,y-6,12,12);
                    g.DrawLine(p,x-24,y,x+24,y);g.DrawLine(p,x,y-24,x,y+24);
                }
            }
            if(showClick)using(var p=new Pen(Color.FromArgb(255,100,44),2)){
                g.DrawEllipse(p,click.X-5,click.Y-5,10,10);
                g.FillRectangle(Brushes.OrangeRed,click.X,click.Y,1,1);
            }
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            if(pair){PaintPair(g);return;}
            Write(g,"指针融合验证",25,18,26,ink,true);
            Write(g,warning??"停稳 100 毫秒后点击十字，再试试移动中点击。橙圈标记实际按下的位置。",27,61,16,secondary);
            Write(g,!engine.ready?"准备中":enabled && warning==null?"窗口内生效":"系统指针",691,29,16,ink,true);
            PaintTargets(g);
            Write(g,!showClick?"等待点击":(lastStill?"静止":"移动")+" · "+(delta.HasValue?
                "偏差 X "+delta.Value.X+"   Y "+delta.Value.Y+" px":"未读到位置"),27,429,16,ink,true);
            Write(g,"静止重合  "+still.Ratio(),338,429,16,ink,true);
            Write(g,"移动重合  "+moving.Ratio(),595,429,16,ink,true);
            Write(g,showClick?"距靶心 "+aim.ToString("F1")+" px":"距靶心 —",27,461,14,secondary);
            Write(g,"最大偏差 "+still.worst.ToString("F1")+" px",338,461,14,secondary);
            Write(g,"最大偏差 "+moving.worst.ToString("F1")+" px",595,461,14,secondary);
            string[] names={"32 px","48 px","64 px",engine.useOptics?"E 档折射 · 开":"E 档折射 · 关",enabled?"暂停融合":"恢复融合","重置记录"};
            for(int i=0;i<6;i++){
                bool on=i<3?sizes[i]==engine.lensSize:i==3 && engine.useOptics;
                var r=controls[i];
                using(var b=new SolidBrush(on?ink:Color.White))g.FillRectangle(b,r);
                Write(g,names[i],r.X+(i<3?18:i==3?24:42),r.Y+8,15,on?Color.White:ink,true);
            }
        }
        internal void Run(){
            engine.lensRoot.IsVisible=false;
            FormClosing+=delegate{LeaveGlass();cadence.Stop();};
            Shown+=delegate{
                engine.pane.Location=PointToScreen(field.Location);
                if(!pair)engine.pane.Show(this);
                since.Restart();
            };
            try{Show();cadence.Run();}
            finally{LeaveGlass();Report();if(pair)ReportPair();Log("fusion "+cadence.Stats());}
        }
        internal void Check(){
            var track=new Tracking();
            track.Observe(new Point(1,1),0);
            track.Observe(new Point(1,1),20);
            if(track.VerifyDue(23) || !track.VerifyDue(24) || track.VerifyDue(25) ||
                !track.VerifyDue(84) || track.Stable(99) || !track.Stable(100))
                throw new Exception("Stationary boundary or verification rate");
            track.Observe(new Point(2,1),101);
            if(track.Stable(200) || !track.Stable(201))throw new Exception("Movement did not reset dwell");
            var group=new Accuracy();
            group.Record(Point.Empty);group.Record(new Point(-3,4));group.Record(null);
            if(group.hits!=1 || group.total!=3 || group.unknown!=1 || group.worst!=5)
                throw new Exception("Miss or missing measurement excluded");
            track.Reset();
            if(track.Stable(500) || track.VerifyDue(500))throw new Exception("Dwell leaked after leave");
            Log("PASS dwell, duplicate observations, idle correction cadence, misses and unknowns");
            if(!engine.useOptics || engine.nested.Count!=4)throw new Exception("E unavailable");
            engine.EnableRefraction();
            int checks=0;
            foreach(int s in sizes){
                border=null;engine.BuildLens(s);tip=Tip(s);
                foreach(var corner in new[]{field.Location,new Point(field.Right-1,field.Bottom-1)}){
                    var origin=FusedPosition(corner,tip);
                    ClipLens(origin,field);
                    if(border.LeftInset>tip.X || border.TopInset>tip.Y || Tile-border.RightInset<=tip.X || Tile-border.BottomInset<=tip.Y)
                        throw new Exception("Clipped tip");
                }
                if(engine.refraction.Children.Count!=4 || engine.lights.Length!=16)throw new Exception("Missing layers");
                foreach(var p in new[]{new Point(-1920,-5),new Point(-1,0),new Point(0,0),new Point(2559,1439),new Point(111,555)}){
                    Point origin=FusedPosition(p,tip);
                    if(engine.pane.Visible || !PlaceOverlay(new Point(origin.X+2,origin.Y-3)) ||
                        ReadOffset(p)!=new Point(2,-3) || !PlaceOverlay(origin) || ReadOffset(p)!=Point.Empty)
                        throw new Exception("Hidden overlay placement or measured offset incorrect at "+p);
                    checks++;
                }
                Log("fusion "+s+" px tip from tile origin "+tip+" inset from nominal vertex "+(tip.X-Pad)+","+(tip.Y-Pad));
            }
            if(pair)CheckPair();
            else if(InField(new Point(27,100)) || InField(new Point(812,417)) || !InField(new Point(28,100)) ||
               !InField(new Point(811,417)) || InField(controls[0].Location))throw new Exception("Wrong test area");
            enabled=false;
            if(InField(marks[0]))throw new Exception("Pause failed");
            using(var bmp=new Bitmap(ClientSize.Width,ClientSize.Height))
            using(var g=Graphics.FromImage(bmp))OnPaint(new PaintEventArgs(g,ClientRectangle));
            engine.BuildLens(32);
            engine.MeasureDispatch();
            if(Visible || engine.pane.Visible)throw new Exception("Visible test surface");
            Log("PASS fusion "+checks+" placements and injected offsets; hidden only, no cursor changes");
        }
        protected override void Dispose(bool disposing){
            if(disposing && cadence!=null)cadence.Dispose();
            base.Dispose(disposing);
        }
    }
    internal static int FusionMain(bool check,string role=null){
        bool created;
        using(var gate=new System.Threading.Mutex(false,check?null:@"Local\LiquidCursor.Desktop.Prototype",out created)){
            if(!check && !created && role!="B"){Log("Exit desktop prototype before running fusion");return 2;}
            try{
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Options{size=12,thread=2,apartment=2},out queue));
                try{
                    using(var overlay=new LensPane())
                    using(var p=new Probe(overlay)){
                        try{
                            p.StartLens();
                            using(var win=new FusionWindow(p,role)){
                                if(check)win.Check();else win.Run();
                            }
                        }finally{p.StopLens();}
                    }
                }finally{ShutdownQueue();}
                return 0;
            }catch(Exception ex){Log("FAIL fusion "+ex);return 1;}
        }
    }
}
