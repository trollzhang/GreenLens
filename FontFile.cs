using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
namespace GreenLens {
 sealed class FontChoice {
    public readonly string Name,Family,Path;
    public readonly int Index;
    public FontChoice(string name,string family,string path=null,int index=0){Name=name;Family=family;Path=path;Index=index;}
    public override string ToString(){return Name;}
 }
 // Read just the face names. DirectWrite handles actual validation and rendering.
 static class FontNames {
    sealed class Sfnt : IDisposable {
      FileStream stream;
      public long Size{get{return stream.Length;}}
      public Sfnt(string path){stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);}
      public byte[] Read(long p,int n){
        if(p<0||n<0||p>Size-n)throw new InvalidDataException("字体文件不完整。");
        stream.Position=p;var b=new byte[n];int got=0,k;
        while(got<n&&(k=stream.Read(b,got,n-got))>0)got+=k;
        if(got!=n)throw new InvalidDataException("字体文件已被截断。");return b;
      }
      public void Dispose(){stream.Dispose();}
    }
    static int U16(byte[] a,int i){return (a[i]<<8)|a[i+1];}
    static long U32(byte[] a,int i){return ((long)U16(a,i)<<16)|(long)(uint)U16(a,i+2);}
    static string Tag(byte[] a,int i){return Encoding.ASCII.GetString(a,i,4);}
    static string Clean(string s){return new string(s.Where(c=>!char.IsControl(c)).Take(72).ToArray()).Trim();}
    static string Label(Sfnt f,long face){
      var hdr=f.Read(face,12);
      if(U32(hdr,0)!=65536&&Tag(hdr,0)!="OTTO"&&Tag(hdr,0)!="true")throw new InvalidDataException("请选择有效的 TTF、OTF 或 TTC 字体。");
      int num=U16(hdr,4);if(num<1||num>1024)throw new InvalidDataException("字体表不完整。");
      var tbl=f.Read(face+12,num*16);
      for(int p=0;p<tbl.Length;p+=16){
        if(Tag(tbl,p)!="name")continue;
        long off=U32(tbl,p+8),len=U32(tbl,p+12);
        if(len<6||len>2000000)break;
        var a=f.Read(off,(int)len);int ct=U16(a,2),start=U16(a,4);
        var best=new Dictionary<int,Tuple<int,string>>();
        for(int j=0;j<ct&&j<4000;j++){
          int b=6+12*j;if(b+12>a.Length)break;
          int pl=U16(a,b),lang=U16(a,b+4),key=U16(a,b+6),sz=U16(a,b+8),st=start+U16(a,b+10);
          if(sz<1||sz>700||st>a.Length-sz||!(key==1||key==2||key==4||key==16||key==17))continue;
          if(pl!=0&&pl!=3&&pl!=1)continue;
          if((pl==0||pl==3) && (sz&1)==1)continue;
          string s=Clean((pl==1?Encoding.ASCII:Encoding.BigEndianUnicode).GetString(a,st,sz));if(s.Length==0)continue;
          int score=(pl==1?0:10)+(lang==0x804?4:lang==0x409?3:lang==0x404?2:0);
          Tuple<int,string> prev;if(!best.TryGetValue(key,out prev)||score>prev.Item1)best[key]=Tuple.Create(score,s);
        }
        Func<int,string> name=k=>best.ContainsKey(k)?best[k].Item2:"";
        if(name(4)!="")return name(4);
        return (name(16)!=""?name(16)+" "+name(17):name(1)+" "+name(2)).Trim();
      }
      return "";
    }
    public static List<FontChoice> Load(string path){
      string n=Path.GetFullPath(path);var ext=Path.GetExtension(n).ToLowerInvariant();
      if(ext!=".otf"&&ext!=".ttf"&&ext!=".ttc")throw new InvalidDataException("仅支持 .ttf、.otf、.ttc 字体文件。");
      using(var f=new Sfnt(n)){
        if(f.Size<12||f.Size>201326592)throw new InvalidDataException("字体大小无效，单个文件上限为 192 MB。");
        long[] inds={0};
        var a=f.Read(0,12);
        if(Tag(a,0)=="ttcf"){
          long count=U32(a,8);if(count<1||count>256)throw new InvalidDataException("无法读取字体集合。");
          var b=f.Read(12,(int)count*4);inds=Enumerable.Range(0,(int)count).Select(i=>U32(b,i*4)).ToArray();
        }
        return inds.Select((off,i)=>{
          string s=Label(f,off);if(string.IsNullOrEmpty(s))s=Path.GetFileNameWithoutExtension(n);
          return new FontChoice((inds.Length==1?s:s+"  #"+(i+1)),null,n,i);
        }).ToList();
      }
    }
 }
 sealed class ScanOptions {
    public FontChoice Font;
    public double X,Y;
    public int Background=-1;
    public bool LocalStrokes=true;
 }
}
