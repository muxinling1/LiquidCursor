using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using static System.Math;

static partial class GlassSet {
    static readonly string[] names="Arrow Help AppStarting Wait Cross IBeam NWPen No SizeNS SizeWE SizeNWSE SizeNESW SizeAll UpArrow Hand Pin Person".Split();
    static readonly string[] labels="正常选择 帮助选择 后台运行 忙碌 精确选择 文本选择 手写 不可用 垂直调整 水平调整 沿主对角线调整 沿副对角线调整 移动 候选选择 链接选择 位置选择 个人选择".Split();
    const int Frames=36;
    static bool Animated(int i){return i==2 || i==3;}
    static bool Arrow(int i){return i<3 || i>=15;}
    static double Dot(double x,double y,double r){return r-Sqrt(x*x+y*y);}
    static double Ring(double x,double y,double radius,double w){return w-Abs(Dot(x,y,radius));}
    static double Bar(double x,double y,double a,double b,double c,double d,double w){
        double u=c-a,v=d-b;
        double t=Max(0,Min(1,((x-a)*u+(y-b)*v)/(u*u+v*v)));
        return Dot(x-a-u*t,y-b-v*t,w);
    }
    static double Union(double a,double b,double k){
        double h=Max(k-Abs(a-b),0)/k;return Max(a,b)+h*h*k*.25;
    }
    // Tangent envelope of a round bead tapering toward (tx,ty).
    static double Tear(double x,double y,double cx,double cy,double r,double tx,double ty,double tip=.85){
        double dx=tx-cx,dy=ty-cy,len=Sqrt(dx*dx+dy*dy);
        x-=cx;y-=cy;
        double v=(dx*x+dy*y)/len,u=Abs(dy*x-dx*y)/len;
        double k=(r-tip)/len,h=Sqrt(1-k*k);
        double along=h*v-k*u;
        if(along<0)return Dot(u,v,r);
        if(along>h*len)return Dot(u,v-len,tip);
        return r-h*u-k*v;
    }
    static double Ripple(double x,double y,double r,double w){
        return Ring(x,y*2.5,r,w*1.65)/1.65;
    }
    // A pair of swept water wings joins a narrow central filament.
    static double Axis(double x,double y,double len,bool four=false){
        x=Abs(x);y=Abs(y);
        double wing=Tear(x,y,four?6.6:9.4,len-11,four?3.65:4.6,0,len,1.45);
        double shaft=Bar(x,y,0,0,0,len-3,four?2.05:2.32);
        double point=Tear(x,y,0,len-6,4.25,0,len+.5,1.3);
        double d=Union(Union(shaft,point,3),wing,3.2);
        if(!four)d=Union(d,Dot(x,y,5.1),3.8);
        return d;
    }
    static double Vortex(double x,double y,double phase,bool small){
        double t=2*PI*phase,d=-100;
        int count=small?2:3;
        for(int j=0;j<count;j++){
            double a=t+2*PI*j/count,beat=Cos(t*2+j*.75);
            double radius=small?11+5*beat:14+4.7*beat;
            double r=(small?9.4:8.6)-j*.83-1.45*beat;
            double u=x*Cos(a)+y*Sin(a),v=-x*Sin(a)+y*Cos(a);
            double drop=Tear(u,v,radius,0,r,radius*.45,-14-2*beat,1.45);
            d=Union(d,drop,5.5);
        }
        d=Union(d,Dot(x,y,4.7+1.8*Sin(t*2)),5.2);
        if(!small){
            for(int j=0;j<3;j++){
                double a=t+2*PI*j/3+.79;
                d=Max(d,Dot(x-24*Cos(a),y-24*Sin(a),2.9+1.0*Sin(2*t+j)));
            }
        }
        return d;
    }
    static double Field(int i,double x,double y,double t){
        double u=x-32,v=y-32,a=Abs(u),b=Abs(v),d;
        switch(i){
        case 1: // Curl with a pendant question-mark bead.
            u=x-46;v=y-16;
            d=Max(Min(Ring(u,v,10.4,3.8),-v),Min(Ring(u,v,10.4,3.8),u-3));
            d=Union(d,Tear(x,y,36,15,5.35,42,6,1.5),2);
            d=Union(d,Bar(x,y,53.5,23,46,29,3.4),2.6);
            d=Union(d,Bar(x,y,46,29,46,32,3.2),2.5);
            return Max(d,Tear(x,y,46,44,5.35,46,39,1.5));
        case 2:return Vortex((x-46)*1.85,(y-45)*1.85,t,true)/1.85;
        case 3:return Vortex(u,v,t,false);
        case 4: // Four converging drops and a circular sight.
            d=Ring(u,v,14.5,2.05);
            d=Union(d,Max(Tear(a,b,0,23,5.1,0,7),Tear(a,b,23,0,5.1,7,0)),3);
            return Max(d,Dot(u,v,2.25));
        case 5: // Capillary bridge, flared at the ends.
            d=Bar(a,b,0,0,0,21,2.45);
            d=Union(d,Tear(a,b,10.3,23,5.15,0,19,2.1),4.5);
            return Max(d,Dot(a-18.2,b-16.5,2.1));
        case 6: // Fountain nib with a split and round breather hole.
            double along=(x-y+48)*.70710678,across=(x+y-64)*.70710678;
            d=Tear(across,along,0,30,11,0,1,1.4);
            d=Min(d,-Max(Dot(across,along-22,4.1),Bar(across,along,0,4,0,22,1.25)));
            d=Union(d,Tear(across,along,0,56,7.7,0,34,2.5),3.5);
            return Max(d,Dot(across+14,along-47,3.3));
        case 7: // A slashed, hollow rain drop.
            d=Tear(u,v,0,7,19.3,0,-27,1.3);
            d=Min(d,-Tear(u,v,0,7,12.7,0,-14,1));
            d=Union(d,Bar(u,v,-18,-15,17,19,3.5),3);
            return Max(d,Dot(u-19,v+13,3.2));
        case 8:return Axis(u,v,25.5);
        case 9:return Axis(v,u,25.5);
        case 10:return Axis((u-v)*.707107,(u+v)*.707107,31);
        case 11:return Axis((u+v)*.707107,(u-v)*.707107,31);
        case 12:
            d=Union(Axis(u,v,25,true),Axis(v,u,25,true),2);
            return Union(d,Dot(a,b,6.2),2.8);
        case 13: // A rising jet and a small falling satellite.
            d=Tear(a,y,0,39,7.5,0,7,1.65);
            d=Union(d,Tear(a,y,14,24,5.4,0,7,1.65),3.7);
            return Max(d,Dot(a,y-55,4.25));
        case 14: // Hand with a rounded index, scalloped palm and splash.
            d=Tear(x,y,23,10,5.65,23,41,3.7);
            d=Union(d,Tear(x,y,34,25,4.65,34,42,3.8),1.45);
            d=Union(d,Tear(x,y,44,28,4.3,44,44,3.35),1.55);
            d=Union(d,Tear(x,y,53,34,4.2,49,48,3.1),1.55);
            d=Union(d,Tear(x,y,10,33,5.5,28,52,4.8),3);
            d=Union(d,Bar(x,y,30,44,41,44,12.4),4);
            d=Union(d,Dot(x-34,y-49,10.3),4);
            d=Max(d,Tear(x,y,39,10,3.4,34,14,1));
            return Max(d,Dot(x-9,y-17,2.9));
        case 15: // Droplet pin poised above a ripple.
            d=Min(Tear(x,y,46,36,12.7,46,54,1.6),-Dot(x-46,y-36,5.9));
            return Max(d,Ripple(x-46,y-55,13.6,1.6));
        case 16: // Head above a rising wave.
            d=Dot(x-45,y-30,8.5);
            d=Max(d,Union(Tear(x,y,35,53,6.7,46,43,3),Tear(x,y,54,53,6.7,44,43,3),4));
            return Max(d,Dot(x-57,y-18,2.8));
        default:return -99;
        }
    }
    // White Fresnel glints on the round lobes; the triangle uses its original shader.
    static Color Dew(LensPreview.Ray r,int n){
        Color c=Tint(r,n);
        if(r.d<0)return c;
        double facing=Max(0,-.59*r.nx-.807*r.ny);
        double spec=.82*Pow(facing,10)*Exp(-Pow((r.d-1.45)/Max(.8,n*.023),2));
        double opposite=Max(0,.59*r.nx+.807*r.ny);
        double kick=.46*Pow(opposite,5)*Exp(-Pow((r.d-n*.052)/Max(.8,n*.02),2));
        double a=c.A/255.0,light=Min(.97,spec+kick);
        double opacity=light+(1-light)*a;
        if(opacity<.001)return c;
        int grey=Min(255,(int)Round((255*light+c.R*a*(1-light))/opacity));
        return Color.FromArgb((int)Round(255*opacity),grey,grey,grey);
    }
    static Color Tint(LensPreview.Ray r,int n){
        int lo=LensPreview.Shade(r,n,-.65,-.76,0,0);
        int hi=LensPreview.Shade(r,n,-.65,-.76,0xffffff,0xffffff);
        int alpha=255-(((hi>>16&255)-(lo>>16&255))+((hi>>8&255)-(lo>>8&255))+(hi&255)-(lo&255)+1)/3;
        if(alpha<2)return Color.Transparent;
        // Neutralize the blue cast in the preview shadow for colorless native artwork.
        int c=Min(255,((lo>>16&255)+2*(lo>>8&255)+(lo&255))*255/(4*alpha));
        return Color.FromArgb(alpha,c,c,c);
    }
    static Bitmap Render(int i,int n,int f,out Point hot){
        var img=new Bitmap(n,n,PixelFormat.Format32bppArgb);
        hot=new Point(n/2,n/2);
        if(i==6)hot=new Point((int)Round(n*.14),(int)Round(n*.85));
        if(i==13)hot.Y=(int)Round(n*.09);
        if(i==14)hot=new Point((int)Round(n*23.0/64),(int)Round(n*.08));
        if(Arrow(i)){
            int z=(int)Round(n*(i==0?.91:.66));
            int pad=Max(1,n/32);double best=1e9;
            foreach(var r in LensPreview.Shape(z)){
                int x=r.x+pad,y=r.y+pad;
                if(x<0 || y<0 || x>=n || y>=n)continue;
                img.SetPixel(x,y,Tint(r,z));
                double dist=(r.x+.5)*(r.x+.5)+(r.y+.5)*(r.y+.5);
                if(r.d>=.5 && dist<best){best=dist;hot=new Point(x,y);}
            }
        }
        if(i==0)return img;
        double scale=64.0/n,phase=(double)f/Frames;
        for(int y=0;y<n;y++)for(int x=0;x<n;x++){
            double X=(x+.5)*scale,Y=(y+.5)*scale;
            double d=Field(i,X,Y,phase)/scale;
            if(d< -7)continue;
            double dx=Field(i,X-.3,Y,phase)-Field(i,X+.3,Y,phase);
            double dy=Field(i,X,Y-.3,phase)-Field(i,X,Y+.3,phase);
            double l=Max(.001,Sqrt(dx*dx+dy*dy));
            var r=new LensPreview.Ray{x=x,y=y,d=d,nx=dx/l,ny=dy/l};
            var color=Dew(r,n);
            if(Arrow(i)){
                var under=img.GetPixel(x,y);
                if(under.A>0 && d<0 && under.A>=color.A)continue;
            }
            img.SetPixel(x,y,color);
        }
        return img;
    }
    static byte[] Bytes(Action<BinaryWriter> write){
        using(var mem=new MemoryStream())using(var w=new BinaryWriter(mem)){write(w);w.Flush();return mem.ToArray();}
    }
    static byte[] Cur(Bitmap img,Point hot){
        int n=img.Width,stride=((n+31)/32)*4,len=n*n*4+n*stride;
        return Bytes(w=>{
            w.Write((ushort)0);w.Write((ushort)2);w.Write((ushort)1);
            w.Write((byte)n);w.Write((byte)n);w.Write((ushort)0);
            w.Write((ushort)hot.X);w.Write((ushort)hot.Y);w.Write(40+len);w.Write(22);
            w.Write(40);w.Write(n);w.Write(n*2);w.Write((ushort)1);w.Write((ushort)32);
            w.Write(0);w.Write(n*n*4);w.Write(new byte[16]);
            var mask=new byte[stride*n];
            for(int row=0;row<n;row++)for(int x=0;x<n;x++){
                var c=img.GetPixel(x,n-1-row);
                w.Write(c.A==0?0:c.ToArgb());
                if(c.A==0)mask[row*stride+x/8]|=(byte)(128>>(x%8));
            }
            w.Write(mask);
        });
    }
    static void Tag(BinaryWriter w,string id){w.Write(Encoding.ASCII.GetBytes(id));}
    static void Chunk(BinaryWriter w,string name,byte[] data){
        Tag(w,name);w.Write(data.Length);w.Write(data);if(data.Length%2!=0)w.Write((byte)0);
    }
    static byte[] Ani(byte[][] images){
        var payload=Bytes(w=>{
            Tag(w,"ACON");
            Chunk(w,"anih",Bytes(h=>{foreach(int v in new[]{36,Frames,Frames,0,0,0,0,2,1})h.Write(v);}));
            Chunk(w,"LIST",Bytes(l=>{Tag(l,"fram");foreach(var image in images)Chunk(l,"icon",image);}));
        });
        return Bytes(w=>Chunk(w,"RIFF",payload));
    }
    [StructLayout(LayoutKind.Sequential)] struct IconInfo {public int icon,x,y;public IntPtr mask,color;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr LoadImageW(IntPtr mod,string file,uint type,int x,int y,int flags);
    [DllImport("user32.dll")]static extern bool GetIconInfo(IntPtr h,out IconInfo info);
    [DllImport("user32.dll")]static extern bool DestroyCursor(IntPtr h);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
    static void Validate(string file,Point hot,int n){
        IntPtr h=LoadImageW(IntPtr.Zero,file,2,n,n,16);
        if(h==IntPtr.Zero)throw new Exception("Load "+file);
        try{
            IconInfo info;
            if(!GetIconInfo(h,out info))throw new Exception("Info "+file);
            try{
                if(info.icon!=0 || info.x!=hot.X || info.y!=hot.Y)throw new Exception(file+" hotspot "+info.x+","+info.y+" expected "+hot);
                using(var bmp=Image.FromHbitmap(info.color))if(bmp.Width!=n || bmp.Height!=n)throw new Exception("Size "+file);
            }finally{DeleteObject(info.mask);DeleteObject(info.color);}
        }finally{DestroyCursor(h);}
    }
    static void Label(Graphics g,string text,float x,float y,float px,Color color,bool bold=false){
        using(var font=new Font("Microsoft YaHei UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(color))
        using(var format=new StringFormat{Alignment=StringAlignment.Center})
            g.DrawString(text,font,brush,x,y,format);
    }
    static void Poster(string path,Bitmap[] icons){
        using(var poster=new Bitmap(1440,938))
        using(var g=Graphics.FromImage(poster)){
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var white=Color.White;var ink=Color.FromArgb(25,37,61);
            g.Clear(Color.FromArgb(13,22,42));
            Label(g,"D E W     /     0 2",720,28,16,Color.FromArgb(160,206,255),true);
            Label(g,"凝露     /     水滴指针系列",720,59,35,white,true);
            for(int i=0;i<17;i++){
                int j=i==0?0:i+1;
                int ox=36+j%6*228,oy=144+j/6*253,w=i==0?448:220;
                using(var tile=new Bitmap(w,245)){
                    for(int y=0;y<245;y++)for(int x=0;x<w;x++){
                        double u=(x+ox)/1440.0,v=y/245.0;
                        double wave=.5+.5*Sin(7*u-3*v+.7*Cos(v*4+u*9));
                        double shine=Exp(-Pow((v-.39-.14*Sin(u*8))/.085,2));
                        int r,b,c;
                        if(j/6==1){r=(int)(198+40*wave+10*shine);c=r+3;b=Min(255,r+9);}
                        else if(j/6==2){r=(int)(23+29*wave+9*shine);c=r+12;b=r+32;}
                        else{r=(int)(41+65*wave+48*shine);c=(int)(73+64*wave+55*shine);b=(int)(160+49*wave+36*shine);}
                        tile.SetPixel(x,y,Color.FromArgb(r,c,b));
                    }
                    g.DrawImageUnscaled(tile,ox,oy);
                }
                int cx=ox+w/2;var fg=j/6==1?ink:white;
                Label(g,(i+1).ToString("00"),ox+24,oy+14,13,fg);
                g.DrawImageUnscaled(icons[i],cx-32,oy+67);
                Label(g,labels[i],cx,oy+159,19,fg,true);
                Label(g,names[i]+(Animated(i)?".ani":".cur"),cx,oy+194,14,fg);
            }
            poster.Save(path,ImageFormat.Png);
        }
    }
    // Large design proof from the same distance fields, separate from the native-size gallery.
    static void Details(string path){
        using(var sheet=new Bitmap(1200,1310))
        using(var g=Graphics.FromImage(sheet)){
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.FromArgb(9,22,39));
            Label(g,"D E W     /     0 2        +        凝 露",600,27,27,Color.White,true);
            Label(g,"水滴系列     ·     16 款新造型     /     放大示意",600,73,16,Color.FromArgb(167,207,224));
            for(int j=0;j<16;j++){
                int left=20+291*(j%4),top=124+291*(j/4);
                using(var bg=new Bitmap(286,286)){
                    for(int y=0;y<286;y++)for(int x=0;x<286;x++){
                        double u=(left+x)/1200.0,v=(top+y-124)/1164.0;
                        double wave=.5+.5*Sin(6*u+7*v+1.8*Sin(7*u-4*v));
                        double depth=.5+.5*Cos(5*u-8*v);
                        double light=Exp(-Pow((Sin(9*u+6*v+1.6*Sin(7*v))-.3)/.31,2));
                        bg.SetPixel(x,y,Color.FromArgb((int)(18+44*wave+33*light+33*depth),
                            (int)(56+77*wave+38*light+12*depth),(int)(107+71*wave+30*light+30*depth)));
                    }
                    g.DrawImageUnscaled(bg,left,top);
                }
                Point p;
                using(var icon=Render(j+1,152,0,out p))g.DrawImageUnscaled(icon,left+67,top+37);
                Label(g,(j+2).ToString("00"),left+26,top+13,14,Color.White);
                Label(g,labels[j+1],left+143,top+209,20,Color.White,true);
                Label(g,names[j+1],left+143,top+240,14,Color.White);
            }
            sheet.Save(path,ImageFormat.Png);
        }
    }
    static string Data(Bitmap strip){
        using(var mem=new MemoryStream()){
            strip.Save(mem,ImageFormat.Png);return "data:image/png;base64,"+Convert.ToBase64String(mem.ToArray());
        }
    }
    static void Build(){
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"LiquidDrops");
        Directory.CreateDirectory(root);
        var readme=new StringBuilder("凝露 · 水滴指针  /  Windows 原生版\r\n\r\n32、48、64 px 各一套。可先用 Preview.html 查看水滴动画和深浅背景。\r\n将文件夹完整解压到固定位置。需要应用时，在 Windows 鼠标属性的“指针”选项卡中逐项浏览选择文件，另存为新方案。保留原方案以便切回。\r\n原生版用透明度和固定高光表现玻璃，不能实时折射桌面。动画周期 1.2 秒。\r\n\r\n");
        var html=new StringBuilder(@"<!doctype html><html lang=zh-CN><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>凝露 · 17 款指针</title>
<style>*{box-sizing:border-box}body{margin:0 auto;padding:36px 4vw 60px;max-width:1360px;background:#101624;color:#f1f5ff;font:15px 'Microsoft YaHei UI',sans-serif}header{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:14px}h1{font-size:30px;margin:8px 0}small{color:#92caff;letter-spacing:4px}button{font:inherit;padding:9px 15px;border-radius:30px;background:#222e46;border:0;color:inherit;cursor:pointer;margin:3px}button[aria-pressed=true]{background:#a7e2ff;color:#122747}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(174px,1fr));gap:10px;margin-top:28px}article{border-radius:18px;text-align:center;overflow:hidden;background:#1d283e}section{display:grid;place-items:center;height:142px;background:linear-gradient(145deg,#263777,#6198d9 37%,#997bc7 64%,#3c408b)}.light section{background:#f7f8fa}.dark section{background:#11151e}.lines section{background:repeating-linear-gradient(100deg,#aab4c2 0 1px,#f8f9fd 1px 8px)}i{display:block;width:var(--s);height:var(--s);background-size:auto 100%;background-repeat:no-repeat}i.spin{animation:orbit 1.2s steps(36) infinite}@keyframes orbit{to{background-position:calc(-36 * var(--s)) 0}}.stop i{animation-play-state:paused}h3{margin:14px 0 5px;font-size:16px}p{color:#a8b8d0;font-size:13px;margin:0 0 15px}footer{color:#afbeda;margin-top:24px;line-height:1.9}</style>
<header><div><small>DEW   /   02</small><h1>凝露 · 水滴指针</h1></div><div id=bg><button aria-pressed=true>流光</button><button>浅色</button><button>深色</button><button>细线</button></div><div id=size><button>32 px</button><button>48 px</button><button aria-pressed=true>64 px</button></div><button id=pause>暂停水滴</button></header><main style='--s:64px'>");
        var poster=new Bitmap[17];
        var sprites=new string[17,3];
        int index=0;
        foreach(int n in new[]{32,48,64}){
            var folder=Path.Combine(root,n+"px");Directory.CreateDirectory(folder);
            for(int i=0;i<17;i++){
                string file=(i+1).ToString("00")+"-"+names[i]+(Animated(i)?".ani":".cur");
                if(n==32)readme.AppendLine(labels[i]+"    "+file);
                int count=Animated(i)?Frames:1;
                var frames=new byte[count][];Point hot=Point.Empty;
                using(var strip=new Bitmap(n*count,n))
                using(var g=Graphics.FromImage(strip)){
                    g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                    for(int f=0;f<count;f++){
                        Point pt;
                        using(var bmp=Render(i,n,f,out pt)){
                            if(f>0 && pt!=hot)throw new Exception("Animated hotspot changed");
                            hot=pt;frames[f]=Cur(bmp,hot);
                            g.DrawImageUnscaled(bmp,f*n,0);
                            if(n==64 && f==0)poster[i]=(Bitmap)bmp.Clone();
                        }
                    }
                    sprites[i,index]=Data(strip);
                }
                var path=Path.Combine(folder,file);
                File.WriteAllBytes(path,count==1?frames[0]:Ani(frames));
                Validate(path,hot,n);
            }
            index++;
        }
        for(int i=0;i<17;i++){
            html.Append("<article><section><i class='"+(Animated(i)?"spin":"")+"' data-a='"+sprites[i,0]+"' data-b='"+sprites[i,1]+"' data-c='"+sprites[i,2]+"'></i></section><h3>"+labels[i]+"</h3><p>"+names[i]+(Animated(i)?".ani":".cur")+"</p></article>");
        }
        html.Append(@"</main><footer>17 个系统状态 · 15 款静态指针 · 2 款循环动画<br>原生版使用半透明玻璃与固定高光。切换背景可检查轮廓，预览不会更改系统设置。</footer>
<script>const grid=document.querySelector('main');function group(id,fn,k){const bs=Array.from(document.querySelectorAll('#'+id+' button'));bs.forEach((b,i)=>b.onclick=()=>{bs.forEach(e=>e.setAttribute('aria-pressed',e===b));fn(i)});bs[k].click()}
group('bg',i=>document.body.className=['','light','dark','lines'][i],0);
group('size',i=>{grid.style.setProperty('--s',[32,48,64][i]+'px');document.querySelectorAll('i').forEach(e=>e.style.backgroundImage='url('+e.dataset['abc'[i]]+')')},2);
const pause=document.getElementById('pause');pause.onclick=()=>pause.textContent=grid.classList.toggle('stop')?'继续水滴':'暂停水滴';</script></html>");
        File.WriteAllText(Path.Combine(root,"Preview.html"),html.ToString(),Encoding.UTF8);
        File.WriteAllText(Path.Combine(root,"使用说明.txt"),readme.ToString(),Encoding.UTF8);
        Poster(Path.Combine(root,"Gallery.png"),poster);
        Details(Path.Combine(root,"Details.png"));
        foreach(var bmp in poster)bmp.Dispose();
    }
    [STAThread] public static int Main(){
        try{Build();Console.WriteLine("PASS 51 Windows cursor loads, sizes and hotspots");return 0;}
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
