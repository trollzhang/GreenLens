using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Collections.Generic;
namespace GreenLens {
 static class Style {
   public static Color Paper=Color.FromArgb(248,249,245),Deep=Color.FromArgb(14,50,43),Mint=Color.FromArgb(185,237,157),Ink=Color.FromArgb(23,56,47),Muted=Color.FromArgb(82,106,98),
    Accent=Color.FromArgb(23,106,76),Line=Color.FromArgb(213,225,217),Light=Color.FromArgb(231,243,231),Warn=Color.FromArgb(148,78,11),Cream=Color.FromArgb(255,244,218);
   public static Font Font(int size,bool bold=false){return new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
   public static void Text(Graphics g,string value,int x,int y,int width,int h,int size,Color color,bool bold=false,int align=0) {
     if(width<=0||h<=0)return;
     using(var f=Font(size,bold))using(var br=new SolidBrush(color))using(var sf=new StringFormat(StringFormat.GenericTypographic)){
       sf.FormatFlags=StringFormatFlags.NoWrap;sf.Trimming=StringTrimming.EllipsisCharacter;
       sf.LineAlignment=StringAlignment.Center;sf.Alignment=align==1?StringAlignment.Center:(align==2?StringAlignment.Far:StringAlignment.Near);
       g.DrawString(value,f,br,new RectangleF(x,y,width,h),sf);
     }
   }
   public static void Fill(Graphics g,int x,int y,int w,int h,Color c,int r=0){
     if(w<1||h<1)return;
     using(var br=new SolidBrush(c)){
       if(r<=0){g.FillRectangle(br,x,y,w,h);return;}
       using(var p=new GraphicsPath()){
         int d=Math.Min(Math.Min(w,h),r*2);
         p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();
         g.FillPath(br,p);
       }
     }
   }
   public static void Set(Graphics g){g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;g.SmoothingMode=SmoothingMode.AntiAlias;}
   public static void Mark(Graphics g,int x,int y,int s){
     for(int i=0;i<9;i++)Fill(g,x+i%3*s,y+i/3*s,s-2,s-2,(i==0||i==4||i==5)?Color.FromArgb(67,123,97):Mint,1);
   }
   public static void Patch(Graphics g,int[,] u,int x,int y,int w,int h,bool large=false,Color? background=null,bool light=false){
     if(u==null||u.Length==0){Fill(g,x,y,w,h,Paper,6);return;}
     Color baseColor=background??Color.FromArgb(157,242,159),ink=light?Color.FromArgb(242,242,242):Color.FromArgb(22,22,22);
     Fill(g,x,y,w,h,baseColor,6);
     int m=u.GetLength(0),n=u.GetLength(1);
     float step=Math.Min(large?14:9,Math.Min((w-10)/(float)n,(h-5)/(float)m));
     int x0=(int)Math.Round(x+(w-n*step)*.5),y0=(int)Math.Round(y+(h-m*step)*.5);
     for(int j=0;j<m;j++)for(int i=0;i<n;i++){
       double a=Math.Min(220,u[j,i])/220.0;
       var c=Color.FromArgb((int)Math.Round(baseColor.R+(ink.R-baseColor.R)*a),(int)Math.Round(baseColor.G+(ink.G-baseColor.G)*a),(int)Math.Round(baseColor.B+(ink.B-baseColor.B)*a));
       int l=(int)Math.Round(i*step),t=(int)Math.Round(j*step);
       Fill(g,x0+l,y0+t,(int)Math.Round((i+1)*step)-l,(int)Math.Round((j+1)*step)-t,c);
     }
   }
   public static Bitmap Report(List<Result> results){
     var img=new Bitmap(1200,211+212*results.Count);
     using(var g=Graphics.FromImage(img)){
       g.Clear(Paper);Set(g);
       Fill(g,0,0,img.Width,125,Deep);Mark(g,44,37,18);
       Text(g,"青格   /   微信字形比对",124,14,720,92,37,Color.White,true);
       Text(g,"离线估读   ·   "+results.Count+" 条气泡",800,18,350,84,22,Mint,false,2);
       for(int j=0;j<results.Count;j++){
         var r=results[j];int y=140+j*212;
         Fill(g,40,y+9,60,44,Deep,10); Text(g,(j+1).ToString("00"),40,y+9,60,44,22,Mint,true,1);
         Text(g,r.Text,119,y+4,1035,54,30,Ink,true);
         Text(g,"截图色块",42,y+63,133,30,18,Muted,true);
         Text(g,"候选字形",617,y+63,133,30,18,Muted,true);
         Patch(g,r.Seen,42,y+96,540,65,true,r.Region.BackColor,r.Region.LightInk);Patch(g,r.Model,617,y+96,540,65,true,r.Region.BackColor,r.Region.LightInk);
         Text(g,r.Details,44,y+166,886,34,17,r.Good&&!r.Parts.Any(p=>p.Weak)?Muted:Warn);
         Text(g,r.Region.Grid,930,y+166,226,34,17,Muted,false,2);
         Fill(g,42,y+206,1115,1,Line);
       }
       Text(g,"按绿色通道均方根误差比对，数值越小越接近。字形可能重合，结果不是原文证明。",44,img.Height-57,1110,40,18,Muted);
     }
     return img;
   }
   public static void SaveReport(List<Result> rows,string dest,bool overwrite){
     dest=Path.GetFullPath(dest);
     if(!dest.EndsWith(".png",StringComparison.OrdinalIgnoreCase))throw new Exception("文件名应以 .png 结尾。");
     string tmp=Path.Combine(Path.GetDirectoryName(dest),Guid.NewGuid().ToString("N")+".tmp");
     try{
       using(var bmp=Report(rows))bmp.Save(tmp,ImageFormat.Png);
       if(overwrite&&File.Exists(dest))File.Replace(tmp,dest,null);
       else File.Move(tmp,dest);
     } finally{if(File.Exists(tmp))File.Delete(tmp);}
   }
   public static Bitmap Open(string path){
     using(var raw=Image.FromFile(path)){
       if(raw.Width>8192||raw.Height>8192||(long)raw.Width*raw.Height>20000000)throw new Exception("图片过大，请选择小于 2000 万像素的截图。");
       return new Bitmap(raw);
     }
   }
   public static Button Btn(string name,int w,bool highlight=false){
     var b=new Button{Text=name,AutoSize=false,Width=w,Height=38,FlatStyle=FlatStyle.Flat,Font=Font(14,true),ForeColor=highlight?Deep:Ink,BackColor=highlight?Mint:Color.White,Cursor=Cursors.Hand};
     b.FlatAppearance.BorderSize=highlight?0:1;b.FlatAppearance.BorderColor=Line;b.FlatAppearance.MouseOverBackColor=Color.FromArgb(216,244,205);
     return b;
   }
 }
 sealed class Canvas:Panel {
   public Canvas(){DoubleBuffered=true;ResizeRedraw=true;}
 }
 sealed class RankWindow:Form {
   public RankWindow(Result r,int number){
     Text="青格  /  第 "+number+" 条  ·  逐位候选";BackColor=Style.Paper;Font=Style.Font(14);
     FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;MinimizeBox=false;StartPosition=FormStartPosition.CenterParent;
     ClientSize=new Size(694,Math.Min(606,156+36*r.Parts.Count));
     var panel=new Canvas{AutoScroll=true,Bounds=new Rectangle(20,86,654,ClientSize.Height-137)};
     panel.AutoScrollMinSize=new Size(0,r.Parts.Count*36);
     panel.Paint+=(s,e)=>{
       var g=e.Graphics;Style.Set(g);g.TranslateTransform(0,panel.AutoScrollPosition.Y);
       for(int k=0;k<r.Parts.Count;k++){
         var p=r.Parts[k];int y=k*36;
         Style.Fill(g,0,y,631,35,p.Weak?Style.Cream:(k%2==0?Color.White:Style.Paper));
         Style.Text(g,(k+1).ToString("00")+(p.StrokeCount>0?" · 笔画":""),10,y,78,35,13,p.StrokeCount>0?Style.Warn:Style.Muted);
         for(int j=0;j<p.Top.Length;j++){
           var v=p.Top[j];int x=89+178*j;
           Style.Text(g,v.C.ToString(),x,y,60,35,19,j==0?Style.Accent:Style.Ink,j==0);
           Style.Text(g,v.Error.ToString("0.00"),x+55,y,95,35,14,Style.Muted);
         }
       }
     };
     Controls.Add(panel);KeyPreview=true;KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)Close();};
     Paint+=(s,e)=>{
       var g=e.Graphics;Style.Set(g);Style.Text(g,r.Text,24,7,641,44,21,Style.Ink,true);
       Style.Text(g,"位置",30,51,60,35,14,Style.Muted,true);
       for(int k=0;k<3;k++)Style.Text(g,new[]{"首选","候选二","候选三"}[k]+"    /    误差",105+k*178,51,169,35,14,Style.Muted,true);
       Style.Text(g,"浅黄色为需复核的位置。若含字母，按连续字宽联合选择，未必是单字误差最低者。",22,ClientSize.Height-43,659,34,13,Style.Muted);
     };
   }
 }
}