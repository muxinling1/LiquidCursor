using System;
using System.Windows.Forms;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Windows.UI.Composition;
using System.Numerics;

partial class Probe {
    void MeasureDispatch() {
        var ticks=new List<double>();
        double last=0,work=0;
        var sw=Stopwatch.StartNew();
        FramePulse driver=null;
        Action sample=delegate{
            double start=sw.Elapsed.TotalMilliseconds;
            if(last!=0)ticks.Add(start-last);
            last=start;
            ChangeLight((lightIndex+3)%Directions);
            work+=sw.Elapsed.TotalMilliseconds-start;
            if(start>=1800)driver.Stop();
        };
        using(driver=new FramePulse(sample)){
            driver.Run();
            Log(driver.Stats());
        }
        if(ticks.Count<5)throw new Exception("No timing samples");
        ticks.Sort();double sum=0;foreach(double v in ticks)sum+=v;
        Log("BENCH hidden: ticks="+ticks.Count+" meanMs="+(sum/ticks.Count).ToString("F3")+
            " p95Ms="+ticks[(int)(ticks.Count*.95)].ToString("F3")+" lightingUs="+(1000*work/(ticks.Count+1)).ToString("F2"));
    }
}

[ComImport,Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ILensGraphics {
    void SurfaceForHandle(IntPtr handle,out IntPtr surface);
    void SurfaceForSwapChain(IntPtr swap,out IntPtr surface);
    void CreateGraphicsDevice(IntPtr device,out IntPtr graphics);
}
[ComImport,Guid("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ILensDraw {
    void BeginDraw(IntPtr rect,ref Guid iid,out IntPtr surface,out System.Drawing.Point offset);
    void EndDraw();
}

// Upload only generated lens pixels, never desktop content. The composition
// atlas can supply a nonzero offset, so restrict every upload to its tile.
partial class Probe {
    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(IntPtr adapter,uint type,IntPtr software,uint flags,
        IntPtr levels,uint count,uint sdk,out IntPtr device,out uint level,out IntPtr context);
    [StructLayout(LayoutKind.Sequential)]
    struct Box {public int left,top,front,right,bottom,back;}
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void Upload(IntPtr context,IntPtr resource,uint subresource,ref Box box,
        IntPtr pixels,uint pitch,uint depth);
    IntPtr gpu,immediate;
    Upload upload;
    CompositionGraphicsDevice atlas;
    void InitTextures() {
        uint level;
        // WARP is used only to initialize static BGRA surfaces. The hardware
        // upload path stalled on device release on the target machine.
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,32,IntPtr.Zero,0,7,out gpu,out level,out immediate));
        // ID3D11DeviceContext::UpdateSubresource (d3d11.h, slot 48).
        var slot=Marshal.ReadIntPtr(Marshal.ReadIntPtr(immediate),48*IntPtr.Size);
        upload=Marshal.GetDelegateForFunctionPointer<Upload>(slot);
        IntPtr ptr;
        ((ILensGraphics)(object)compositor).CreateGraphicsDevice(gpu,out ptr);
        try {atlas=(CompositionGraphicsDevice)Marshal.GetObjectForIUnknown(ptr);}
        finally {Marshal.Release(ptr);}
    }
    void ReleaseTextures(){
        if(atlas!=null)atlas.Dispose();
        if(immediate!=IntPtr.Zero)Marshal.Release(immediate);
        if(gpu!=IntPtr.Zero)Marshal.Release(gpu);
    }
    CompositionSurfaceBrush Texture(int[] data) {
        if(data.Length!=Tile*Tile)throw new ArgumentException("Invalid tile size");
        var surf=Part(atlas.CreateDrawingSurface(new Windows.Foundation.Size(Tile,Tile),
            Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,
            Windows.Graphics.DirectX.DirectXAlphaMode.Premultiplied));
        var drawing=(ILensDraw)(object)surf;
        var iid=new Guid("CAFCB56C-6AC3-4889-BF47-9E23BBD260EC"); // IDXGISurface
        IntPtr dx;System.Drawing.Point origin;
        drawing.BeginDraw(IntPtr.Zero,ref iid,out dx,out origin);
        try{
            var texture=new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C");
            IntPtr tex; Marshal.ThrowExceptionForHR(Marshal.QueryInterface(dx,ref texture,out tex));
            try{
                var box=new Box{left=origin.X,top=origin.Y,right=origin.X+Tile,bottom=origin.Y+Tile,back=1};
                var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
                try{upload(immediate,tex,0,ref box,pin.AddrOfPinnedObject(),Tile*4,0);}
                finally{pin.Free();}
            }finally{Marshal.Release(tex);}
        }finally{Marshal.Release(dx);drawing.EndDraw();}
        var brush=Part(compositor.CreateSurfaceBrush(surf));
        brush.Stretch=CompositionStretch.None;
        brush.BitmapInterpolationMode=CompositionBitmapInterpolationMode.NearestNeighbor;
        return brush;
    }
    readonly CompositionSurfaceBrush[] lights=new CompositionSurfaceBrush[Directions];
    SpriteVisual skin;
    static int PackColor(Windows.UI.Color c){
        int a=c.A;
        return (a<<24)|(((c.R*a+127)/255)<<16)|(((c.G*a+127)/255)<<8)|((c.B*a+127)/255);
    }
    void CacheLighting(){
        int[] pixels=new int[Tile*Tile];
        foreach(var r in LensPreview.Shape(lensSize))
            if(Pad+r.x<0 || Pad+r.y<0 || Pad+r.x>=Tile || Pad+r.y>=Tile)throw new Exception("Tile bounds");
        for(int d=0;d<Directions;d++) {
            foreach(var r in LensPreview.Shape(lensSize))
                pixels[(Pad+r.y)*Tile+Pad+r.x]=PackColor(Tint(r,lensSize,d));
            lights[d]=Texture(pixels);
        }
        skin=Part(compositor.CreateSpriteVisual());
        skin.Size=new Vector2(Tile,Tile);skin.Brush=lights[lightIndex];
        lensRoot.Children.InsertAtTop(skin);
    }
    void MaskEdges(int[,] region){
        var masks=new int[4][];
        for(int k=0;k<4;k++)masks[k]=new int[Tile*Tile];
        for(int y=0;y<Tile;y++)for(int x=0;x<Tile;x++){
            int code=region[x,y]-1;
            if(code<0)continue;
            int a=((code/4+1)*255+2)/4;
            masks[code%4][y*Tile+x]=a<<24;
        }
        for(int k=0;k<4;k++){
            if(optical[k]==null)continue;
            var mask=Texture(masks[k]);
            var brush=Part(compositor.CreateMaskBrush());
            brush.Mask=mask;brush.Source=optical[k];
            var layer=Part(compositor.CreateSpriteVisual());layer.Size=lensRoot.Size;
            layer.Brush=brush;
            if(brush.Source!=optical[k] || brush.Mask!=mask)throw new Exception("E binding failed");
            refraction.Children.InsertAtTop(layer);
        }
    }
}

// Wait for either the next private timer deadline or a UI message.
// No queue of old positions and no blocking of tray input.
sealed class FramePulse : IDisposable {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWaitableTimerExW(IntPtr security,string name,uint flags,uint access);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr callback,IntPtr arg,bool resume);
    readonly Action callback;
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint MsgWaitForMultipleObjectsEx(uint count,IntPtr[] handles,uint timeout,uint mask,uint flags);
    readonly IntPtr[] handles=new IntPtr[1];

    readonly Microsoft.Win32.SafeHandles.SafeWaitHandle pulse;

    readonly int[] histogram=new int[101];
    int samples;
    long previous,elapsed,work;
    bool stopping;
    internal bool Paused;
    internal FramePulse(Action tick){
        callback=tick;
        IntPtr handle=CreateWaitableTimerExW(IntPtr.Zero,null,2,0x100002);
        if(handle==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        pulse=new Microsoft.Win32.SafeHandles.SafeWaitHandle(handle,true);
        handles[0]=handle;
    }

    void Arm(){
        long due=Paused?-1000000L:-60000L;
        if(!SetWaitableTimer(handles[0],ref due,0,IntPtr.Zero,IntPtr.Zero,false))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
    internal void Run(){
        Arm();
        while(!stopping) {
            Application.DoEvents();
            if(stopping)break;
            uint status=MsgWaitForMultipleObjectsEx(1,handles,200,0x04FF,0);
            if(status==0xffffffff)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            if(status!=0)continue;
            Arm();
            if(Paused){previous=0;continue;}
            long t=Stopwatch.GetTimestamp();
            if(previous>0){
                long delta=t-previous;elapsed+=delta;samples++;
                histogram[MinIndex(delta)]++;
            }
            previous=t;
            callback();
            work+=Stopwatch.GetTimestamp()-t;
        }
    }
    static int MinIndex(long delta){return (int)Math.Min(100,Math.Round(delta*1000.0/Stopwatch.Frequency));}
    internal string Stats(){
        int p95=0,total=0;
        for(;p95<100;p95++){total+=histogram[p95];if(total>=samples*.95)break;}
        return "dispatches="+samples+" meanMs="+(1000.0*elapsed/Stopwatch.Frequency/Math.Max(1,samples)).ToString("F2")+
            " approxP95Ms="+p95+" workUs="+(1e6*work/Stopwatch.Frequency/(samples+1)).ToString("F1");
    }
    internal void Stop(){
        if(stopping)return;
        stopping=true;
    }
    public void Dispose(){Stop();pulse.Dispose();}
}
