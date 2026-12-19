using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
namespace GreenLens {
 // The installed DirectWrite engine rasterizes the local system font. No fonts or chat data are bundled.
 internal sealed class Raster : IDisposable {
   [DllImport("dwrite.dll",ExactSpelling=true)] static extern int DWriteCreateFactory(int type,ref Guid iid,out IntPtr factory);
   delegate int Query(IntPtr self,ref Guid iid,out IntPtr ret);
   delegate uint Release(IntPtr self);
   delegate int Collection(IntPtr self,out IntPtr obj,int check);
   delegate int Find(IntPtr self,[MarshalAs(UnmanagedType.LPWStr)]string n,out int index,out int exists);
   delegate int Family(IntPtr self,int index,out IntPtr family);
   delegate int First(IntPtr self,int weight,int stretch,int style,out IntPtr font);
   delegate int Face(IntPtr self,out IntPtr face);
   delegate int LocalFile(IntPtr self,[MarshalAs(UnmanagedType.LPWStr)]string path,IntPtr time,out IntPtr file);
   delegate int AnalyzeFile(IntPtr self,out int supported,out int type,out int faceType,out uint count);
   delegate int FileFace(IntPtr self,int type,uint num,[In]IntPtr[] files,uint index,int sim,out IntPtr face);
   delegate int Glyphs(IntPtr self,[In]uint[] code,int n,[Out]ushort[] ids);
   delegate int Metrics(IntPtr self,[In]ushort[] ids,int n,[Out]int[] met,int side);
   delegate void GetFontMetrics(IntPtr self,[Out]ushort[] vals);
   delegate int CreateAnalysis(IntPtr self,ref Run run,IntPtr transform,int mode,int measure,int grid,int aa,float x,float y,out IntPtr ga);
   delegate int Bounds(IntPtr self,int tex,[In,Out]int[] rect);
   delegate int Texture(IntPtr self,int tex,[In]int[] rect,[Out]byte[] bytes,int count);
   [StructLayout(LayoutKind.Sequential)] struct Run {
      public IntPtr face; public float size; public int count; public IntPtr idx,adv,offsets; public int sideways,bidi;
   }
   static T Method<T>(IntPtr p,int i) where T:class {
     return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),i*IntPtr.Size),typeof(T));
   }
   static void Drop(IntPtr p){ if(p!=IntPtr.Zero) Method<Release>(p,2)(p); }
   static void Check(int h){ if(h<0) Marshal.ThrowExceptionForHR(h); }
   IntPtr face,fac2; int units;
   public const int Stride=20, Height=20, Area=Stride*Height;
   static readonly byte[] Level={0,24,48,70,95,118,142,170,220};
   public readonly string Han,Latin="abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
   public readonly float[] Advance;
   public readonly bool[] HaveHan,HaveLatin;
   Dictionary<int,byte[]> cache=new Dictionary<int,byte[]>();
   public Raster(string family="Microsoft YaHei UI",string file=null,int faceIndex=0){
     var sb=new StringBuilder(); var used=new HashSet<char>();
     Action<int> add=k=>{ char c=(char)k; if(used.Add(c))sb.Append(c); };
     foreach(char c in "，。！？、；：…")if(c!='…')add(c);
     var enc=Encoding.GetEncoding(936);
     for(int i=176;i<=215;i++)for(int j=161;j<=254;j++){
         char c=enc.GetString(new byte[]{(byte)i,(byte)j})[0];if(c>=0x4e00 && c<=0x9fff)add(c);
     }
     foreach(var pair in new[]{new[]{0x4e00,0x9fff},new[]{0x3400,0x4dbf},new[]{0x3000,0x302d},new[]{0x3030,0x303f},new[]{0xff01,0xff60},new[]{0xffe0,0xffe6}})
        for(int i=pair[0];i<=pair[1];i++)add(i);
     Han=sb.ToString();
     IntPtr fac=IntPtr.Zero,col=IntPtr.Zero,fam=IntPtr.Zero,fon=IntPtr.Zero,fontFile=IntPtr.Zero;
     try {
       Guid g=new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");
       Check(DWriteCreateFactory(0,ref g,out fac));
       g=new Guid("0439fc60-ca44-4994-8dee-3a9af7b732ec");
       Check(Method<Query>(fac,0)(fac,ref g,out fac2));
       if(!string.IsNullOrEmpty(file)){
         Check(Method<LocalFile>(fac,7)(fac,file,IntPtr.Zero,out fontFile));
         int supported,ft,faceType;uint count;
         Check(Method<AnalyzeFile>(fontFile,5)(fontFile,out supported,out ft,out faceType,out count));
         if(supported==0||count==0||faceIndex<0||faceIndex>=count)throw new Exception("Windows 无法读取这个字体文件或所选字面。");
         Check(Method<FileFace>(fac,9)(fac,faceType,1,new[]{fontFile},(uint)faceIndex,0,out face));
       }else{
         Check(Method<Collection>(fac,3)(fac,out col,0));
         string[] aliases=family=="PingFang SC"?new[]{"PingFang SC","苹方-简","蘋方-簡","PingFangSC"}:new[]{family};
         int index=0,ok=0;
         foreach(var alias in aliases){
           Check(Method<Find>(col,5)(col,alias,out index,out ok));if(ok!=0)break;
         }
         if(ok==0) throw new Exception(family=="PingFang SC"?"本机未安装苹方。请点「导入字体」选择你已有的苹方 TTF、OTF 或 TTC 文件。":"本机缺少微软雅黑 UI，请选择其他已安装字体或导入字体。");
         Check(Method<Family>(col,4)(col,index,out fam));
         Check(Method<First>(fam,7)(fam,400,5,0,out fon));
         Check(Method<Face>(fon,13)(fon,out face));
       }
       ushort[] fm=new ushort[20]; Method<GetFontMetrics>(face,8)(face,fm);units=fm[0];
       var ids=Ids(Latin); var m=new int[ids.Length*7];
       HaveHan=Ids(Han).Select(x=>x!=0).ToArray();HaveLatin=ids.Select(x=>x!=0).ToArray();
       if(!HaveHan.Any(x=>x))throw new Exception("这个字体没有可用于比对的全角字符。");
       Check(Method<Metrics>(face,10)(face,ids,ids.Length,m,0));
       Advance=Enumerable.Range(0,ids.Length).Select(i=>m[i*7+1]*14f/units).ToArray();
     } catch {Dispose();throw;} finally {Drop(fontFile);Drop(fon);Drop(fam);Drop(col);Drop(fac);}
   }
   ushort[] Ids(string text){
      var ids=new ushort[text.Length]; Check(Method<Glyphs>(face,11)(face,text.Select(c=>(uint)c).ToArray(),ids.Length,ids));return ids;
   }
   // Fractional starting point in eighths of a pixel.
   public byte[] Get(bool latin,int phase){
     int key=phase+(latin?16:0); byte[] data;
     if(cache.TryGetValue(key,out data))return data;
     string abc=latin?Latin:Han; data=new byte[abc.Length*Area];
     var make=Method<CreateAnalysis>(fac2,30);
     for(int first=0;first<abc.Length;first+=200){
       int n=Math.Min(200,abc.Length-first);
       var ids=Ids(abc.Substring(first,n));
       GCHandle hi=GCHandle.Alloc(ids,GCHandleType.Pinned), ha=GCHandle.Alloc(Enumerable.Repeat(20f,n).ToArray(),GCHandleType.Pinned);
       IntPtr ga=IntPtr.Zero;
       try{
         Run r=new Run{face=face,size=14,count=n,idx=hi.AddrOfPinnedObject(),adv=ha.AddrOfPinnedObject()};
         Check(make(fac2,ref r,IntPtr.Zero,4,0,0,1,phase/8f,16,out ga));
         var rect=new int[4];Check(Method<Bounds>(ga,3)(ga,0,rect));
         int w=rect[2]-rect[0],h=rect[3]-rect[1]; if(w<1||h<1)continue;
         byte[] raw=new byte[checked(w*h)];Check(Method<Texture>(ga,4)(ga,0,rect,raw,raw.Length));
         for(int y=Math.Max(0,rect[1]);y<Math.Min(Height,rect[3]);y++){
           for(int x=Math.Max(-2,rect[0]);x<Math.Min(n*Stride-2,rect[2]);x++){
             int k=(x+2)/Stride;
             if(ids[k]==0)continue;
             int val=raw[(y-rect[1])*w+x-rect[0]];
             data[(first+k)*Area+y*Stride+(x+2)%Stride]=Level[(val*8+127)/255];
           }
         }
       }finally{Drop(ga);hi.Free();ha.Free();}
     }
     cache[key]=data;return data;
   }
   public void Dispose(){Drop(face);Drop(fac2);face=fac2=IntPtr.Zero;cache.Clear();}
 }
}