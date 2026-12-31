using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using static System.Math;

static class CollectionEntry {
    public static int Main(string[] args){
        try{GlassSet.ExportCollection(args[0]);return 0;}
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}

static partial class GlassSet {
    // Separate optical centers, measured on the user's 1228 x 800 design.
    static readonly int[] cx={222,513,708,902,1096,124,319,513,708,902,1096,124,319,513,708,902,1096};
    static readonly int[] cy={207,207,207,207,207,423,424,424,424,424,424,639,639,639,639,639,639};
    static readonly int[] span={70,74,74,76,76,74,74,74,78,82,70,70,78,74,74,76,74};
    static readonly string[] role={"正常选择","帮助选择","后台运行","忙碌","精确选择","文本选择","手写","不可用","垂直调整","水平调整","沿主对角线调整","沿副对角线调整","移动","候选选择","链接选择","位置选择","个人选择"};
    static double Oval(double x,double y,double rx,double ry){
        return (1-Sqrt(x*x/(rx*rx)+y*y/(ry*ry)))*Min(rx,ry);
    }
    static double Head(double x,double y,double reach,double wing,double stem,double length){
        double a=Abs(x),b=Abs(y);
        double shaft=Min(stem-a,reach-length*.42-b);
        double edge=(reach-b-a*(length/wing))/Sqrt(1+length*length/(wing*wing));
        double tip=Min(edge,b-(reach-length+1.4*Pow(a/wing,2)));
        return Union(shaft,tip,3.5);
    }
    static double Silhouette(int id,double u,double v){
        double a=Abs(u),b=Abs(v),d;
        const double inv=.70710678118655;
        switch(id){
        case 1:
            double x=u-21.4,y=v+21;
            d=Min(Ring(x,y,10.2,3.7),Max(-y,x-1));
            d=Union(d,Bar(x,y,7,7,0,14,3.4),2);
            d=Max(d,Bar(x,y,0,14,-.4,16,3.2));
            return Max(d,Dot(x+.8,y-27,4.85));
        case 4:
            return Max(Ring(u-.4,v-.5,19.45,2.6),
                Max(Oval(a-20,b-.35,14.3,3.05),Oval(a-.4,b-20,3.1,14.4)));
        case 5:
            double cap=Bar(a,b,0,25.5,10.7,28.1,4.65);
            return Union(cap,Min(5.55-a,27-b),6.6);
        case 6:
            double s=(u-v)*inv,t=Abs((u+v)*inv);
            d=Min(8.95-t,34.7-s);
            d=Min(d,(s+46.4)*.51-t*.87);
            d=Union(d,Dot(s-35,t,8.6),1.1);
            return Min(d,Min(Abs(s-29.6)-.76,Abs(s+30)-.7));
        case 7:return Max(Ring(u-.3,v-.35,27.4,5.94),Bar(u,v,-18,-18,18,18,5.2));
        case 8:return Head(u,v,35.3,18.3,5.55,21.2);
        case 9:return Head(v,u,38.2,18.3,5.4,22.6);
        case 10:return Head((u-v)*inv,(u+v)*inv,42,18.8,5.1,22);
        case 11:return Head((u+v)*inv,(u-v)*inv,41.3,18.3,4.7,23.5);
        case 12:return Union(Head(u,v,35,13.8,4.3,16.8),Head(v,u,35,13.8,4.3,16.8),3.4);
        case 13:
            if(v>9)return Dot(u,v-14,18.8);
            double width=18.2*Pow(Max(0,(v+33)/42),1.06);
            return Min(v+33,(width-a)*.925);
        case 14:
            d=Bar(u,v,-7,-26,-7,7,5.7);
            d=Union(d,Bar(u,v,3.6,-9.7,3.6,9,5.2),1.45);
            d=Union(d,Bar(u,v,13.6,-6.5,13.6,10,5.05),1.4);
            d=Union(d,Bar(u,v,22.8,-3.2,22.2,14,4.55),1.35);
            d=Union(d,Bar(u,v,-23,4,-7,24,5.65),2.8);
            return Union(d,Oval(u-6.6,v-14,20.3,19.4),5.2);
        case 15:
            // Slanted pushpin with two flanges and a tapered point.
            double p=(u-v)*inv,q=(u+v-33)*inv;
            d=Bar(p,q,-2,0,11,0,5.8);
            d=Max(d,Bar(p,q,10,-7.4,10,7.4,3.9));
            d=Union(d,Bar(p,q,-5,-9,-5,9,3.6),3);
            return Max(d,Tear(p,q,-7,0,3.3,-22,0,.52));
        case 16:
            return Max(Dot(u-16.5,v-7.5,8.35),Min(Oval(u-16.5,v-31,15.8,12.5),33.3-v));
        default:return -50;
        }
    }
    // Background is estimated only from blank margins on the two sides of each motif.
    static Color BaseAt(Bitmap reference,int id,int x,int y){
        double t=Max(0,Min(1,(x+47)/94.0)),r=0,g=0,b=0;
        for(int j=-2;j<=2;j++){
            Color l=reference.GetPixel(cx[id]-47+j,cy[id]+y),h=reference.GetPixel(cx[id]+47+j,cy[id]+y);
            r+=l.R*(1-t)+h.R*t;g+=l.G*(1-t)+h.G*t;b+=l.B*(1-t)+h.B*t;
        }
        return Color.FromArgb((int)Round(r/5),(int)Round(g/5),(int)Round(b/5));
    }
    static double G(double v){return Exp(-v*v);}
    // Keep a transparent center, a narrow inner meniscus, and opposing reflected light.
    static Layer Edge(double d,double nx,double ny,double width){
        Layer c=new Layer();
        if(d< -4.8)return c;
        double cos=-nx*.65-ny*.76;
        double fill=Max(0,Min(1,d+.5));
        c.Over(Shade,(1-fill)*.26*G((d+.9*ny)/1.74));
        c.Over(Silver,.086*fill);
        c.Over(Shade,.49*G((d-.05)/.84)+.14*G((d-3.3*width)/(1.36*width)));
        c.Over(Ice,(.42+.37*Pow(Abs(cos),3))*G((d-1.4*width)/(.82*width)));
        c.Over(Silver,.33*Max(cos,0)*G((d-2.92*width)/(1.62*width)));
        return c;
    }
    static Layer Align(Layer c,Bitmap reference,int id,int x,int y){
        Color bg=BaseAt(reference,id,x,y),target=reference.GetPixel(cx[id]+x,cy[id]+y);
        // Near-neutral backgrounds do not determine opacity uniquely. Retain the physical prior.
        c.Adjust(c.Fit(bg,target),1);
        c.Clamp();return c;
    }
    static Layer Model(Bitmap refImage,int id,int x,int y){
        double d=Silhouette(id,x,y);
        var c=new Layer();
        if(id==1 || id==2 || id==15 || id==16){
            double X=x+(id==1?223:id==2?221:222.5),Y=y+(id<3?207:208);
            if(X>=187.5 && X<257.5 && Y>=173.5 && Y<243.5){
                c=Material(X,Y);
                if(id>=15){
                    // The two badges obscure the curled tail and leave an air gap.
                    double cut=Min(8-x,30-y+.43*x);
                    if(y>0 && x> -9)cut=Min(cut,(id==15?25:28)-y-.43*x);
                    if(y<0)cut=Max(cut,-y);
                    c.Scale(Max(0,Min(1,(cut+2.5)/3.5)));
                }
            }
        }
        if(d> -4.8){
            double dx=Silhouette(id,x-.35,y)-Silhouette(id,x+.35,y);
            double dy=Silhouette(id,x,y-.35)-Silhouette(id,x,y+.35);
            double l=Max(.001,Sqrt(dx*dx+dy*dy));
            Layer top=Edge(d,dx/l,dy/l,id==4?.78:1);
            c.Cover(top);
        }
        if(c.Alpha<.003)return c;
        return Align(c,refImage,id,x,y);
    }
    static Layer[,] Atlas(Bitmap reference,int id){
        var map=new Layer[89,89];
        for(int y=-43;y<=43;y++)for(int x=-43;x<=43;x++)map[x+44,y+44]=Model(reference,id,x,y);
        return map;
    }
    static Layer Interpolate(Layer[,] map,double x,double y){
        double a=x+44,b=y+44;
        int i=(int)a,j=(int)b;
        a-=i;b-=j;
        Layer c=new Layer();
        c.Adjust(map[i,j],(1-a)*(1-b));c.Adjust(map[i+1,j],a*(1-b));
        c.Adjust(map[i,j+1],(1-a)*b);c.Adjust(map[i+1,j+1],a*b);
        return c;
    }
    partial struct Layer {
        internal double Alpha{get{return a;}}
        internal void Scale(double k){a*=k;r*=k;g*=k;b*=k;}
        internal void Cover(Layer front){Scale(1-front.a);Add(front);}
    }
    sealed class Pearl {
        readonly double x,y,r;
        readonly int id;
        readonly Layer[,] bead=new Layer[89,89];
        internal Pearl(Bitmap source,int roleId,double X,double Y,double radius){
            x=X;y=Y;r=radius;id=roleId;
            for(int q=(int)Floor(y-r-4);q<=Ceiling(y+r+4);q++)
            for(int p=(int)Floor(x-r-4);p<=Ceiling(x+r+4);p++){
                double u=p-x,v=q-y,m=Sqrt(u*u+v*v);
                if(m>r+3)continue;
                double l=Max(m,.01);
                var c=Edge(r-m,u/l,v/l,Min(.95,r*.22));
                c.Over(Ice,.62*G((u+r*.33)/(r*.42))*G((v+r*.51)/(r*.23)));
                c.Over(Silver,.44*G((u-r*.32)/(r*.58))*G((v-r*.57)/(r*.32)));
                bead[p+44,q+44]=Align(c,source,id,p,q);
            }
        }
        internal void Composite(Layer[,] result,double angle){
            // Highlights stay aligned with the scene light while the centers orbit.
            double X,Y,scale;
            if(id==3){
                X=x*Cos(angle)-y*Sin(angle);Y=x*Sin(angle)+y*Cos(angle);
                scale=1+.074*Sin(angle)*Cos(Atan2(y,x)+angle);
            }else{
                X=x+(r>4?1.05:2.4)*Sin(angle);
                Y=y+(r>4?2.1:-2.3)*Sin(angle)+(1-Cos(angle))*(r>4?-.8:1.7);
                scale=1+(r>4?.10:-.24)*Sin(angle);
            }
            double extent=(r+3.7)*scale;
            for(int q=(int)Floor(Y-extent);q<=Ceiling(Y+extent);q++)
            for(int p=(int)Floor(X-extent);p<=Ceiling(X+extent);p++){
                double sx=x+(p-X)/scale,sy=y+(q-Y)/scale;
                if(Abs(sx)>=43 || Abs(sy)>=43)continue;
                result[p+44,q+44].Cover(Interpolate(bead,sx,sy));
            }
        }
    }
    static Pearl[] Beads(Bitmap src,int id){
        if(id==2)return new[]{new Pearl(src,2,16.1,1.2,2.65),new Pearl(src,2,27,12.2,7.45)};
        if(id!=3)return new Pearl[0];
        return new[]{new Pearl(src,3,0,-24.5,8.7),new Pearl(src,3,24.1,1,10.4),
            new Pearl(src,3,17.5,20.6,3.2),new Pearl(src,3,.2,27.6,4.9),
            new Pearl(src,3,-19.4,20.8,6.1),new Pearl(src,3,-27.8,2.6,6.9),
            new Pearl(src,3,-20.1,-16.5,7.1)};
    }
    static Point Anchor(int id,int n){
        double x=0,y=0;
        switch(id){
            case 1:x=-33;y=-31;break;
            case 2:x=-31;y=-31;break;
            case 6:x=-31;y=31;break;
            case 13:y=-31;break;
            case 14:x=-7;y=-31;break;
            case 15:case 16:x=-32;y=-31;break;
        }
        return new Point((int)Floor(n*(.5+(x+.5)/span[id])),(int)Floor(n*(.5+(y+.5)/span[id])));
    }
    static Bitmap Raster(Layer[,] map,int id,int n){
        int aa=n<=48?4:2;
        var bmp=new Bitmap(n,n,PixelFormat.Format32bppArgb);
        for(int y=0;y<n;y++)for(int x=0;x<n;x++){
            var c=new Layer();
            for(int j=0;j<aa;j++)for(int k=0;k<aa;k++){
                double u=((x+(k+.5)/aa)/n-.5)*span[id]-.5;
                double v=((y+(j+.5)/aa)/n-.5)*span[id]-.5;
                c.Add(Interpolate(map,u,v));
            }
            bmp.SetPixel(x,y,c.Pixel(aa*aa));
        }
        return bmp;
    }
    static void Assess(Bitmap source,Layer[,] map,int id){
        double err=0;int samples=0,miss=0;
        for(int y=-39;y<40;y++)for(int x=-41;x<41;x++){
            var a=map[x+44,y+44].Pixel(1);
            var bg=BaseAt(source,id,x,y);
            var target=source.GetPixel(cx[id]+x,cy[id]+y);
            double k=a.A/255.0;
            if(Abs(bg.R-target.R)<15 && a.A<15)continue;
            double diff=Abs(bg.R*(1-k)+a.R*k-target.R);
            err+=diff;samples++;
            if(diff>42)miss++;
        }
        Console.WriteLine("{0} optical samples={1} mean red residual={2:F2} above42={3}",names[id],samples,err/Max(1,samples),miss);
    }
    static readonly int[] scales={32,48,64,96};
    internal static void ExportCollection(string path){
        string home=AppDomain.CurrentDomain.BaseDirectory;
        string dest=Path.Combine(home,"Leaf-Collection");
        Directory.CreateDirectory(dest);
        var strips=new string[17,4];
        var icons=new Bitmap[17];
        var notes=new StringBuilder("水滴叶片  /  Windows 原生指针套装\r\n\r\n解压到固定目录后打开 Preview.html，可查看动画、切换尺寸和背景。\r\n32、48、64、96 px 各为完整的一套。需要应用时，在鼠标属性的“指针”页选择对应文件，另存为新方案。切回原方案可恢复。\r\n普通指针与已确认校样完全一致。两款动画为 36 帧、1.2 秒循环。高光为预渲染效果，不含实时桌面折射。\r\n\r\n");
        using(var src=new Bitmap(path)){
            if(src.Width!=1228 || src.Height!=800)throw new InvalidDataException("Wrong reference dimensions");
            Calibrate(src);
            for(int id=0;id<17;id++){
                var map=id==0?null:Atlas(src,id);
                var pearls=Beads(src,id);
                int count=Animated(id)?Frames:1;
                string file=(id+1).ToString("00")+"-"+names[id]+(count==1?".cur":".ani");
                notes.AppendLine(role[id]+"    "+file);
                for(int si=0;si<scales.Length;si++){
                    int n=scales[si];string folder=Path.Combine(dest,n+"px");
                    Directory.CreateDirectory(folder);
                    Point hot=Anchor(id,n);
                    var frames=new byte[count][];
                    using(var strip=new Bitmap(n*count,n))
                    using(var g=Graphics.FromImage(strip)){
                        g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                        for(int f=0;f<count;f++){
                            var current=Animated(id)?(Layer[,])map.Clone():map;
                            foreach(var bead in pearls)bead.Composite(current,2*PI*f/Frames);
                            if(id>0 && si==0 && f==0)Assess(src,current,id);
                            using(Bitmap icon=id==0?Leaf(n,n<64?6:3,out hot):Raster(current,id,n)){
                                frames[f]=Cur(icon,hot);
                                g.DrawImageUnscaled(icon,f*n,0);
                                if(n==96 && f==0)icons[id]=(Bitmap)icon.Clone();
                                if(f==0 && (Arrow(id)||id==6||id==13||id==14))
                                    Console.WriteLine("  {0} {1} hotspot={2} alpha={3}",names[id],n,hot,icon.GetPixel(hot.X,hot.Y).A);
                            }
                        }
                        strips[id,si]=Data(strip);
                    }
                    string output=Path.Combine(folder,file);
                    byte[] bytes=count==1?frames[0]:Ani(frames);
                    if(id==0){
                        var original=File.ReadAllBytes(Path.Combine(home,"Leaf-01","Arrow-"+n+".cur"));
                        if(!System.Linq.Enumerable.SequenceEqual(original,bytes))throw new Exception("Approved arrow differs");
                    }
                    File.WriteAllBytes(output,bytes);
                    Validate(output,hot,n);
                }
            }
        }
        File.WriteAllText(Path.Combine(dest,"使用说明.txt"),notes.ToString(),Encoding.UTF8);
        LeafGallery(dest,icons);
        LeafHtml(dest,strips,path);
        foreach(var bmp in icons)bmp.Dispose();
        Console.WriteLine("PASS 68 native loads, dimensions and hotspots; all 4 approved cursors identical.");
    }
    static void LeafGallery(string dest,Bitmap[] items){
        using(var poster=new Bitmap(1440,938))
        using(var g=Graphics.FromImage(poster)){
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            var ink=Color.FromArgb(20,34,58);var light=Color.FromArgb(245,249,255);
            g.Clear(Color.FromArgb(12,20,40));
            Label(g,"L I Q U I D     /     L E A F",720,25,16,Color.FromArgb(149,201,255),true);
            Label(g,"水滴叶片     ·     Windows 指针套装",720,60,34,light,true);
            for(int i=0;i<17;i++){
                int j=i==0?0:i+1,row=j/6;
                int left=36+j%6*228,top=144+row*253,w=i==0?448:220;
                using(var tile=new Bitmap(w,245)){
                    for(int y=0;y<245;y++)for(int x=0;x<w;x++){
                        double u=(x+left)/1440.0,v=y/245.0;
                        double wave=.5+.5*Cos(6*u+5*v+.8*Sin(7*u-2*v));
                        double shine=G((v-.43-.123*Sin(u*8+.26))/.09);
                        int r=(int)(45+47*wave+56*shine),b=(int)(161+37*wave+47*shine),c=(int)(77+46*wave+65*shine);
                        if(row==1){r=(int)(194+39*wave+13*shine);c=r+4;b=r+10;}
                        if(row==2){r=(int)(21+26*wave+6*shine);c=r+12;b=r+32;}
                        tile.SetPixel(x,y,Color.FromArgb(r,c,b));
                    }
                    g.DrawImageUnscaled(tile,left,top);
                }
                Color fg=row==1?ink:light;
                Label(g,(i+1).ToString("00"),left+25,top+12,14,fg);
                g.DrawImageUnscaled(items[i],left+w/2-48,top+48);
                Label(g,role[i],left+w/2,top+163,19,fg,true);
                Label(g,names[i]+(Animated(i)?".ani":".cur"),left+w/2,top+197,14,fg);
            }
            poster.Save(Path.Combine(dest,"Gallery.png"),ImageFormat.Png);
        }
    }
    static void LeafHtml(string dest,string[,] data,string reference){
        string head=@"<!doctype html><html lang=zh-CN><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>水滴叶片 · 17 款 Windows 指针</title><style>
*{box-sizing:border-box}body{font:15px 'Microsoft YaHei UI',sans-serif;background:#0d162a;color:#edf5ff;max-width:1410px;margin:auto;padding:34px 3vw}small{color:#acd6ff;letter-spacing:4px}h1{font-size:28px;margin:8px 0}header,nav,section{display:flex;justify-content:space-between;align-items:center;flex-wrap:wrap;gap:10px}nav{margin:18px 0}button{font:inherit;background:#202f4c;color:inherit;border:0;border-radius:25px;padding:9px 13px;margin:2px;cursor:pointer}button[aria-pressed=true]{background:#b9dfff;color:#0d2036}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(212px,1fr));gap:10px}article{background:#19253c;border-radius:16px;overflow:hidden;text-align:center}h3{font-size:16px;margin:13px 0 3px}p{font-size:13px;color:#b5c7e1;margin:0 0 15px}section{height:138px;justify-content:center;gap:0;flex-wrap:nowrap;background:linear-gradient(155deg,#23459b,#5881ce 40%,#8db4e7 52%,#4169b8 64%,#213b84)}.white section{background:#f3f5fb}.dark section{background:#141c30}.grid section{background:repeating-linear-gradient(110deg,#476791 0 1px,#223955 1px 10px)}i{display:block;height:var(--d);width:var(--d);background-size:auto 100%;background-repeat:no-repeat}.anim{animation:spin 1.2s steps(36) infinite}@keyframes spin{to{background-position:calc(-36 * var(--d)) 0}}.pause i{animation-play-state:paused}aside{width:100px;height:92px;display:none;background-size:1228px 800px;background-image:url(data:image/png;base64,"+Convert.ToBase64String(File.ReadAllBytes(reference))+@")}main.compare aside{display:block}main.compare .anim{animation:none}footer{color:#b6c9e4;line-height:1.9;margin:22px 0}</style>
<header><div><small>LIQUID / LEAF</small><h1>水滴叶片 · 17 款原生指针</h1></div><div id=bg><button>流光蓝</button><button>浅色</button><button>深色</button><button>细线</button></div></header>
<nav><div id=size><button>32 px</button><button>48 px</button><button>64 px</button><button>96 px</button></div><div><button id=ref>原图对照</button><button id=freeze>暂停动画</button></div></nav>
<p id=note>点击原图对照，逐项比较静态造型。预览不会更改系统指针。</p><main>";
        var html=new StringBuilder(head);
        for(int i=0;i<17;i++){
            html.Append("<article><section><aside style='background-position:"+(50-cx[i])+"px "+(46-cy[i])+"px'></aside><i class='"+(Animated(i)?"anim":"")+"' data-span='"+span[i]+"'");
            for(int k=0;k<4;k++)html.Append(" data-"+"abcd"[k]+"='"+data[i,k]+"'");
            html.Append("></i></section><h3>"+(i+1).ToString("00")+"　"+role[i]+"</h3><p>"+names[i]+(Animated(i)?".ani":".cur")+"</p></article>");
        }
        html.Append(@"</main><footer>15 款静态指针 · 2 款水珠动画 · 每套 17 个状态<br>对照时左侧显示参考图局部，右侧按参考比例显示透明指针，动画停在起始帧。退出对照可切换原始尺寸。</footer>
<script>
const m=document.querySelector('main'),get=id=>document.getElementById(id);let sizeIndex=2;
function redraw(){const pair=m.classList.contains('compare');document.querySelectorAll('i').forEach(i=>{const k=pair?3:sizeIndex;i.style.setProperty('--d',(pair?i.dataset.span:[32,48,64,96][k])+'px');i.style.backgroundImage='url('+i.dataset['abcd'[k]]+')'});get('ref').setAttribute('aria-pressed',pair);get('freeze').disabled=pair;get('note').textContent=pair?'左侧为参考图，右侧为透明重绘。切换背景可检查边缘。':'点击原图对照，逐项比较静态造型。预览不会更改系统指针。'}
function group(id,fn,k){const bs=[...get(id).children];bs.forEach((b,i)=>b.onclick=()=>{bs.forEach(e=>e.setAttribute('aria-pressed',e===b));fn(i)});bs[k].click()}
group('bg',i=>document.body.className=['','white','dark','grid'][i],0);
group('size',i=>{sizeIndex=i;m.classList.remove('compare');redraw()},2);
get('ref').onclick=()=>{m.classList.toggle('compare');redraw()};
get('freeze').onclick=()=>get('freeze').textContent=m.classList.toggle('pause')?'继续动画':'暂停动画';
</script></html>");
        File.WriteAllText(Path.Combine(dest,"Preview.html"),html.ToString(),Encoding.UTF8);
    }
}
