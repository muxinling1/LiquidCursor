using System;
using System.Globalization;

// Windows scheme slot order. The shape renderers and the INF writer use these same indices.
public static class CursorCatalog {
    public static readonly string[] Names="Arrow Help AppStarting Wait Cross IBeam NWPen No SizeNS SizeWE SizeNWSE SizeNESW SizeAll UpArrow Hand Pin Person".Split();
    public static readonly string[] Labels="正常选择 帮助选择 后台运行 忙碌 精确选择 文本选择 手写 不可用 垂直调整 水平调整 沿主对角线调整 沿副对角线调整 移动 候选选择 链接选择 位置选择 个人选择".Split();
    public static readonly int[] LeafSizes={32,48,64,96};
    public static readonly int[] DropSizes=Array.FindAll(LeafSizes,n=>n<=64);
    public const int Frames=36;
    public const int FrameTicks=2; // ANI measures duration in sixtieths of a second.
    public static string Seconds {get{return (Frames*FrameTicks/60.0).ToString("0.###",CultureInfo.InvariantCulture);}}
    public static bool Animated(int i){return i==2 || i==3;}
    public static string FileName(int i){return Names[i]+(Animated(i)?".ani":".cur");}
    public static string Numbered(int i){return (i+1).ToString("00",CultureInfo.InvariantCulture)+"-"+FileName(i);}
    public static string[] Files(){
        var files=new string[Names.Length];
        for(int i=0;i<files.Length;i++)files[i]=Numbered(i);
        return files;
    }
}
