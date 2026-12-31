using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.IO;
using static System.Math;

// Stand-alone optical preview. All texture samples come from our generated panels.
sealed class LensPreview : Form {
    const int W=1080,H=670,P=328,PanelY=108,PH=418;
    readonly Bitmap backdrop=new Bitmap(W,H,PixelFormat.Format32bppArgb);
    readonly Bitmap frame=new Bitmap(W,H,PixelFormat.Format32bppArgb);
    readonly int[] src=new int[W*H],dst=new int[W*H];
    readonly Timer tick=new Timer{Interval=32};
    readonly Stopwatch watch=new Stopwatch();
    readonly int[] sizes={32,48,96,144};
    int sizeIndex=3;
    double strength=.5,dx,dy,lx=-.65,ly=-.76;
    bool play;
    readonly Rectangle[] buttons={new Rectangle(32,585,78,40),new Rectangle(116,585,78,40),
        new Rectangle(200,585,78,40),new Rectangle(284,585,78,40),new Rectangle(390,585,104,40),
        new Rectangle(500,585,104,40),new Rectangle(610,585,104,40),new Rectangle(758,585,164,40),new Rectangle(930,585,118,40)};
    static readonly Color ink=Color.FromArgb(22,31,48),muted=Color.FromArgb(77,93,114);
    protected override bool ShowWithoutActivation {get{return true;}}
    static double Sat(double v){return Max(0,Min(1,v));}
    static int RGB(double r,double g,double b){
        return unchecked((int)0xff000000)|((int)(Sat(r/255)*255+.5)<<16)|((int)(Sat(g/255)*255+.5)<<8)|(int)(Sat(b/255)*255+.5);
    }
    static int Mix(int a,int b,double t){
        return RGB(((a>>16)&255)*(1-t)+((b>>16)&255)*t,((a>>8)&255)*(1-t)+((b>>8)&255)*t,(a&255)*(1-t)+(b&255)*t);
    }
    static int LeftAt(int i){return 32+344*i;}
    static void Copy(Bitmap b,int[] data,bool write){
        var map=b.LockBits(new Rectangle(0,0,W,H),write?ImageLockMode.WriteOnly:ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{if(map.Stride!=W*4)throw new Exception("stride");
            if(write) Marshal.Copy(data,0,map.Scan0,data.Length);
            else Marshal.Copy(map.Scan0,data,0,data.Length);
        }finally{b.UnlockBits(map);}
    }
    static void TextAt(Graphics g,string text,float x,float y,float size,Color c,bool bold=false,string family="Microsoft YaHei UI"){
        using(var f=new Font(family,size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(c)) g.DrawString(text,f,brush,x,y);
    }
    static GraphicsPath RoundRect(Rectangle r,int radius){
        var p=new GraphicsPath();int d=radius*2;
        p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
    static double Bell(double x){return Exp(-x*x);}
    static int Silk(double u,double v){
        double h=v+.48*u+.13*Sin(4*u+v*2);
        int c=Mix(0x132258,0x6064ec,Sat(.13+u*.74+v*.36));
        c=Mix(c,0x39e0ee,.94*Bell((h-.42)/.16));
        c=Mix(c,0xdafafa,.80*Bell((h-.54)/.058));
        c=Mix(c,0x2924ac,.85*Bell((h-.66)/.098));
        c=Mix(c,0xdc91ff,.95*Bell((h-.88)/.13));
        c=Mix(c,0xffcbbd,.96*Bell((h-1.04)/.085));
        c=Mix(c,0x441baa,.92*Bell((h-1.19)/.20));
        return c;
    }
    void BackgroundArt(){
        using(var g=Graphics.FromImage(backdrop)){
            g.Clear(Color.FromArgb(242,245,249));g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            TextAt(g,"液态玻璃",30,24,30,ink,true);
            TextAt(g,"主指针预览     /     将鼠标移入任一画面，三枚大箭头会同步移动。下方小箭头固定为 32 px。",32,69,15,muted);
            TextAt(g,"LIQUID   /   01",904,33,18,muted,true,"Segoe UI");
            for(int i=0;i<3;i++){
                int x=LeftAt(i); var state=g.Save();
                using(var p=RoundRect(new Rectangle(x,PanelY,P,PH),18)){
                    g.SetClip(p);g.TranslateTransform(x,PanelY);
                }
                if(i==0){
                    using(var silk=new Bitmap(P,PH)){
                        for(int y=0;y<PH;y++)for(int j=0;j<P;j++)silk.SetPixel(j,y,Color.FromArgb(Silk((double)j/P,(double)y/PH)));
                        g.DrawImageUnscaled(silk,0,0);
                    }
                    using(var pen=new Pen(Color.FromArgb(90,255,255,255),1))
                        for(int n=0;n<8;n++)g.DrawBezier(pen,-30,350+n*9,150,348+n*5,165,158+n*9,380,103+n*11);
                } else if(i==1){
                    g.FillRectangle(Brushes.White,0,0,P,PH);
                    TextAt(g,"DESIGN    /    NOTES",21,24,13,muted,true,"Segoe UI");
                    TextAt(g,"透明与光",19,63,28,ink,true);
                    string[] lines={"清晨，阳光穿过半开的窗。","一块透明玻璃落在纸面上，","字迹顺着边缘轻轻弯曲。","光线在转角处汇聚，又沿着","薄薄的轮廓消散。"};
                    for(int j=0;j<lines.Length;j++)TextAt(g,lines[j],20,121+j*30,17,ink);
                    g.DrawLine(Pens.Gainsboro,22,296,305,296);
                    TextAt(g,"Aa   Bb   Cc   012345",21,325,24,ink,true,"Segoe UI");
                    TextAt(g,"正文示例   ·   17 px",21,374,13,muted);
                } else {
                    using(var fill=new LinearGradientBrush(new Point(0,0),new Point(320,405),Color.FromArgb(13,19,34),Color.FromArgb(25,38,61)))g.FillRectangle(fill,0,0,P,PH);
                    using(var grid=new Pen(Color.FromArgb(32,200,225,255))){
                        for(int j=4;j<P;j+=20)g.DrawLine(grid,j,0,j,PH);
                        for(int j=0;j<PH;j+=20)g.DrawLine(grid,0,j,P,j);
                    }
                    for(int k=0;k<3;k++)using(var pen=new Pen(new[]{Color.FromArgb(65,222,226),Color.FromArgb(186,148,255),Color.FromArgb(255,173,110)}[k],k==0?2:1)){
                        var pts=new PointF[331];
                        for(int j=0;j<pts.Length;j++)pts[j]=new PointF(j,(float)(176+25*k+43*Sin(.025*j+1.85*k)+14*Cos(.052*j+.4*k)));
                        g.DrawLines(pen,pts);
                        g.DrawBezier(pen,0,360+20*k,150,290+8*k,168,390-19*k,328,335+22*k);
                    }
                    TextAt(g,"WAVEFORM",20,22,13,Color.LightSteelBlue,true,"Segoe UI");
                    TextAt(g,"01  /  03",245,22,13,Color.LightSteelBlue,false,"Segoe UI");
                }
                g.Restore(state);
            }
            string[] labels={"01    流光壁纸","02    浅色文档","03    深色细线"};
            for(int i=0;i<3;i++) TextAt(g,labels[i],LeftAt(i),537,15,ink,true);
            TextAt(g,"指针尺寸",32,635,13,muted);
            TextAt(g,"边缘折射上限   ·   2 px 用于放大观察",390,635,13,muted);
            TextAt(g,"仅在预览窗口内生效",758,635,13,muted);
        }
        Copy(backdrop,src,false);
    }

    // Rounded navigation arrow. Cache the signed edge distance and its normal.
    internal struct Ray {public int x,y;public double d,nx,ny;}
    static readonly System.Collections.Generic.Dictionary<int,Ray[]> maps=new System.Collections.Generic.Dictionary<int,Ray[]>();
    internal static Ray[] Shape(int size){
        if(maps.ContainsKey(size))return maps[size];
        var a=new[]{new PointF(0,0),new PointF(.98f,.61f),new PointF(.515f,.665f),new PointF(.305f,1.02f)};
        var q=new System.Collections.Generic.List<PointF>();
        for(int i=0;i<4;i++){
            var b=a[i];var prev=a[(i+3)%4];var next=a[(i+1)%4];
            double cut=(i==2?.035:.056);
            for(int j=0;j<=8;j++){
                double t=j/8.0,px=prev.X-b.X,py=prev.Y-b.Y,ux=next.X-b.X,uy=next.Y-b.Y;
                double r=(1-t)*(1-t)*cut/Sqrt(px*px+py*py),s=t*t*cut/Sqrt(ux*ux+uy*uy);
                q.Add(new PointF((float)((b.X+r*px+s*ux)*size),(float)((b.Y+r*py+s*uy)*size)));
            }
        }
        var list=new System.Collections.Generic.List<Ray>();
        for(int y=-16;y<size+20;y++)for(int x=-16;x<size+20;x++){
            double u=x+.5,v=y+.5,min=1e8,nx=0,ny=0;bool inside=false;
            for(int j=0;j<q.Count;j++){
                var b=q[j];var c=q[(j+1)%q.Count];double ex=c.X-b.X,ey=c.Y-b.Y;
                double t=Sat(((u-b.X)*ex+(v-b.Y)*ey)/(ex*ex+ey*ey));
                double rx=u-b.X-ex*t,ry=v-b.Y-ey*t,dist=rx*rx+ry*ry;
                if(dist<min){min=dist;nx=rx;ny=ry;}
                if((b.Y>v)!=(c.Y>v) && u<b.X+(v-b.Y)*ex/ey)inside=!inside;
            }
            double d=(inside?1:-1)*Sqrt(min);
            if(d< -14)continue;
            list.Add(new Ray{x=x,y=y,d=d,nx=-nx/(d==0?.001:d),ny=-ny/(d==0?.001:d)});
        }
        return maps[size]=list.ToArray();
    }
    int Sample(double x,double y){
        int u=(int)x,v=(int)y,i=v*W+u;
        return Mix(Mix(src[i],src[i+1],x-u),Mix(src[i+W],src[i+W+1],x-u),y-v);
    }
    internal static double Profile(double distance,int size){
        return Bell((Max(0,distance)/Max(2.4,size*.065)-.2)/.60);
    }
    internal static int Shade(Ray r,int size,double lightX,double lightY,int bg,int c){
        double rim=Max(2.4,size*.065),blur=Max(2,size*.042),edge=Max(.65,size*.009);
        double d=r.d,cos=r.nx*lightX+r.ny*lightY;
        double sd=Max(0,-d-r.ny*blur*.65);
        int shadow=Mix(bg,0x030918,.26*Bell(sd/blur)+.19*Bell(sd/(blur*.32)));
        if(d<-.5)return shadow;
        double depth=Max(0,d)/rim;
        c=Mix(c,0xffffff,.055+.11*Bell((depth-.35)/.36)+.06*Bell((r.x*.65+r.y*.76-size*.42)/(size*.16)));
        c=Mix(c,0x071326,(.12+.28*Sat(-cos))*Bell((depth-.82)/.36));
        c=Mix(c,0x0a1422,.69*Sat(1.4-d/edge));
        double glint=.49+.47*Pow(Sat(cos),3)+.36*Pow(Sat(-cos),7);
        c=Mix(c,0xffffff,glint*Bell((d-1.55*edge)/(edge*.87)));
        c=Mix(c,0xffffff,.80*Bell((depth-.47)/.23)*Pow(Sat(cos),6));
        c=Mix(c,0xffffff,.55*Bell((depth-.88)/.15)*Pow(Sat(-cos),4));
        return Mix(shadow,c,Sat(d+.5));
    }
    void Lens(int ox,int oy,int size,double power,double lightX,double lightY){
        foreach(var r in Shape(size)){
            int x=ox+r.x,y=oy+r.y,i=y*W+x;
            double amount=power*Profile(r.d,size);
            int c=Sample(x-r.nx*amount,y-r.ny*amount);
            dst[i]=Shade(r,size,lightX,lightY,src[i],c);
        }
    }
    void Render(){
        Array.Copy(src,dst,src.Length);
        int size=sizes[sizeIndex];
        for(int i=0;i<3;i++){
            Lens(LeftAt(i)+164-size/2+(int)dx,PanelY+177-size/2+(int)dy,size,strength,lx,ly);
            Lens(LeftAt(i)+148,PanelY+326,32,strength,-.65,-.76);
        }
        Copy(frame,dst,true);
    }
    void ControlsArt(Graphics g){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        string[] titles={"32 px","48 px","96 px","144 px","关闭","0.5 px","2 px",play?"暂停演示":"自动演示","居中"};
        for(int i=0;i<9;i++){
            var r=buttons[i];
            bool active=i==sizeIndex || i==(strength==0?4:strength==.5?5:6) || i==7;
            using(var p=RoundRect(r,11))
            using(var fill=new SolidBrush(active?ink:Color.White))
            using(var fg=new SolidBrush(active?Color.White:ink))
            using(var f=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center}){
                g.FillPath(fill,p);g.DrawString(titles[i],f,fg,r,fmt);
            }
        }
    }
    void PaintFrame(Graphics g){g.DrawImageUnscaled(frame,0,0);ControlsArt(g);}
    protected override void OnPaint(PaintEventArgs e){PaintFrame(e.Graphics);}
    void CenterLens(){dx=dy=0;lx=-.65;ly=-.76;}
    void MoveLens(double x,double y){
        double vx=x-dx,vy=y-dy,k=Sqrt(vx*vx+vy*vy);
        if(k>.05){lx=lx*.82+.18*vx/k;ly=ly*.82+.18*vy/k;}
        dx=x;dy=y;Render();Invalidate(new Rectangle(0,PanelY,W,PH));
    }
    LensPreview(){
        Text="液态玻璃   /   主指针预览";AutoScaleMode=AutoScaleMode.None;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        ClientSize=new Size(W,H);StartPosition=FormStartPosition.CenterScreen;DoubleBuffered=true;
        BackgroundArt();Render();
        MouseMove+=delegate(object sender,MouseEventArgs e){
            if(play || e.Y<PanelY || e.Y>=PanelY+PH)return;
            for(int i=0;i<3;i++){
                int x=e.X-LeftAt(i);if(x<0 || x>=P) continue;
                MoveLens((x-164)*.44,(e.Y-PanelY-PH/2)*.30);
            }
        };
        MouseClick+=delegate(object sender,MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;
            for(int i=0;i<9;i++)if(buttons[i].Contains(e.Location)){
                if(i<4)sizeIndex=i;
                else if(i<7)strength=i==4?0:i==5?.5:2;
                else if(i==7){play=!play;if(play)watch.Restart();}
                else{play=false;CenterLens();}
                tick.Enabled=play;Render();Invalidate();break;
            }
        };
        tick.Tick+=delegate{if(WindowState!=FormWindowState.Minimized){
            double t=watch.Elapsed.TotalSeconds;
            MoveLens(68*Sin(t*1.35),60*Sin(t*1.95));
        }};
    }
    protected override void Dispose(bool disposing){
        if(disposing){tick.Dispose();frame.Dispose();backdrop.Dispose();}
        base.Dispose(disposing);
    }
    void Check(){
        foreach(int size in sizes){
            int count=0;double max=0;
            foreach(var r in Shape(size)){
                if(r.d<0)continue;
                count++;double shift=.5*Bell((r.d/Max(2.4,size*.065)-.2)/.60);
                max=Max(max,shift*Sqrt(r.nx*r.nx+r.ny*r.ny));
            }
            if(count<size*size*.1 || max>.500001 || max<.47)throw new Exception("Lens geometry");
            Console.WriteLine("size="+size+" inside="+count+" max="+max);
        }
        for(int n=0;n<sizes.Length;n++){
            sizeIndex=n;CenterLens();strength=0;Render();var plain=(int[])dst.Clone();
            strength=.5;Render();int changed=0;
            for(int i=0;i<dst.Length;i++)if(dst[i]!=plain[i])changed++;
            if(changed==0)throw new Exception("No refraction");
            for(int panel=0;panel<3;panel++){
                int delta=0;
                for(int y=PanelY+80;y<PanelY+270;y++)for(int x=LeftAt(panel);x<LeftAt(panel)+P;x++)
                    if(dst[y*W+x]!=plain[y*W+x])delta++;
                Console.WriteLine("panel="+panel+" active pixels="+delta);
            }
            Console.WriteLine("size="+sizes[n]+" refracted pixels="+changed);
            strength=2;dx=73;dy=80;Render();dx=-73;dy=-80;Render();
        }
        CenterLens();sizeIndex=3;strength=.5;Render();
        using(var output=new Bitmap(W,H)){
            using(var g=Graphics.FromImage(output))PaintFrame(g);
            output.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TrianglePreview.png"),ImageFormat.Png);
        }
        Console.WriteLine("PASS generated background only; no desktop capture");
    }
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [STAThread] static int Main(string[] args){
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        try{
            using(var demo=new LensPreview()){
                if(Array.IndexOf(args,"--check")>=0)demo.Check();
                else Application.Run(demo);
            }
            return 0;
        }catch(Exception e){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview-error.log"),e.ToString());return 1;}
    }
}
