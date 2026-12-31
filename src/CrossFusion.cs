using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO.MemoryMappedFiles;
using System.Windows.Forms;

static class CrossEntry {
    internal static string Session;
    [STAThread] public static int Main(string[] args){
        bool check=Array.IndexOf(args,"--check")>=0;
        if(check){
            if(Probe.FusionMain(true,"A")!=0)return 1;
            using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--check-B"){
                UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden
            }))return child.WaitForExit(30000)?child.ExitCode:3;
        }
        if(args.Length==1 && args[0]=="--check-B")return Probe.FusionMain(true,"B");
        if(args.Length==0)return Probe.FusionMain(false,"A");
        if(args.Length!=2 || args[0]!="--peer")return 2;
        Guid token;
        if(!Guid.TryParseExact(args[1],"N",out token))return 2;
        EventWaitHandle ticket;
        if(!EventWaitHandle.TryOpenExisting(@"Local\LiquidCursor."+token.ToString("N"),out ticket))return 2;
        Session=token.ToString("N");
        using(ticket)return ticket.WaitOne(0)?Probe.FusionMain(false,"B"):2;
    }
}

partial class Probe {
    [StructLayout(LayoutKind.Sequential)]
    struct CursorState {internal int size,flags;internal IntPtr cursor;internal Point hotspot;}
    [DllImport("user32.dll")]static extern bool GetCursorInfo(ref CursorState state);
    [DllImport("user32.dll")]static extern IntPtr GetCursor();
    sealed partial class FusionWindow {
        readonly bool pair;
        readonly string side;
        readonly int[] observations=new int[5];
        long nextSample,entryTicks,maxEntry;
        int enters,exits,received,unexpected;
        Rectangle pressBounds;
        static Rectangle DragThreshold(Point down){
            Size s=SystemInformation.DragSize;
            return new Rectangle(down.X-s.Width/2,down.Y-s.Height/2,s.Width,s.Height);
        }
        EventWaitHandle ticket;
        MemoryMappedFile shared;
        MemoryMappedViewAccessor times;
        long lastEnter,travelTicks;
        int transfers,overlaps;
        // Each process writes only its own aligned entry and exit timestamps.
        void Connect(string id,bool first){
            string name=@"Local\LiquidCursor.Timing."+id;
            shared=first?MemoryMappedFile.CreateNew(name,32):MemoryMappedFile.OpenExisting(name);
            times=shared.CreateViewAccessor(0,32);
        }
        void RecordTransition(bool entering){
            int own=side=="A"?0:16,other=16-own;
            long now=Stopwatch.GetTimestamp();
            if(entering){
                long start=times.ReadInt64(other),end=times.ReadInt64(other+8);
                if(start>lastEnter){
                    if(end<start)overlaps++;
                    else if(now>=end){transfers++;travelTicks+=now-end;}
                }
                lastEnter=now;
            }
            times.Write(own+(entering?0:8),now);
        }
        internal FusionWindow(Probe p,string role):this(p){
            if(role==null)return;
            pair=true;side=role;
            Text="LiquidCursor   /   "+role+"   跨应用融合";
            ClientSize=new Size(528,486);
            StartPosition=FormStartPosition.Manual;
            var area=Screen.PrimaryScreen.WorkingArea;
            int gap=12;
            int x=Math.Max(0,(area.Width-2*Width-gap)/2);
            Location=new Point(area.Left+(role=="A"?x:Math.Max(0,area.Width-x-Width)),
                area.Top+Math.Max(0,(area.Height-Height)/2));
            field=new Rectangle(16,78,496,252);
            marks=new[]{new Point(100,146),new Point(255,269),new Point(413,146)};
            controls=new[]{new Rectangle(16,428,68,40),new Rectangle(90,428,68,40),
                new Rectangle(164,428,68,40),Rectangle.Empty,new Rectangle(246,428,130,40),new Rectangle(382,428,130,40)};
            if(role=="A")Shown+=delegate{
                string id=Guid.NewGuid().ToString("N");
                Connect(id,true);
                ticket=new EventWaitHandle(true,EventResetMode.AutoReset,@"Local\LiquidCursor."+id);
                using(var child=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--peer "+id){
                    UseShellExecute=false,WindowStyle=ProcessWindowStyle.Hidden
                }))Log("peer pid="+child.Id);
            };
            else Shown+=delegate{Connect(CrossEntry.Session,false);};
            Disposed+=delegate{
                if(ticket!=null)ticket.Dispose();
                if(times!=null)times.Dispose();
                if(shared!=null)shared.Dispose();
            };
            Log("pair role="+role+" pid="+Process.GetCurrentProcess().Id+" client="+ClientSize);
        }
        enum Kind {Arrow,Other,Hidden,Suppressed,Unknown}
        static Kind Classify(bool ok,int flags,IntPtr handle){
            if(!ok)return Kind.Unknown;
            if((flags&2)!=0)return Kind.Suppressed;
            if(flags==0)return Kind.Hidden;
            if(flags!=1 || handle==IntPtr.Zero)return Kind.Unknown;
            return handle==Cursors.Arrow.Handle?Kind.Arrow:Kind.Other;
        }
        static Kind ReadKind(){
            var ci=new CursorState{size=Marshal.SizeOf(typeof(CursorState))};
            bool ok=GetCursorInfo(ref ci);
            return Classify(ok,ci.flags,ci.cursor);
        }
        void SampleCursor(){
            long ms=since.ElapsedMilliseconds;
            if(ms<nextSample)return;
            nextSample=ms+50;
            observations[(int)ReadKind()]++;
        }
        bool OwnsPoint(Point pt){
            var hit=WindowFromPoint(pt);
            return hit==Handle || (active && hit==engine.pane.Handle);
        }
        bool StillLocal(Point pt){
            if(!InField(PointToClient(pt)))return false;
            // A normal WinForms press captures the mouse too. Only fall back once a drag begins.
            if(Capture && MouseButtons!=MouseButtons.None && !pressBounds.Contains(pt))return false;
            var kind=ReadKind();
            return kind==Kind.Hidden || kind==Kind.Arrow;
        }
        bool TryLocal(Point pt,bool move){
            if(times==null || !InField(PointToClient(pt)) || !OwnsPoint(pt))return false;
            if(!active){
                if(!move || Capture || MouseButtons!=MouseButtons.None || ReadKind()!=Kind.Arrow)return false;
                long start=Stopwatch.GetTimestamp();
                if(!PositionGlass(pt))return false;
                long elapsed=Stopwatch.GetTimestamp()-start;
                RecordTransition(true);
                enters++;entryTicks+=elapsed;maxEntry=Math.Max(maxEntry,elapsed);
            }else if(!StillLocal(pt))return false;
            SetCursor(IntPtr.Zero);
            return true;
        }
        void ReleaseLocal(){
            exits++;
            engine.pane.Hide();
            RecordTransition(false);
            // Never set the cursor over another application, including the peer.
            Point pt;
            if(!IsDisposed && IsHandleCreated && GetCursor()==IntPtr.Zero && GetCursorPos(out pt)
                && WindowFromPoint(pt)==Handle)SetCursor(Cursors.Arrow.Handle);
        }
        void CheckReceiver(Point pt){
            pressBounds=DragThreshold(pt);
            received++;
            if(!OwnsPoint(pt))unexpected++;
        }
        void ReportPair(){
            Log("pair role="+side+" entries="+enters+" exits="+exits+" received="+received+
                " transfers="+transfers+" travelMeanMs="+(1000.0*travelTicks/Stopwatch.Frequency/Math.Max(1,transfers)).ToString("F2")+
                " peerStillActive="+overlaps+" hitTestMismatch="+unexpected+" entryMeanUs="+(1e6*entryTicks/Stopwatch.Frequency/Math.Max(1,enters)).ToString("F1")+
                " entryMaxUs="+(1e6*maxEntry/Stopwatch.Frequency).ToString("F1")+
                " samples(arrow,other,hidden,suppressed,unknown)="+string.Join(",",observations));
        }
        void CheckPair(){
            if(Classify(false,1,IntPtr.Zero)!=Kind.Unknown || Classify(true,2,IntPtr.Zero)!=Kind.Suppressed ||
               Classify(true,0,IntPtr.Zero)!=Kind.Hidden || Classify(true,1,Cursors.Arrow.Handle)!=Kind.Arrow ||
               Classify(true,1,Cursors.IBeam.Handle)!=Kind.Other)throw new Exception("Cursor classification");
            foreach(var r in controls)if(!r.IsEmpty && (!ClientRectangle.Contains(r) || field.IntersectsWith(r)))throw new Exception("Control overlap");
            foreach(var pt in marks)if(!InField(pt))throw new Exception("Missing target");
            if(InField(new Point(field.Right,field.Top)) || InField(new Point(field.Left-1,field.Top)))throw new Exception("Outside field");
            SampleCursor();
            var down=new Point(20,20);
            if(!DragThreshold(down).Contains(down))throw new Exception("Press treated as drag");
            string id=Guid.NewGuid().ToString("N");
            Connect(id,true);
            int peer=side=="A"?16:0;
            using(var other=MemoryMappedFile.OpenExisting(@"Local\LiquidCursor.Timing."+id))
            using(var view=other.CreateViewAccessor()){
                view.Write(peer,Stopwatch.GetTimestamp());
                view.Write(peer+8,Stopwatch.GetTimestamp());
                RecordTransition(true);RecordTransition(false);
                RecordTransition(true);RecordTransition(false);
                if(transfers!=1 || overlaps!=0)throw new Exception("Repeated transfer");
                view.Write(peer,Math.Max(lastEnter,Stopwatch.GetTimestamp())+1);
                RecordTransition(true);RecordTransition(false);
                if(overlaps!=1)throw new Exception("Missing overlap");
            }
            Log("PASS "+side+" timing exchange, repeat entry, overlap detection and press threshold");
            Log("PASS "+side+" cursor classification, field, fallback zones and read-only sampling");
        }
        void PaintPair(Graphics g){
            bool dark=side=="B";
            var fg=dark?Color.White:ink;
            var accent=dark?Color.Turquoise:Color.FromArgb(0,116,124);
            Write(g,side+"   /   "+(dark?"深色界面":"浅色文档"),16,9,23,ink,true);
            Write(g,enabled && warning==null?(engine.ready?"E 档   ·   "+engine.lensSize+" px":"准备中"):"原生指针",383,16,15,ink,true);
            Write(g,warning??"移入网格试用玻璃指针，移出网格恢复原生指针。",17,47,14,secondary);
            using(var bg=new SolidBrush(dark?Color.FromArgb(19,32,53):Color.White))g.FillRectangle(bg,field);
            using(var grid=new Pen(Color.FromArgb(28,fg))){
                for(int i=24;i<512;i+=20)g.DrawLine(grid,i,78,i,329);
                for(int i=88;i<330;i+=20)g.DrawLine(grid,16,i,511,i);
            }
            Write(g,"Glass    0123456789    玻璃边缘",92,184,21,fg,true);
            using(var pen=new Pen(accent,1.5f)){
                foreach(var pt in marks){
                    int x=pt.X,y=pt.Y;
                    g.DrawEllipse(pen,x-18,y-18,36,36);g.DrawEllipse(pen,x-6,y-6,12,12);
                    g.DrawLine(pen,x-25,y,x+25,y);g.DrawLine(pen,x,y-25,x,y+25);
                }
            }
            using(var pen=new Pen(fg))for(int y=222;y<234;y+=3)g.DrawLine(pen,42,y,486,y);
            if(showClick)using(var pen=new Pen(Color.OrangeRed,2))g.DrawEllipse(pen,click.X-5,click.Y-5,10,10);
            Write(g,"静止重合   "+still.Ratio(),16,342,16,ink,true);
            Write(g,"移动重合   "+moving.Ratio(),270,342,16,ink,true);
            Write(g,"最大偏差   "+still.worst.ToString("F1")+" px",16,371,14,secondary);
            Write(g,"最大偏差   "+moving.worst.ToString("F1")+" px",270,371,14,secondary);
            Write(g,!showClick?"停稳 100 毫秒后点击，再试移动中点击":(lastStill?"静止":"移动")+"   ·   "+(delta.HasValue?
                "X "+delta.Value.X+"    Y "+delta.Value.Y+" px":"未读到位置"),16,398,14,secondary);
            string[] names={"32 px","48 px","64 px","",enabled?"暂停融合":"恢复融合","重置记录"};
            for(int i=0;i<6;i++){
                var r=controls[i];if(r.IsEmpty)continue;
                bool on=i<3 && sizes[i]==engine.lensSize;
                using(var b=new SolidBrush(on?ink:Color.White))g.FillRectangle(b,r);
                Write(g,names[i],r.X+(i<3?12:34),r.Y+9,15,on?Color.White:ink,true);
            }
        }
    }
}
