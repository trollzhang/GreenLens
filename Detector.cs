using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace GreenLens {
 internal sealed class StrokeSpan {
   public readonly int Y,L,R;
   public StrokeSpan(int y,int l,int r){Y=y;L=l;R=r;}
 }
 internal sealed class Bubble {
   public int L,R,U,D;
   public List<int> XE=new List<int>(), YE=new List<int>();
   public int[] ys,xs;
   public double StepX,StepY,PhaseX,PhaseY;
   public bool Uncertain,Noisy;
   public double PriorCost;
   public int Back;
   public bool LightInk;
   public List<int> ClearRows=new List<int>();
   public List<StrokeSpan> LocalStrokes=new List<StrokeSpan>();
   public Color BackColor{get{return Color.FromArgb(Back|unchecked((int)0xff000000));}}
   public List<Bubble> Options;
   public string Grid{get{return string.Format("{0:0.00} × {1:0.00} px{2}",StepX,StepY,Uncertain?"（估算）":"");}}
   public double[] px,py;
   public Rectangle Rect{get{return Rectangle.FromLTRB(L,U,R,D);}}
 }
 internal sealed class Frame {
   public int W,H;
   int[] pixels;
   bool[] mask;
   readonly bool localStrokes;
   const int Green=0x9df29f;
   public const int NoPick=-1;
   static int Luma(int c){return (54*(c>>16&255)+183*(c>>8&255)+19*(c&255)+128)>>8;}
   static bool Near(int a,int b,int d){
     return Math.Abs((a>>16&255)-(b>>16&255))<=d&&Math.Abs((a>>8&255)-(b>>8&255))<=d&&Math.Abs((a&255)-(b&255))<=d;
   }
   int Tone(int ix,Bubble b){
     int c=pixels[ix];
     if(Near(b.Back,Green,7)&&!b.LightInk)return Math.Max(0,(b.Back>>8&255)-(c>>8&255));
     int baseY=Luma(b.Back),y=Luma(c);
     int diff=b.LightInk?y-baseY:baseY-y;
     int span=b.LightInk?Math.Max(55,242-baseY):Math.Max(55,baseY-22);
     return Math.Min(220,Math.Max(0,(220*diff+span/2)/span));
   }
   public double ScaleX,ScaleY,OriginX,OriginY;
   public List<Bubble> Rows=new List<Bubble>();
   public Frame(Bitmap input,double manualX=0,double manualY=0,int pick=NoPick,bool useLocalStrokes=true) {
      W=input.Width;H=input.Height;localStrokes=useLocalStrokes;
      if(W<50||H<26||W>8192||H>8192||(long)W*H>20000000)throw new Exception("请使用保留完整气泡的微信原尺寸截图，图片尺寸不合适。");
      pixels=new int[W*H];mask=new bool[W*H];
      using(var b=new Bitmap(W,H,PixelFormat.Format32bppArgb)){
        using(var gr=Graphics.FromImage(b)){gr.Clear(Color.White);gr.DrawImageUnscaled(input,0,0);}
        var info=b.LockBits(new Rectangle(0,0,W,H),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        byte[] line=new byte[4*W];
        for(int y=0;y<H;y++){
          Marshal.Copy(IntPtr.Add(info.Scan0,y*info.Stride),line,0,line.Length);
          for(int x=0;x<W;x++){
            int t=y*W+x,p=x*4;
            pixels[t]=line[p+2]<<16|line[p+1]<<8|line[p];
          }
        }
        b.UnlockBits(info);
      }
      Detect(manualX,manualY,pick);
      mask=null;
   }
   IEnumerable<int> Colors(int pick){
     if(pick!=NoPick){yield return pick;yield break;}
     yield return Green;
     // Collect flat horizontal strips. Exclude the dominant outer canvas.
     var buckets=new Dictionary<int,Tuple<int,int>>();
     var surround=new Dictionary<int,int>();
     for(int y=0;y<H;y++){
       foreach(int c in new[]{pixels[y*W],pixels[y*W+W-1]}){
         int s;surround.TryGetValue(c,out s);surround[c]=s+1;
       }
       for(int x=0;x<W;){
         int c=pixels[y*W+x],l=x++;
         while(x<W&&Near(pixels[y*W+x],c,2))x++;
         int n=x-l;if(n<24||n>1200||l==0||x==W)continue;
         int k=((c>>20)&15)*256+((c>>12)&15)*16+((c>>4)&15);
         Tuple<int,int> last;buckets.TryGetValue(k,out last);
         buckets[k]=Tuple.Create(n+(last==null?0:last.Item1),c);
       }
     }
     var border=surround.OrderByDescending(k=>k.Value).Take(3).Select(k=>k.Key).ToArray();
     foreach(var v in buckets.Values.Where(v=>v.Item1>=240&&!Near(v.Item2,Green,7)&&!border.Any(c=>Near(c,v.Item2,5))).OrderByDescending(v=>v.Item1).Take(8))yield return v.Item2;
   }
   void ReadColor(int color){
     int tol=Near(color,Green,1)?6:5;
     for(int i=0;i<pixels.Length;i++)mask[i]=Near(pixels[i],color,tol);
     int[] sum=new int[H];
     for(int i=0;i<mask.Length;i++)if(mask[i])sum[i/W]++;
     for(int y=0;y<H;){
       if(sum[y]<16){y++;continue;}
       int u=y;while(y<H&&sum[y]>=16)y++;
       int h=y-u;if(h<25||h>48)continue;
       int[] count=new int[W];
       for(int a=u;a<y;a++)for(int x=0;x<W;x++)if(mask[a*W+x])count[x]++;
       for(int x=0;x<W;){
         if(count[x]<=h*.32){x++;continue;}
         int l=x;while(x<W&&count[x]>h*.32)x++;
         if(x-l<46||x-l>1200)continue;
         if(Rows.Any(o=>Math.Abs(o.L-l)<5&&Math.Abs(o.R-x)<5&&Math.Abs(o.U-u)<4&&Math.Abs(o.D-y)<4))continue;
         int observed= color;
         var swatch=new Dictionary<int,int>();
         for(int yy=u+4;yy<y-4;yy++)
           foreach(int xx in new[]{l+5,l+6,x-6,x-7}){
             int p=pixels[yy*W+xx];if(!Near(p,color,tol+1))continue;
             int n;swatch.TryGetValue(p,out n);swatch[p]=n+1;
           }
         if(swatch.Count>0)observed=swatch.OrderByDescending(k=>k.Value).First().Key;
         int bg=Luma(observed),bright=0,dark=0;
         for(int yy=u+8;yy<y-7;yy++)for(int xx=l+9;xx<x-9;xx++){
           int change=Luma(pixels[yy*W+xx])-bg;
           if(change>8)bright+=Math.Min(100,change);else if(change< -8)dark+=Math.Min(100,-change);
         }
         if(bright+dark<50)continue;
         var bb=new Bubble{L=l,R=x,U=u,D=y,Back=observed,LightInk=bright>dark*1.18};
         int st=l+7,en=x-8;
         int[] d=new int[h];
         for(int k=6;k<h-4;k++){
            int a=(u+k)*W;
            for(int j=st;j<en;j++) if(Math.Abs(Tone(a+j,bb)-Tone(a+j-W,bb))>=2)d[k]++;
         }
         int max=d.Max();if(max<9)continue;
         foreach(int k in Enumerable.Range(0,h).Where(i=>d[i]>=Math.Max(5,max*.32)).OrderByDescending(i=>d[i])){
           int pos=u+k;if(bb.YE.All(t=>Math.Abs(pos-t)>1))bb.YE.Add(pos);
         }
         bb.YE.Sort();
         if(bb.YE.Count<2||bb.YE.Count>12||bb.YE.Last()-bb.YE[0]<3||bb.YE.Last()-bb.YE[0]>27)continue;
         for(int j=st+1;j<en;j++){
           int cnt=0;for(int a=bb.YE[0];a<bb.YE.Last();a++)if(Math.Abs(Tone(a*W+j,bb)-Tone(a*W+j-1,bb))>=2)cnt++;
           if(cnt>=3)bb.XE.Add(j);
         }
         if(bb.XE.Count<4)continue;
         if(Rows.Count<20)Rows.Add(bb);
       }
     }
   }
   void Detect(double manualX,double manualY,int pick){
     foreach(int color in Colors(pick)){ReadColor(color);if(Rows.Count>=20)break;}
     Rows=Rows.OrderBy(o=>o.U).ThenBy(o=>o.L).ToList();
     if(Rows.Count==0)return;
     // Fit each bubble separately. A common vertical grid stabilizes lines which
     // have too few horizontal edges to estimate their own height.
     var pooled=Rows.SelectMany(v=>v.YE).Distinct().OrderBy(v=>v).ToArray();
     foreach(var b in Rows){
       // A selection boundary near a margin can cut through a real block.
       // Fit the regularly spaced interior edges instead of that first/last seam.
       var interior=b.XE.Where(x=>x>b.L+9&&x<b.R-10).ToArray();
       int[] xedges=interior.Length>=5?interior:b.XE.ToArray(), yedges=b.YE.ToArray();
       List<Measure> xc,yc;
       var xx=Fit(W,xedges,0,manualX,out xc);
       var yy=Fit(H,yedges,xx.Step,manualY,out yc);
       if(manualY<=0&&Rows.Count>1){
         List<Measure> unused;var shared=Fit(H,pooled,xx.Step,0,out unused);
         double err=Residual(shared.Step,shared.Phase,b.YE);
         if(err<=.32&& (yy.Ambiguous||Math.Abs(yy.Step-shared.Step)<.4||shared.Loss+.12<yy.Loss))yy=shared;
       }
       b.Noisy=b.XE.Skip(1).Select((v,i)=>v-b.XE[i]).Count(v=>v==1)*5>b.XE.Count;
       SetGrid(b,xx,yy);
       FindClear(b);
       if(localStrokes)FindLocalStrokes(b);
       if(manualX<=0&&manualY<=0&&!b.Noisy&&xx.Step<=6&&yy.Step<=6&&xx.Step*yy.Step<=36)
         b.Options=MakeOptions(b,xx,yy,xc,yc);
     }
     Rows.RemoveAll(b=>b.ys.Length<1||b.ys.Length>14||b.xs.Length<3||b.ys.Any(a=>a<0||a>=H)||b.xs.Any(a=>a<0||a>=W));
     if(Rows.Count>0){var b=Rows[0];ScaleX=b.StepX;ScaleY=b.StepY;OriginX=b.PhaseX;OriginY=b.PhaseY;}
   }
   void FindClear(Bubble b){
     // Use sparse ink traces just beyond the band of across-row mosaic edges.
     if(b.Noisy||b.StepX<2.6||b.StepY<2.6)return;
     int first=b.YE.First(),last=b.YE.Last();
     foreach(int y in new[]{first-2,first-1,last,last+1}){
       if(y<b.U+5||y>=b.D-4)continue;
       int ink=0,nonGrid=0,edges=0,peak=0;
       for(int x=b.L+9;x<b.R-10;x++){
         int a=At(x,y,b);
         if(a>14)ink++;
         peak=Math.Max(peak,a);
         if(Math.Abs(a-At(x-1,y,b))<10)continue;
         edges++;
         double k=(x-b.PhaseX)/b.StepX;
         if(Math.Abs(k-Math.Round(k))*b.StepX>.59)nonGrid++;
       }
       if(ink>=2&&peak>=32&&ink<Math.Max(8,(b.R-b.L)*.37)&&edges>=3&&nonGrid>=3&&nonGrid>=edges*.24)
          b.ClearRows.Add(y);
     }
   }
   void FindLocalStrokes(Bubble b){
     if(b.Noisy||b.StepX<2.6||b.StepY<2.6||b.StepX>6||b.StepY>6)return;
     int first=b.YE.First(),last=b.YE.Last(),lo=b.L+9,hi=b.R-9;
     Func<int,int> Cell=y=>(int)Math.Floor((y+.5-b.PhaseY)/b.StepY);
     for(int y=Math.Max(b.U+7,first-3);y<=Math.Min(b.D-5,last+2);y++){
       if(b.ClearRows.Contains(y))continue;
       bool outer=y<first||y>=last;
       int compare=-1,confirm=-1;
       if(!outer){
         if(y!=first&&y!=last-1)continue;
         int dy=y==first?1:-1;
         compare=y+dy;confirm=y+2*dy;
         if(confirm<first||confirm>=last||Cell(y)!=Cell(compare)||Cell(y)!=Cell(confirm))continue;
       }else{
         // Don't reuse a row that's an exact continuation of the mosaic plateau.
         int inside=y<first?first:last-1;
         int changed=0;
         for(int x=lo;x<hi;x++)if(Math.Abs(At(x,y,b)-At(x,inside,b))>10)changed++;
         if(changed<2)continue;
       }
       var trace=new int[hi-lo];
       int countInk=0;
       for(int x=lo;x<hi;x++){
         int a=At(x,y,b);
         if(!outer){
           int p=At(x,compare,b),q=At(x,confirm,b);
           // A surviving dark/bright stroke on an otherwise flat grid cell.
           if(Math.Max(p,q)>33||Math.Abs(p-q)>7||a-Math.Max(p,q)<22)a=0;
         }
         trace[x-lo]=a;
         if(a>=16)countInk++;
       }
       if(countInk<2||countInk>trace.Length*.37)continue;
       for(int i=0;i<trace.Length;){
         if(trace[i]<16){i++;continue;}
         int u=i++;while(i<trace.Length&&trace[i]>=16)i++;
         int n=i-u;if(n>9)continue;
         int peak=0,edge=0;
         for(int k=u;k<=i;k++){
           int a=k<i?trace[k]:0,prev=k==u?0:trace[k-1];
           peak=Math.Max(peak,a);
           if(Math.Abs(a-prev)<18)continue;
           double p=(k+lo-b.PhaseX)/b.StepX;
           if(Math.Abs(p-Math.Round(p))*b.StepX>.57)edge++;
         }
         if(peak<36||edge<1||(n==1&&peak<78))continue;
         // A single weak point next to an estimated grid edge is not evidence.
         if(edge==1&&peak<64&&n<3)continue;
         b.LocalStrokes.Add(new StrokeSpan(y,lo+u,lo+i));
       }
     }
     // Isolated one-pixel flecks are often noise, not glyphs. A row can survive
     // with two spatially separated runs, or with one well-supported short run.
     b.LocalStrokes=b.LocalStrokes.GroupBy(s=>s.Y).Where(g=>g.Count()>=2||g.Any(s=>s.R-s.L>=2))
       .SelectMany(g=>g).ToList();
   }
   static void SetGrid(Bubble b,Measure x,Measure y){
     b.StepX=x.Step;b.StepY=y.Step;b.PhaseX=x.Phase;b.PhaseY=y.Phase;
     b.Uncertain=b.Noisy||x.Ambiguous||y.Ambiguous;
     int a=(int)Math.Round((b.YE.First()-y.Phase)/y.Step),m=(int)Math.Round((b.YE.Last()-y.Phase)/y.Step);
     int k=(int)Math.Floor((b.L+4-x.Phase)/x.Step),n=(int)Math.Ceiling((b.R-4-x.Phase)/x.Step);
     b.px=Grid(x.Step,k,n,x.Phase);b.py=Grid(y.Step,a,m,y.Phase);
     b.xs=b.px.Select(q=>(int)Math.Floor(q+.5)).ToArray();
     b.ys=b.py.Select(q=>(int)Math.Floor(q+.5)).ToArray();
   }
   List<Bubble> MakeOptions(Bubble source,Measure x,Measure y,List<Measure> xc,List<Measure> yc) {
     var list=new List<Bubble>();
     var combos=new List<Tuple<Measure,Measure>>();
     foreach(var cy in yc.Take(7))combos.Add(Tuple.Create(x,cy));
     foreach(var cx in xc.Take(3))combos.Add(Tuple.Create(cx,y));
     foreach(var cx in xc.Take(2))foreach(var cy in yc.Take(2))combos.Add(Tuple.Create(cx,cy));
     foreach(var pair in combos){
       var ax=pair.Item1;var ay=pair.Item2;
       if(Math.Abs(ax.Step-x.Step)>Math.Max(.25,x.Step*.08)||Math.Abs(ay.Step-y.Step)>Math.Max(1.15,y.Step*.28)
          || ax.Step>6||ay.Step>6||ax.Step*ay.Step>36) continue;
       var b=new Bubble{L=source.L,R=source.R,U=source.U,D=source.D,XE=source.XE,YE=source.YE,Back=source.Back,LightInk=source.LightInk,ClearRows=source.ClearRows,LocalStrokes=source.LocalStrokes};
       SetGrid(b,ax,ay);
       if(b.xs.Length<3||b.ys.Length<2||b.ys.Length>14||b.xs.Any(j=>j<0||j>=W)||b.ys.Any(j=>j<0||j>=H))continue;
       if(b.px.SequenceEqual(source.px)&&b.py.SequenceEqual(source.py))continue;
       if(list.Any(o=>o.px.SequenceEqual(b.px)&&o.py.SequenceEqual(b.py)))continue;
       b.PriorCost=Math.Max(0,ax.Loss-x.Loss)+Math.Max(0,ay.Loss-y.Loss);
       // A viable alternative is an estimate even if the edge fit alone looked decisive.
       b.Uncertain=true;
       list.Add(b);
     }
     return list;
   }
   static double[] Grid(double step,int a,int end,double origin){
     return Enumerable.Range(0,Math.Max(0,end-a)).Select(k=>Math.Floor((origin+(a+k+.5)*step-.5)*16+1e-6)/16).ToArray();
   }
   sealed class Measure{
     public double Step,Phase,Loss;
     public bool Ambiguous;
   }
   static double Residual(double s,double p,IEnumerable<int> edges){
     double loss=0;int n=0;
     foreach(int q in edges){
       double a=(q-p)/s;
       double d=Math.Abs(a-Math.Round(a))*s;
       loss+=Math.Min(d*d,1.5);n++;
     }
     return loss/n;
   }
   static Measure Fit(int length,int[] edges,double prior,double manual,out List<Measure> alternatives){
     const double lo=2.0,hi=16.0;
     var adjacent=new List<int>();
     for(int i=1;i<edges.Length;i++)adjacent.Add(edges[i]-edges[i-1]);
     double start=manual>0?manual:lo,end=manual>0?manual:hi;
     var byStep=new List<Measure>();
     Action<double,double,double> test=(s,p,extra)=>{
       double bad=0,rms=0,miss=0;
       foreach(int k in edges) {
         double a=(k-p)/s;
         double e=Math.Abs(a-Math.Round(a))*s;
         bad+=e>.57?1:0;
         rms+=Math.Min(e*e,1.5);
       }
       foreach(int d in adjacent){
         if(d<.49*s)miss+=1;
         else miss+=.15*Math.Max(0,Math.Min(5,Math.Round(d/s))-1);
       }
       double loss=(bad*.65+rms*.35+miss*.22)/edges.Length;
       if(prior>0)loss+=.065*Math.Abs(Math.Log(s/prior));
       loss+=extra;
       if(byStep.Count==0||Math.Abs(s-byStep[byStep.Count-1].Step)>1e-6)
         byStep.Add(new Measure{Step=s,Phase=p,Loss=loss});
       else if(loss<byStep[byStep.Count-1].Loss)
         byStep[byStep.Count-1]=new Measure{Step=s,Phase=p,Loss=loss};
     };
     // Include grids derived from scaling the entire unedited screenshot.

     for(int n=Math.Max(1,(int)Math.Floor(length/hi));n<=Math.Ceiling(length/lo);n++){
       double s=length/(double)n;if(s<lo||s>hi)continue;
       if(manual>0&&Math.Abs(s-manual)>.00501)continue;
       test(s,0,-.045);
     }
     var prev=byStep.OrderBy(m=>m.Loss).FirstOrDefault();
     for(double s=start;s<=end+1e-7;s+=.035){
       int phases=(int)Math.Ceiling(s/.22);
       for(int k=0;k<phases;k++)test(s,k*s/phases,0);
     }
     var prelim=byStep.OrderBy(m=>m.Loss).First();
     if((prev==null||prelim!=prev)&&manual==0){
       double best=prelim.Step;
       for(double s=Math.Max(lo,best-.041);s<=Math.Min(hi,best+.041);s+=.004){
         int phases=(int)Math.Ceiling(s/.10);
         for(int k=0;k<phases;k++)test(s,k*s/phases,0);
       }
     }
     var bestFit=byStep.OrderBy(m=>m.Loss).First();
     alternatives=new List<Measure>();
     if(manual<=0){
       // Retain both whole-image grids and shifted grids. Compare their sampling
       // positions near the text, not the raw phase numbers (phases wrap).
       double where=(edges[0]+edges[edges.Length-1])*.5;
       var ordered=byStep.Where(m=>m!=bestFit&&m.Loss<=bestFit.Loss+.25)
         .Concat(byStep.TakeWhile(m=>m.Phase==0).Where(m=>m!=bestFit&&m.Loss<=bestFit.Loss+.34))
         .OrderBy(m=>m.Loss).ToArray();
       foreach(var q in ordered){
         double pq=q.Phase+Math.Round((where-q.Phase)/q.Step)*q.Step;
         if(new[]{bestFit}.Concat(alternatives).Any(s=>{
           double ps=s.Phase+Math.Round((pq-s.Phase)/s.Step)*s.Step;
           return Math.Abs(q.Step-s.Step)<.112&&Math.Abs(pq-ps)<.19;
         }))continue;
         q.Ambiguous=true;
         alternatives.Add(q);if(alternatives.Count>=16)break;
       }
     }
     if(manual<=0){
       var other=byStep.Where(m=>Math.Abs(m.Step-bestFit.Step)>Math.Max(.36,bestFit.Step*.095)).OrderBy(m=>m.Loss).FirstOrDefault();
       bestFit.Ambiguous=edges.Length<3||bestFit.Loss>.31||(other!=null&&other.Loss<bestFit.Loss+.04);
     }
     return bestFit;
   }
   public int At(int x,int y,Bubble b){return Tone(y*W+x,b);}
 }
}