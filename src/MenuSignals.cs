using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;

static partial class Observer {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd,StringBuilder buffer,int size);
    [DllImport("user32.dll")] static extern IntPtr GetWindowLongPtrW(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint cmd);
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent,IntPtr child);
    static readonly StringBuilder className=new StringBuilder(64);
    static bool MenuClass(IntPtr h){
        if(h==IntPtr.Zero)return false;
        return GetClassName(h,className,className.Capacity)==6 && className.ToString()=="#32768";
    }
    enum Relax { None, SameProcessWindow, EmbeddedChild }
    static Relax Alternative(Difference diff,bool normal,bool child){
        if(!normal)return Relax.None;
        if(diff==Difference.Root)return Relax.SameProcessWindow;
        if(child && (diff==Difference.Thread || diff==(Difference.Process|Difference.Thread)))return Relax.EmbeddedChild;
        return Relax.None;
    }
    static Relax CheckWindow(Sample s,IntPtr fg,IntPtr hit){
        if(s.difference==Difference.None || s.shape!=Shape.Arrow || !s.valid)return Relax.None;
        long style=GetWindowLongPtrW(s.root,-16).ToInt64();
        long ex=GetWindowLongPtrW(s.root,-20).ToInt64();
        // Require a captioned, unowned top-level surface. No popups, tools or no-activate windows.
        bool normal=(style&0xc0c00000L)==0x00c00000 && (ex&0x08000080)==0 && GetWindow(s.root,4)==IntPtr.Zero;
        bool child=s.root==fg && hit!=fg && IsChild(fg,hit) && (GetWindowLongPtrW(hit,-16).ToInt64()&0x40000000)!=0;
        return Alternative(s.difference,normal,child);
    }

    // Only event types are consumed. No names, element properties or input events.
    sealed class MenuSignals : IDisposable {
        delegate void WinEvent(IntPtr hook,uint code,IntPtr hwnd,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,WinEvent fn,uint pid,uint tid,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        readonly WinEvent callback;
        readonly AutoResetEvent stop=new AutoResetEvent(false);
        readonly Thread worker;
        readonly IntPtr hook;
        volatile string status="starting";
        internal sealed class Signal {
            long opened;
            internal int starts,ends,expired;
            internal void Clear(){lock(this)opened=0;}
            internal void Set(bool show,long now){
                lock(this){
                    if(show){starts++;opened=now;}
                    else {ends++;opened=0;}
                }
            }
            internal bool Live(long now){
                lock(this){
                    if(opened!=0 && now-opened>=15*Stopwatch.Frequency){expired++;opened=0;}
                    return opened!=0;
                }
            }
            public override string ToString(){lock(this)return starts+"/"+ends+"/"+expired;}
        }
        readonly Signal menu=new Signal(),popup=new Signal(),uia=new Signal();
        internal MenuSignals(){
            callback=OnWinEvent;
            // EVENT_SYSTEM_MENUSTART through MENUPOPUPEND, out-of-context, skip our process.
            hook=SetWinEventHook(4,7,IntPtr.Zero,callback,0,0,2);
            worker=new Thread(Listen){IsBackground=true};
            worker.SetApartmentState(ApartmentState.MTA);
            worker.Start();
        }
        void OnWinEvent(IntPtr h,uint code,IntPtr hwnd,int obj,int child,uint tid,uint time){
            long now=Stopwatch.GetTimestamp();
            if(code==4 || code==5)menu.Set(code==4,now);
            if(code==6 || code==7)popup.Set(code==6,now);
            if(code==5)popup.Clear();
        }
        void Listen(){
            AutomationEventHandler handler=(sender,e)=>uia.Set(e.EventId==AutomationElement.MenuOpenedEvent,Stopwatch.GetTimestamp());
            AutomationElement root=null;
            bool opened=false,closed=false;
            try{
                root=AutomationElement.RootElement;
                var cache=new CacheRequest{AutomationElementMode=AutomationElementMode.None};
                using(cache.Activate()){
                    Automation.AddAutomationEventHandler(AutomationElement.MenuClosedEvent,root,TreeScope.Subtree,handler);
                    closed=true;
                    Automation.AddAutomationEventHandler(AutomationElement.MenuOpenedEvent,root,TreeScope.Subtree,handler);
                    opened=true;
                }
                status="ready";
                stop.WaitOne();
            }catch(Exception ex){status=ex.GetType().Name;}
            finally{
                try{
                    if(opened)Automation.RemoveAutomationEventHandler(AutomationElement.MenuOpenedEvent,root,handler);
                    if(closed)Automation.RemoveAutomationEventHandler(AutomationElement.MenuClosedEvent,root,handler);
                }catch(Exception ex){status=ex.GetType().Name;}
            }
        }
        internal void Apply(ref Sample s){
            long now=Stopwatch.GetTimestamp();
            s.nativeMenu=s.menu;
            s.eventMenu=menu.Live(now)|popup.Live(now);
            s.uiaMenu=uia.Live(now);
            s.menu|=s.classMenu || s.eventMenu || s.uiaMenu;
        }
        internal string Summary(){
            return "listeners win="+(hook!=IntPtr.Zero)+" uia="+status+" start/end/timeout menu="+menu+" popup="+popup+" uiaMenu="+uia;
        }
        public void Dispose(){
            if(hook!=IntPtr.Zero)UnhookWinEvent(hook);
            GC.KeepAlive(callback);
            stop.Set();
            if(worker.Join(600))stop.Dispose();
        }
    }
}
