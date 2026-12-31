using System;
using System.Drawing;
using System.IO;
using System.Text;
using static CursorCatalog;

static partial class GlassSet {
    delegate Bitmap RenderFrame(int index,out Point hotspot);

    static string ExportCursor(string folder,int id,int n,RenderFrame render,Bitmap[] poster,string approved=null){
        Directory.CreateDirectory(folder);
        int count=Animated(id)?Frames:1;
        var frames=new byte[count][];
        Point hot=Point.Empty;
        string sprite;
        using(var strip=new Bitmap(n*count,n))
        using(var g=Graphics.FromImage(strip)){
            g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            for(int f=0;f<count;f++){
                Point pt;
                using(var bmp=render(f,out pt)){
                    if(f>0 && pt!=hot)throw new Exception("Animated hotspot changed");
                    hot=pt;frames[f]=Cur(bmp,hot);
                    g.DrawImageUnscaled(bmp,f*n,0);
                    if(f==0 && poster!=null)poster[id]=(Bitmap)bmp.Clone();
                }
            }
            sprite=Data(strip);
        }
        byte[] bytes=count==1?frames[0]:Ani(frames);
        if(approved!=null && !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(approved),bytes))
            throw new Exception("Approved arrow differs");
        string output=Path.Combine(folder,Numbered(id));
        File.WriteAllBytes(output,bytes);
        Validate(output,hot,n);
        return sprite;
    }

    static void WritePreview(string folder,StringBuilder html,int[] sizes,bool selectLast=false){
        var buttons=new StringBuilder();
        foreach(int size in sizes){
            bool selected=selectLast && size==sizes[sizes.Length-1];
            buttons.Append(selected?"<button aria-pressed=true>":"<button>").Append(size).Append(" px</button>");
        }
        int animations=0;
        for(int i=0;i<Names.Length;i++)if(Animated(i))animations++;
        html.Replace("{total}",Names.Length.ToString()).Replace("{animated}",animations.ToString())
            .Replace("{static}",(Names.Length-animations).ToString())
            .Replace("{sizeButtons}",buttons.ToString()).Replace("{sizes}",string.Join(",",sizes))
            .Replace("{duration}",Seconds).Replace("{frames}",Frames.ToString());
        File.WriteAllText(Path.Combine(folder,"Preview.html"),html.ToString(),Encoding.UTF8);
    }
}
