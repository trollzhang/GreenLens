using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Text;
namespace GreenLens {
 internal sealed class Guess {
   public char C;
   public double Error;
   public Guess(char c,double e){C=c;Error=e;}
 }
 internal sealed class Piece {
   public int X,Y,Phase;
   public bool Latin;
   public int StrokeCount;
   public bool UsedLocal,StrokeDisagrees;
   public Guess[] Top;
   public char C{get{return Top[0].C;}}
   public double Error{get{return Top[0].Error;}}
   public bool Weak{get{return StrokeDisagrees||Error>14 || (Top.Length>1 && Top[1].Error-Error<1.6);}}
   public string Name{get{return Weak&&Error>18?"□":C.ToString();}}
 }
 internal sealed class Result {
   public Bubble Region;
   public List<Piece> Parts=new List<Piece>();
   public double Fit;
   public double PixelCost=double.PositiveInfinity;
   public int GridChoices=1;
   public bool Refit;
   public int[,] Seen,Model;
   public readonly List<Point> StrokePixels=new List<Point>();
   public readonly List<Point> LocalStrokePixels=new List<Point>();
   public string StrokeSummary{get{return StrokePixels.Count==0?"":"细笔画 "+StrokePixels.Count+" px";}}
   public bool Good {get{return Parts.Count>0 && !Region.Noisy && Region.StepY<=8 && Region.StepX<=8 && Region.StepX*Region.StepY<=36 && Fit<=15 && Parts.Count(p=>p.Error>18)*2<Parts.Count;}}
   public string Text{get{return Good?string.Concat(Parts.Select(p=>p.Name)):"（未可靠匹配）";}}
   public string Details {get{
     if(Region.Noisy)return "色块边界不规则，网格尺寸仅供参考。";
     if(Region.StepX>8||Region.StepY>8||Region.StepX*Region.StepY>36)return "粗网格保留的笔画太少，未可靠读出文字。";
     if(!Good)return "已测量网格，字形匹配不足。";
     var weak=Parts.Select((p,i)=>new{p,i}).Where(z=>z.p.Weak).Select(z=>string.Format("第 {0} 位 {1}",z.i+1,string.Join(" / ",z.p.Top.Take(2).Select(a=>a.C.ToString())))).ToArray();
     return weak.Length>0?string.Join("    ",weak):"当前字库中首选较明确，仍请核对原图。";
   }}
 }
 internal sealed class Reader:IDisposable {
   Raster font;
   bool custom;
   public Reader(FontChoice option=null){
     string family=option==null?"Microsoft YaHei UI":option.Family;
     custom=option!=null&&(option.Path!=null||family!="Microsoft YaHei UI");
     font=new Raster(family,option==null?null:option.Path,option==null?0:option.Index);
   }
   public void Dispose(){font.Dispose();}
   Frame src;Bubble b;
   struct Pt {public int Offset,U,V,Target;
     public bool Direct,Local;
     public int Read(byte[] data,int pos){
        int k=pos+Offset;
        if(Direct)return data[k];
        return ((data[k]*(16-U)+data[k+1]*U)*(16-V)+(data[k+20]*(16-U)+data[k+21]*U)*V+128)>>8;
     }
   }
   Pt[] Points(int x,int y,double width,bool local=false){
     var ps=new List<Pt>();
     for(int i=0;i<b.px.Length;i++){
       double d=b.px[i]-x;
       if(d<-.5||d>=width-.5)continue;
       for(int j=0;j<b.py.Length;j++){
         int u=(int)((d+2)*16),v=(int)((b.py[j]-y+5)*16);
         if(u<0||u>=304||v<0||v>=304)continue;
         ps.Add(new Pt{U=u%16,V=v%16,Offset=u/16+v/16*20,Target=src.At(b.xs[i],b.ys[j],b)});
       }
     }
     if(width==14) foreach(int yy in b.ClearRows){
       int v=yy-y+5;if(v<0||v>=20)continue;
       int strongest=0;
       for(int x1=x;x1<x+14;x1++)strongest=Math.Max(strongest,src.At(x1,yy,b));
       if(strongest<20)continue;
       for(int x1=x;x1<x+14;x1++)ps.Add(new Pt{
         Direct=true,Offset=v*20+x1-x+2,Target=src.At(x1,yy,b)
       });
     }
     if(local&&width==14) foreach(var stroke in b.LocalStrokes){
       int v=stroke.Y-y+5;if(v<0||v>=20)continue;
       for(int x1=Math.Max(x,stroke.L);x1<Math.Min(x+14,stroke.R);x1++){
         ps.Add(new Pt{Direct=true,Local=true,Offset=v*20+x1-x+2,Target=src.At(x1,stroke.Y,b)});
       }
     }
     return ps.OrderByDescending(a=>a.Target).ToArray();
   }
   static int Cost(byte[] data,int k,Pt[] pts,int stop){
     int c=0;
     for(int j=0;j<pts.Length;j++){
       int z=pts[j].Read(data,k)-pts[j].Target;c+=pts[j].Local?Math.Min(10000,z*z)/3:pts[j].Direct?(z*z+2)/4:z*z;if(c>=stop)return c;
     }
     return c;
   }
   Piece Han(int x,int y,int phase=0,bool fast=false,Piece prior=null){
     var data=font.Get(false,phase);
     var pts=Points(x,y,14,prior!=null);string alpha=font.Han;
     bool local=prior!=null&&pts.Any(p=>p.Local);
     if(prior!=null&&!local)return prior;
     var plain=local?pts.Where(p=>!p.Local).ToArray():null;
     int maxPlain=local?(int)(Math.Pow(prior.Error+Math.Max(1.75,prior.Error*.22),2)*plain.Sum(p=>p.Direct?.25:1.0)):int.MaxValue;
     int n=fast?Math.Min(3762,alpha.Length):alpha.Length;
     int a=int.MaxValue,c=a,d=a,ia=0,ic=1,id=2;
     if(pts.Length==0)return new Piece{X=x,Y=y,Top=new[]{new Guess('□',100)}};
     for(int i=0;i<n;i++){
       if(!font.HaveHan[i])continue;
       int e=Cost(data,i*Raster.Area,pts,fast?a:d);
       if(local&&e<d&&alpha[i]!=prior.C&&Cost(data,i*Raster.Area,plain,maxPlain+1)>maxPlain)continue;
       if(e<a){d=c;id=ic;c=a;ic=ia;a=e;ia=i;if(fast&&a<3)break;}
       else if(!fast&&e<c){d=c;id=ic;c=e;ic=i;}
       else if(!fast&&e<d){d=e;id=i;}
     }
     double den=pts.Sum(p=>p.Local?1.0/3:p.Direct?.25:1.0);
     if(local&&(a==int.MaxValue||Math.Sqrt(a/den)>18))return prior;
     var top=new List<Guess>{new Guess(alpha[ia],Math.Sqrt(a/den))};
     if(c!=int.MaxValue)top.Add(new Guess(alpha[ic],Math.Sqrt(c/den)));
     if(d!=int.MaxValue)top.Add(new Guess(alpha[id],Math.Sqrt(d/den)));
     return new Piece{X=x,Y=y,Phase=phase,UsedLocal=local,StrokeDisagrees=local&&alpha[ia]!=prior.C,StrokeCount=fast?0:pts.Count(p=>p.Direct&&p.Target>=16),Top=top.ToArray()};
   }
   class Anchor{public int X,Y,N;public double Score;}
   Anchor Locate(){
     List<Anchor> list=new List<Anchor>();
     for(int x=b.L+8;x<=b.L+16;x++){
       int n=(int)Math.Round((b.R-13.35-x)/14);
       if(n<1)continue;
       for(int y=b.U+(custom?5:9);y<=b.U+(custom?20:17);y++){
         if(Math.Abs(y+5.5-(b.YE.First()+b.YE.Last()-1)*.5)>(custom?7.2:4.4)) continue;
         var sc=new List<double>();
         for(int k=0;k<Math.Min(5,n);k++){
           var h=Han(x+k*14,y,0,true);sc.Add(Math.Min(31,h.Error));
         }
         sc.Sort();
         double q=sc.Take(Math.Max(1,sc.Count-1)).Average()*.63+sc.Average()*.37;
         list.Add(new Anchor{X=x,Y=y,N=n,Score=q+.14*Math.Abs(x-b.L-12)+.13*Math.Abs(y-b.U-13)});
       }
     }
     if(list.Count==0)return null;
     foreach(var t in list.OrderBy(a=>a.Score).Take(4).ToArray()){
       var ss=Enumerable.Range(0,Math.Min(5,t.N)).Select(k=>Math.Min(30,Han(t.X+14*k,t.Y).Error)).OrderBy(v=>v).ToArray();
       t.Score=.59*ss.Take(Math.Max(1,ss.Length-1)).Average()+.41*ss.Average()+.12*Math.Abs(t.X-b.L-12)+.09*Math.Abs(t.Y-b.U-13);
     }
     return list.OrderBy(a=>a.Score).First();
   }
   class Chain{public int Eighth;public double Cost;public List<Piece> P=new List<Piece>();}
   // One short proportional-letter span is supported between full-width characters.
   List<Piece> Mixed(List<Piece> raw,int start,int y) {
     int x=raw[start].X;
     var now=new List<Chain>{new Chain{Eighth=x*8}};
     var choices=new List<Chain>();
     for(int step=0;step<5;step++){
       var next=new List<Chain>();
       foreach(var state in now) {
         int left=state.Eighth/8,phase=state.Eighth%8;
         if(left>b.R-14||left-x>44)continue;
         var lat=font.Get(true,phase);
         var candidates=new List<Tuple<double,int,int>>();
         for(int i=0;i<font.Advance.Length;i++){
           if(!font.HaveLatin[i]||font.Advance[i]<=0)continue;
           double width=font.Advance[i]+phase/8.0;
           var pts=Points(left,y,width);
           if(pts.Length==0)continue;
           double err=Cost(lat,i*Raster.Area,pts,int.MaxValue);
           // If exposed pixels under the bottom grid row survive, use them to separate descenders.
           if(b.ys.Last()<y+11 && y+13<src.H && b.YE.Last()<=y+13){
             for(int xp=left;xp<left+(int)Math.Floor(width)&&xp<src.W;xp++){
                int obs=src.At(xp,y+13,b),want=lat[i*Raster.Area+18*20+2+xp-left];
                double df=obs-want;err+=.12*df*df;
             }
           }
           double rms=Math.Sqrt(err/pts.Length);
           candidates.Add(Tuple.Create(rms,i,pts.Length));
         }
         foreach(var q in candidates.OrderBy(t=>t.Item1).Take(5)){
           if(q.Item1>34)continue;
           var top=new List<Guess>{new Guess(font.Latin[q.Item2],q.Item1)};
           foreach(var w in candidates.Where(t=>t.Item2!=q.Item2 && Math.Abs(font.Advance[t.Item2]-font.Advance[q.Item2])<1.05).OrderBy(t=>t.Item1).Take(2))top.Add(new Guess(font.Latin[w.Item2],w.Item1));
           Piece letter=new Piece{X=left,Y=y,Phase=phase,Latin=true,Top=top.ToArray()};
           var ch=new Chain{Eighth=state.Eighth+(int)Math.Round(8*font.Advance[q.Item2]),Cost=state.Cost+q.Item1*q.Item1*q.Item3+8,P=new List<Piece>(state.P)};
           ch.P.Add(letter);next.Add(ch);
           double gap=(b.R-13.5)-ch.Eighth/8.0;
           if(gap> -2 && Math.Abs(gap-14*Math.Round(gap/14))<1.45)choices.Add(ch);
         }
       }
       now=next.OrderBy(s=>s.Cost).Take(28).ToList();
       if(now.Count==0)break;
     }
     double score=raw.Skip(start).Sum(p=>Math.Pow(Math.Min(28,p.Error),2)*Points(p.X,y,14).Length);
     var result=raw;
     foreach(var ch in choices.OrderBy(c=>c.Cost).Take(12)){
       int nn=(int)Math.Round((b.R-13.5-ch.Eighth/8.0)/14);
       if(nn<0)continue;
       int baseX=ch.Eighth/8;
       foreach(int f in new[]{2,0,4,6}){
         int xx=baseX;
         if(f==0 && ch.Eighth%8>=5)xx++;
         if(Math.Abs(xx+f/8.0-ch.Eighth/8.0)>.38)continue;
         double cost=ch.Cost+90+(nn==0?0:100*Math.Abs(xx+f/8.0-ch.Eighth/8.0));
         if(cost>=score)continue;
         var ls=raw.Take(start).Concat(ch.P).ToList();
         for(int j=0;j<nn;j++){
           var r=Han(xx+14*j,y,f);ls.Add(r);
           cost+=r.Error*r.Error*Points(r.X,y,14).Length;
           if(cost>=score)break;
         }
         if(cost<score){score=cost;result=ls;}
       }
     }
     return result;
   }
   Result Read(Anchor known=null, bool mixed=true){
     var res=new Result{Region=b,Fit=99};
     if(b.Noisy||b.ys.Length<2||b.StepX>8||b.StepY>8||b.StepX*b.StepY>36)return res;
     var a=known??Locate();
     if(a==null || a.Score>19)return res;
     var raw=new List<Piece>();
     for(int i=0;i<a.N;i++)raw.Add(Han(a.X+14*i,a.Y));
     int begin=raw.FindIndex(p=>p.Error>13);
     if(mixed&&begin>0 && Math.Abs(b.R-13.4-a.X-14*a.N)>2.25 && raw.Skip(begin).Average(r=>r.Error)>10)
       raw=Mixed(raw,begin,a.Y);
     if(b.LocalStrokes.Count>0){
       for(int i=0;i<raw.Count;i++){
         var p=raw[i];
         if(!p.Latin&&!raw.Skip(Math.Max(0,i-1)).Take(i==0?2:3).Any(t=>t.Latin)&&b.LocalStrokes.Any(st=>st.L<p.X+14&&st.R>p.X))
           raw[i]=Han(p.X,p.Y,p.Phase,false,p);
       }
     }
     res.Parts=raw;
     foreach(var t in raw.Where(p=>!p.Latin&&p.StrokeCount>0)){
       foreach(var pt in Points(t.X,t.Y,14,t.UsedLocal).Where(p=>p.Direct&&p.Target>=16)){
         var loc=new Point(t.X+pt.Offset%20-2,t.Y+pt.Offset/20-5);
         res.StrokePixels.Add(loc);
         if(pt.Local)res.LocalStrokePixels.Add(loc);
       }
     }
     int x0=a.X;
     int w=b.R-x0+8;
     int[,] layer=new int[20,w+4];
     foreach(var t in raw){
       string alpha=t.Latin?font.Latin:font.Han;
       byte[] data=font.Get(t.Latin,t.Phase);int off=alpha.IndexOf(t.C)*Raster.Area;
       if(off<0)continue;
       for(int j=0;j<20;j++)for(int k=0;k<20;k++){
         int x=t.X-x0+k;
         if(x>=0&&x<w+4)layer[j,x]=Math.Max(layer[j,x],data[off+j*20+k]);
       }
     }
     var xs=Enumerable.Range(0,b.xs.Length).Where(i=>b.px[i]>=x0-.5&&b.px[i]<b.R-12).ToArray();
     int h=b.ys.Length;
     res.Seen=new int[h,xs.Length];res.Model=new int[h,xs.Length];double err=0;
     for(int i=0;i<xs.Length;i++){
       for(int j=0;j<h;j++){
         int z=xs[i];
         double sx=b.px[z]-x0+2,sy=b.py[j]-a.Y+5;
         int xi=(int)sx,yi=(int)sy;double u=sx-xi,v=sy-yi;
         if(yi<0||yi>=19)continue;
         double val=(1-u)*((1-v)*layer[yi,xi]+v*layer[yi+1,xi])+u*((1-v)*layer[yi,xi+1]+v*layer[yi+1,xi+1]);
         int obs=src.At(b.xs[z],b.ys[j],b);
         res.Seen[j,i]=obs;res.Model[j,i]=(int)Math.Round(val);
         err+=(obs-val)*(obs-val);
       }
     }
     res.Fit=Math.Sqrt(err/Math.Max(1,h*xs.Length));
     res.PixelCost=PixelError(layer,x0,a.Y);
     return res;
   }
   double PixelError(int[,] layer,int x0,int y0){
     int l=b.L+10,r=b.R-10,t=b.YE.First(),d=b.YE.Last(),width=r-l;
     if(width<=0||d<=t)return double.PositiveInfinity;
     int[] ci=new int[width];
     for(int x=l;x<r;x++)ci[x-l]=(int)Math.Floor((x+.5-b.PhaseX)/b.StepX);
     var grid=new Dictionary<long,double>();
     double sum=0;
     for(int y=t;y<d;y++){
       long ri=(long)Math.Floor((y+.5-b.PhaseY)/b.StepY);
       for(int x=l;x<r;x++){
         int i=ci[x-l];
         long key=(ri<<32)^(uint)i;
         double val;
         if(!grid.TryGetValue(key,out val)){
           double sx=Math.Floor((b.PhaseX+(i+.5)*b.StepX-.5)*16+1e-6)/16-x0+2;
           double sy=Math.Floor((b.PhaseY+(ri+.5)*b.StepY-.5)*16+1e-6)/16-y0+5;
           int xi=(int)Math.Floor(sx),yi=(int)Math.Floor(sy);
           val=0;
           if(xi>=0&&xi+1<layer.GetLength(1)&&yi>=0&&yi<19){
             double u=sx-xi,v=sy-yi;
             val=(1-u)*((1-v)*layer[yi,xi]+v*layer[yi+1,xi])+u*((1-v)*layer[yi,xi+1]+v*layer[yi+1,xi+1]);
           }
           grid[key]=val;
         }
         double dif=Math.Abs(src.At(x,y,b)-val);
         sum+=Math.Min(dif*dif,80*80);
       }
     }
     return Math.Sqrt(sum/(width*(d-t)));
   }
   double GridScore(Result r,Bubble origin){
     return r.PixelCost+Math.Min(60,r.Fit)*.26+r.Region.PriorCost*8
       +4*Math.Abs(Math.Log(r.Region.StepX/origin.StepX))
       +2*Math.Abs(Math.Log(r.Region.StepY/origin.StepY));
   }
   Result ReadGrid(Bubble initial){
     b=initial;
     var baseResult=Read();
     if(initial.Options==null||initial.Options.Count==0||(baseResult.Good&&baseResult.Fit<.85))return baseResult;
     Result best=baseResult;
     double start=GridScore(baseResult,initial),win=start;
     int tried=1;
     // Run the ordinary aligner on each plausible grid. A different grid can
     // change both the baseline and the left edge of the glyph run.
     foreach(var other in initial.Options){
       if(other.ys.Length!=initial.ys.Length&&initial.ys.Length>=4)continue;
       b=other;
       var estimate=Read(null,false);
       tried++;
       var value=GridScore(estimate,initial);
       if(value<win&&estimate.Good){
         win=value;best=estimate;
       }
     }
     baseResult.GridChoices=tried;
     if(best==baseResult||!(win+.8<start)){
       b=initial;return baseResult;
     }
     b=best.Region;
     var final=Read();
     if(final.Good&&GridScore(final,initial)<GridScore(best,initial))best=final;
     best.GridChoices=tried;best.Refit=true;
     return best;
   }
   public List<Result> Run(Bitmap pic,Action<int,int> progress,ScanOptions opt=null){
     src=new Frame(pic,opt==null?0:opt.X,opt==null?0:opt.Y,opt==null?Frame.NoPick:opt.Background,opt==null||opt.LocalStrokes); var all=new List<Result>();
     foreach(var cur in src.Rows.Take(20)){
       b=cur; if(progress!=null)progress(all.Count+1,Math.Min(20,src.Rows.Count));
       all.Add(ReadGrid(cur));
     }
     measured=all;
     return all;
   }
   List<Result> measured=new List<Result>();
   public double WidthStep{get{return measured.Count>0?measured[0].Region.StepX:src.ScaleX;}} public double HeightStep{get{return measured.Count>0?measured[0].Region.StepY:src.ScaleY;}}
   public string GridInfo{get{
     if(src.Rows.Count==0)return "未测出网格";
     var vals=measured.Select(r=>r.Region.Grid).Distinct().ToArray();return vals.Length==1?vals[0]:"各气泡尺寸见右侧";
   }}
 }
}