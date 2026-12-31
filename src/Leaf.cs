using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using static System.Math;

static class LeafEntry {
    public static int Main(string[] args){
        try{GlassSet.ExportLeaf(args[0]);return 0;}
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
static partial class GlassSet {
    // Coordinates refer to the centers of the optical features in the 1228 x 800 proof.
    // Each control point supplies position, optical width and peak opacity.
    struct Knot {
        internal double x,y,r,a;
        internal Knot(double X,double Y,double R,double A){x=X;y=Y;r=R;a=A;}
        public static Knot operator +(Knot a,Knot b){return new Knot(a.x+b.x,a.y+b.y,a.r+b.r,a.a+b.a);}
        public static Knot operator *(Knot a,double f){return new Knot(a.x*f,a.y*f,a.r*f,a.a*f);}
    }
    sealed class Ribbon {
        internal Knot[] path;
        internal int color;
        internal Ribbon(int rgb,params double[] p){
            color=rgb;
            var q=new List<Knot>();
            for(int i=0;i<p.Length;i+=4)q.Add(new Knot(p[i],p[i+1],p[i+2],p[i+3]));
            var list=new List<Knot>();
            for(int i=0;i<q.Count-1;i++){
                Knot a=q[Max(0,i-1)],b=q[i],c=q[i+1],d=q[Min(q.Count-1,i+2)];
                for(int j=0;j<10;j++){
                    double t=j*.1,s=t*t,h=s*t;
                    list.Add(a*((-t+2*s-h)*.5)+b*(1-2.5*s+1.5*h)+c*((t+4*s-3*h)*.5)+d*((h-s)*.5));
                }
            }
            list.Add(q[q.Count-1]);path=list.ToArray();
        }
        internal double Weight(double x,double y){
            double best=1e6;
            int idx=0;double k=0;
            for(int i=1;i<path.Length;i++){
                var a=path[i-1];var b=path[i];
                double dx=b.x-a.x,dy=b.y-a.y,u=x-a.x,v=y-a.y;
                double t=Max(0,Min(1,(u*dx+v*dy)/Max(1e-10,dx*dx+dy*dy)));
                u-=dx*t;v-=dy*t;
                double e=u*u+v*v;
                if(e<best){best=e;idx=i;k=t;}
            }
            var p=path[idx-1]*(1-k)+path[idx]*k;
            return Min(1,Max(0,p.a))*Exp(-best/Max(.04,p.r*p.r));
        }
        internal bool Inside(double x,double y){
            bool yes=false;
            for(int i=1;i<path.Length;i++){
                Knot a=path[i-1],b=path[i];
                if((a.y>y)!=(b.y>y) && x<a.x+(b.x-a.x)*(y-a.y)/(b.y-a.y))yes=!yes;
            }
            return yes;
        }
    }
    const int Ice=0xf3fbff,Silver=0xd5eeff,Shade=0x060f21;
    static readonly Ribbon perimeter=new Ribbon(Shade,
        190,176,1,.4, 202,182,1.2,.45, 216,190,1.1,.38, 224,196,1.2,.4,
        228.5,204,1.5,.48, 228.6,216,1.5,.4, 229,223,1.1,.35,
        233,229.5,1.2,.4, 240,232,1.2,.4, 247,231.7,.9,.4, 254,229.4,.7,.4,
        249,234,1.15,.4, 242,237.4,1.4,.4, 232,238.7,1.7,.43, 220,236.6,1.7,.38,
        206,230,1.85,.43, 199,224.5,1.6,.43, 195,217,1.1,.39, 192.7,204,1.3,.38,
        192,192,1.15,.44, 190,176,1,.4);
    static readonly Ribbon[] strokes={
        // Long internal reflection under the leading edge.
        new Ribbon(Silver,191,177,.35,.08,196,184,1.9,.5,205,191,3.6,.5,213,195,3,.43,219,199,2,.34,223,207,2.5,.32,222,218,3,.22,224,228,2,0),
        new Ribbon(Shade,192,177,.55,.12,200,183,1.55,.47,211,189,1.8,.37,220,194,2.0,.38,225,201,1.65,.24,226,211,1.05,.18,226,223,1.1,.17,229,230,1.7,.05),
        new Ribbon(Ice,190,176,.49,.22,194,181,1,.64,198,185,1.2,.38,205,189,.88,.17,213,194,.65,.26,220,199,.68,.17,222,203,.8,0),
        new Ribbon(Silver,190,176,.56,.85,199,180.5,.65,.65,208,185.7,.66,.58,219,192.2,.61,.41,225,197.8,.66,.37,228,204,.88,.82,228.8,209,.69,.7,228.2,216,.93,.72,228.4,222,.66,.42,230,226,.56,.32,235,230.8,.85,.61,241,232,.94,.68,247,231.9,.78,.59,254,229.4,.65,.83),
        new Ribbon(Ice,224,198,1,0,226,203,1.22,.75,227,205,1.44,.69,226.4,210,.9,.24,227,214,.84,.6,227.5,219,1,.08),
        // Convex left wall, then a band of caustic light on the lower fold.
        new Ribbon(Shade,191,178,.63,.22,194,185,1.15,.32,197,198,1.75,.28,196,207,1.78,.36,198,217,1.76,.31,202,222,1.23,.25,211,230,1.5,.37,219,234,1.6,.29,228,237,1.3,.3),
        new Ribbon(Silver,192,179,.6,0,197,194,1.3,.09,201,207,2.4,.17,205,217,3.8,.26,211,223,4,.43,222,231,3,.38,229,235,1.5,.52,238,236,.9,.46),
        new Ribbon(Ice,190,176,.68,.81,191.7,184,1,.72,193,193,1.1,.65,194.8,199,1.6,.5,194,204,1.12,.93,194,211,.73,.85,195.2,216,.68,.68,197.6,220,.73,.55,201,223,.83,.61,207,227,1.1,.91,213,230,.49,.04),
        new Ribbon(Ice,190,178,.43,.12,190.7,187,.55,.49,191.8,193,.72,.77,192.6,201,.69,.82,193.3,206,.71,.55,194,212,.54,.22),
        new Ribbon(Ice,195,185,.46,0,194.5,191,.52,.75,195.4,198,.45,.54,195,203,.45,.08),
        new Ribbon(Ice,197,220,.66,0,201,224.7,.63,.53,205.8,228,1.05,.92,210,229.2,.5,.21,217.5,234.2,.61,.2,223,236.6,.76,.84,232,238.3,.89,.8,240,237.5,.78,.84,248,234,.62,.72,254,229.5,.56,.8),
        new Ribbon(Shade,229,227,.93,0,234,231.2,1,.31,240,233.9,1.0,.28,246,233.3,.63,.25,252,231,.58,.03),
        new Ribbon(Ice,222,232.2,.5,.02,228,235.5,.88,.64,234,236.1,.88,.89,242,235.7,.9,.82,248,233,.72,.62,254,229.4,.53,.58)
    };
    partial struct Layer {
        double r,g,b,a;
        internal void Over(int c,double f){
            double k=1-f;
            r=r*k+((c>>16)&255)*f;g=g*k+((c>>8)&255)*f;b=b*k+(c&255)*f;a=a*k+f;
        }
        internal void Add(Layer s){r+=s.r;g+=s.g;b+=s.b;a+=s.a;}
        // Fit a neutral transmission and reflection correction, never copy RGB from the wallpaper.
        internal Layer Fit(Color back,Color observed){
            double mean=(back.R+back.G+back.B)/3.0;
            double x=back.R-mean,y=back.G-mean,z=back.B-mean;
            double er=observed.R-r-(1-a)*back.R,eg=observed.G-g-(1-a)*back.G,eb=observed.B-b-(1-a)*back.B;
            double da=-(er*x+eg*y+eb*z)/(x*x+y*y+z*z+2250);
            double light=(er+eg+eb)/3+mean*da;
            // Project onto the physical bounds for a transparent color.
            if(Min(r,Min(g,b))+light<0){
                light=-Min(r,Min(g,b));
                da=(light-(er+eg+eb)/3)/mean;
            }
            if(Max(r,Max(g,b))+light>255*(a+da)){
                da=((er+eg+eb)/3+Max(r,Max(g,b))-255*a)/(255-mean);
                light=(er+eg+eb)/3+mean*da;
            }
            double gain=.93*Min(1,a*15);
            return new Layer{r=gain*light,g=gain*light,b=gain*light,a=gain*da};
        }
        internal void Adjust(Layer d,double f){
            r+=d.r*f;g+=d.g*f;b+=d.b*f;a+=d.a*f;
        }
        internal void Clamp(){
            a=Max(0,Min(1,a));
            r=Max(0,Min(r,255*a));g=Max(0,Min(g,255*a));b=Max(0,Min(b,255*a));
        }
        internal Color Pixel(int count){
            int alpha=(int)Round(255*a/count);
            if(alpha<2)return Color.FromArgb(0,0,0,0);
            return Color.FromArgb(alpha,(int)Round(r/a),(int)Round(g/a),(int)Round(b/a));
        }
    }
    static Layer Optical(double x,double y){
        var c=new Layer();
        bool inside=perimeter.Inside(x,y);
        double rim=perimeter.Weight(x,y);
        if(!inside){
            c.Over(Shade,.25*Pow(perimeter.Weight(x-.1,y-1.7),.32));
            if(rim<.00003)return c;
        }else{
            c.Over(0xe2f5ff,.080);
            c.Over(0x132347,.14*Exp(-Pow((x-216)/9,2)-Pow((y-218)/8,2)));
        }
        c.Over(Shade,rim);
        foreach(var stroke in strokes)c.Over(stroke.color,stroke.Weight(x,y));
        return c;
    }
    static readonly Layer[,] correction=new Layer[72,72];
    static void Calibrate(Bitmap reference){
        for(int y=0;y<70;y++)for(int x=0;x<70;x++){
            int X=188+x,Y=174+y;
            var c=Optical(X,Y);
            correction[x+1,y+1]=c.Fit(Back(reference,X,Y),reference.GetPixel(X,Y));
        }
    }
    static Layer Material(double x,double y){
        var c=Optical(x,y);
        double u=x-187,v=y-173;
        int i=(int)u,j=(int)v;
        u-=i;v-=j;
        c.Adjust(correction[i,j],(1-u)*(1-v));
        c.Adjust(correction[i+1,j],u*(1-v));
        c.Adjust(correction[i,j+1],(1-u)*v);
        c.Adjust(correction[i+1,j+1],u*v);
        c.Clamp();
        return c;
    }
    static Bitmap Leaf(int n,int samples,out Point hot){
        var bmp=new Bitmap(n,n,PixelFormat.Format32bppArgb);
        // Full-size trace occupies 65 x 64 units plus a narrow antialias and shadow margin.
        double step=70.0/n;
        hot=new Point((int)Floor(2.5/step),(int)Floor(2.5/step));
        for(int y=0;y<n;y++)for(int x=0;x<n;x++){
            var combined=new Layer();
            for(int j=0;j<samples;j++)for(int i=0;i<samples;i++){
                double X=187.5+(x+(i+.5)/samples)*step,Y=173.5+(y+(j+.5)/samples)*step;
                combined.Add(Material(X,Y));
            }
            bmp.SetPixel(x,y,combined.Pixel(samples*samples));
        }
        return bmp;
    }
    // Measure background at both sides of the motif, never bake the blue into the cursor.
    static Color Back(Bitmap source,int x,int y){
        double t=Max(0,Min(1,(x-181)/81.0));
        double r=0,g=0,b=0;
        for(int i=-3;i<=3;i++){
            var l=source.GetPixel(181+i,y);var h=source.GetPixel(262+i,y);
            r+=l.R*(1-t)+h.R*t;g+=l.G*(1-t)+h.G*t;b+=l.B*(1-t)+h.B*t;
        }
        return Color.FromArgb((int)Round(r/7),(int)Round(g/7),(int)Round(b/7));
    }
    static void Measure(Bitmap src,Bitmap icon){
        double total=0,baseError=0,opacity=0;int area=0;
        for(int y=0;y<70;y++){
            var bad=new StringBuilder();
            for(int x=0;x<70;x++){
                var bg=Back(src,188+x,174+y);var p=icon.GetPixel(x,y);var q=src.GetPixel(188+x,174+y);
                double f=p.A/255.0,err=(bg.R*(1-f)+p.R*f)-q.R;
                if(Abs(err)>52)bad.Append((188+x)+"/"+(int)err+" ");
                if(p.A<6 && Abs(q.R-bg.R)<12)continue;
                area++;opacity+=f;
                total+=(Abs(err)+Abs(bg.G*(1-f)+p.G*f-q.G)+Abs(bg.B*(1-f)+p.B*f-q.B))/3;
                baseError+=(Abs(bg.R-q.R)+Abs(bg.G-q.G)+Abs(bg.B-q.B))/3.0;
            }
            if(bad.Length>0)Console.WriteLine((174+y)+" "+bad);
        }
        Console.WriteLine("Model vs estimated background MAE {0:F2} / {1:F2} pixels={2} average alpha={3:F2} coreAlpha={4}",total/area,baseError/area,area,opacity/area,icon.GetPixel(22,36).A);
    }
    static void Proof(Bitmap source,Bitmap large,string dir){
        using(var bg=new Bitmap(800,300))
        using(var g=Graphics.FromImage(bg)){
            g.Clear(Color.FromArgb(13,23,43));
            g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            string[] texts={"流光蓝","浅色文档","深色背景","细线"};
            for(int j=0;j<4;j++){
                using(var tile=new Bitmap(190,220)){
                    for(int y=0;y<220;y++)for(int x=0;x<190;x++){
                        Color color=j==0?Back(source,174+(int)(x*.5),153+(int)(y*.5)):j==1?Color.FromArgb(239,242,249):
                            j==2?Color.FromArgb(25,39,62):((x+y/4)%12==0?Color.FromArgb(105,154,173):Color.FromArgb(45,78,101));
                        tile.SetPixel(x,y,color);
                    }
                    g.DrawImageUnscaled(tile,j*200+5,5);
                }
                g.DrawImageUnscaled(large,j*200+30,45);
                Label(g,texts[j],j*200+100,247,16,Color.White);
            }
            bg.Save(Path.Combine(dir,"Leaf-Proof.png"),ImageFormat.Png);
        }
    }
    internal static void ExportLeaf(string sourcePath){
        var dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Leaf-01");
        Directory.CreateDirectory(dir);
        using(var source=new Bitmap(sourcePath)){
            if(source.Width!=1228 || source.Height!=800)throw new Exception("Expected 1228 x 800 reference");
            Calibrate(source);
            var previews=new StringBuilder();
            // 70 and 140 are reference and proof dimensions, not exported cursors.
            foreach(int n in CursorCatalog.LeafSizes.Union(new[]{70,140}).OrderBy(size=>size)){
                Point tip;
                using(var icon=Leaf(n,n<64?6:3,out tip)){
                    if(n==70)Measure(source,icon);
                    if(n==140)Proof(source,icon,dir);
                    if(CursorCatalog.LeafSizes.Contains(n)){
                        string path=Path.Combine(dir,"Arrow-"+n+".cur");
                        File.WriteAllBytes(path,Cur(icon,tip));Validate(path,tip,n);
                        Console.WriteLine("PASS {0}px hotspot={1} opacity={2}",n,tip,icon.GetPixel(tip.X,tip.Y).A);
                        previews.Append("<div><img src='"+Data(icon)+"'><br>"+n+" px</div>");
                    }
                    if(n==140)icon.Save(Path.Combine(dir,"Leaf.png"),ImageFormat.Png);
                    if(n==70)icon.Save(Path.Combine(dir,"Trace.png"),ImageFormat.Png);
                }
            }
            using(var backing=new Bitmap(110,90)){
                for(int y=0;y<90;y++)for(int x=0;x<110;x++)backing.SetPixel(x,y,Back(source,168+x,164+y));
                string html=@"<!doctype html><html lang=zh-CN><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>叶片 · 主箭头校样</title>
<style>*{box-sizing:border-box}body{background:#0c1426;color:#f2f6ff;font:16px 'Microsoft YaHei UI',sans-serif;max-width:960px;margin:38px auto;padding:0 20px}small{letter-spacing:4px;color:#9bbfea}h1{font-size:29px}main,section{display:flex;gap:12px;flex-wrap:wrap}article{flex:1;text-align:center;min-width:260px}figure{margin:0;overflow:hidden;aspect-ratio:11/9;position:relative;border-radius:16px}figure img{position:absolute}#ref img{width:1116.36364%;left:-152.72727%;top:-182.22222%}#mine{background-size:100% 100%}#mine img{width:63.63636%;top:11.11111%;left:18.18182%}p{color:#b5c9e4;font-size:14px}section{background:#4164ab;padding:25px 0;align-items:end;border-radius:16px;justify-content:space-around}section div{text-align:center;font-size:13px;min-width:96px}section img{margin-bottom:14px}button{padding:8px 18px;border-radius:22px;border:1px solid #455b7a;background:#1b2c49;color:white;cursor:pointer;margin:8px 5px 15px 0}button:focus{border-color:white}</style>
<small>LIQUID  /  LEAF 01</small><h1>水滴叶片 · 正常选择</h1><main><article><figure id=ref><img src='data:image/png;base64,"+Convert.ToBase64String(File.ReadAllBytes(sourcePath))+@"'></figure><p>参考图局部</p></article><article><figure id=mine style='background-image:url("+Data(backing)+@")'><img src='Trace.png'></figure><p>透明重绘 · 同比例</p></article></main>
<button onclick='set(0)'>流光蓝</button><button onclick='set(1)'>白底</button><button onclick='set(2)'>深色</button><button onclick='set(3)'>细线</button><section>"+previews+@"</section><p>下方为各档原始像素尺寸。对照图中的蓝色底纹为估算，指针文件只含透明叶片。</p>
<script>function set(i){let s=document.querySelector('section');s.style.background=['#4164ab','#fafafa','#192339','repeating-linear-gradient(105deg,#395777 0 9px,#89abc7 9px 10px)'][i];s.style.color=i==1?'#192339':'#fff'}</script></html>";
                File.WriteAllText(Path.Combine(dir,"Compare.html"),html,Encoding.UTF8);
            }
        }
    }
}
