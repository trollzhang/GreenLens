using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.IO;
using System.Threading.Tasks;
using System.Reflection;
namespace GreenLens {
 sealed class Window:Form{
   Canvas left=new Canvas(),list=new Canvas();
   Button choose=Style.Btn("打开截图",110,true), paste=Style.Btn("粘贴图片",110),copy=Style.Btn("复制文字",107),save=Style.Btn("导出对照图",130),again=Style.Btn("重新识别",107);
   ComboBox fontList=new ComboBox();
   Button fontImport=Style.Btn("导入字体",94),apply=Style.Btn("应用设置",98,true);
   CheckBox manual=new CheckBox{Text="手动块宽/高",AutoSize=false,Width=124,Height=32,Cursor=Cursors.Hand};
   NumericUpDown blockX=StepBox(),blockY=StepBox();
   FontChoice activeFont;
   static NumericUpDown StepBox(){return new NumericUpDown{Minimum=2.00M,Maximum=16.00M,Increment=.10M,DecimalPlaces=2,Value=3.80M,TextAlign=HorizontalAlignment.Center,Width=62,ThousandsSeparator=false};}
   Button colorPick=Style.Btn("点选底色",109),colorReset=Style.Btn("恢复自动",99);
   CheckBox showStrokes=new CheckBox{Text="标出笔画",AutoSize=false,Checked=true,Size=new Size(84,35),Cursor=Cursors.Hand};
   bool picking;
   int chosenColor=Frame.NoPick;
   Rectangle imageArea;
   Bitmap image;string path;bool pending;List<Result> rows=new List<Result>();
   string status="等待截图",grid="";
   bool error=false;int hover=-1;Reader rd;
   public Window(string file=null){
     Text="青格 2.4  ·  微信字形比对";Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);Font=Style.Font(14);AutoScaleMode=AutoScaleMode.None;
     BackColor=Style.Paper;MinimumSize=new Size(1015,672);ClientSize=new Size(1110,779);StartPosition=FormStartPosition.CenterScreen;
     DoubleBuffered=true;ResizeRedraw=true;AllowDrop=true;KeyPreview=true;
     left.BackColor=Color.White;list.AutoScroll=true;list.BackColor=Style.Paper;
     fontList.DropDownStyle=ComboBoxStyle.DropDownList;fontList.Font=Style.Font(14);fontList.DropDownWidth=385;
     fontList.Items.Add(new FontChoice("微软雅黑 UI（默认）","Microsoft YaHei UI"));
     fontList.Items.Add(new FontChoice("苹方（PingFang SC）","PingFang SC"));
     fontList.SelectedIndex=0;
     manual.Font=Style.Font(13);manual.ForeColor=Style.Ink;
     blockX.Font=blockY.Font=Style.Font(13);
     manual.CheckedChanged+=(s,e)=>{blockX.Enabled=blockY.Enabled=manual.Checked&&!pending;Invalidate();};
     apply.Click+=(s,e)=>{if(image==null){status="设置已选定，打开截图后应用。";Invalidate();}else Analyze();};
     fontImport.Click+=(s,e)=>ImportFont();
     Controls.AddRange(new Control[]{left,list,choose,paste,copy,save,again,fontList,fontImport,manual,blockX,blockY,apply,colorPick,colorReset});
     showStrokes.Font=Style.Font(12);showStrokes.ForeColor=Style.Ink;
     showStrokes.CheckedChanged+=(s,e)=>left.Invalidate();
     Controls.Add(showStrokes);
     colorPick.Click+=(s,e)=>{
       if(image==null||pending)return;
       picking=!picking;left.Cursor=picking?Cursors.Cross:Cursors.Hand;
       status=picking?"请点击左图中不含文字的气泡底色。":"已取消手动取色";colorReset.Enabled=picking||chosenColor!=Frame.NoPick;Invalidate(true);
     };
     colorReset.Click+=(s,e)=>{chosenColor=Frame.NoPick;picking=false;left.Cursor=Cursors.Hand;Analyze();};
     left.Paint+=ShowImage;list.Paint+=ShowItems;left.Cursor=Cursors.Hand;
     choose.Click+=(s,e)=>SelectFile();
     left.MouseClick+=(s,e)=>{
       if(!picking){SelectFile();return;}
       if(pending||image==null||!imageArea.Contains(e.Location))return;
       int x=Math.Min(image.Width-1,(e.X-imageArea.X)*image.Width/imageArea.Width);
       int y=Math.Min(image.Height-1,(e.Y-imageArea.Y)*image.Height/imageArea.Height);
       chosenColor=image.GetPixel(x,y).ToArgb()&0xffffff;picking=false;left.Cursor=Cursors.Hand;Analyze();
     };
     paste.Click+=(s,e)=>PasteImage();copy.Click+=(s,e)=>CopyRows();save.Click+=(s,e)=>Export();
     again.Click+=(s,e)=>Analyze();
     DragEnter+=(s,e)=>{if(!pending && (e.Data.GetDataPresent(DataFormats.FileDrop)||e.Data.GetDataPresent(DataFormats.Bitmap)))e.Effect=DragDropEffects.Copy;};
     DragDrop+=(s,e)=>{
       try{
         if(e.Data.GetDataPresent(DataFormats.FileDrop)){
            var fs=(string[])e.Data.GetData(DataFormats.FileDrop);if(fs.Length>0)LoadPath(fs[0]);
         }else if(e.Data.GetDataPresent(DataFormats.Bitmap)){var b=e.Data.GetData(DataFormats.Bitmap) as Image;if(b!=null)Use(new Bitmap(b),null);}
       }catch(Exception ex){Notice(ex.Message);}
     };
     list.MouseMove+=(s,e)=>{int i=Hit(e.Location);if(hover!=i){hover=i;left.Invalidate();list.Cursor=hover<0?Cursors.Default:Cursors.Hand;list.Invalidate();}};
     list.MouseLeave+=(s,e)=>{hover=-1;left.Invalidate();list.Invalidate();};
     list.MouseClick+=(s,e)=>{int i=Hit(e.Location);if(i>=0)using(var form=new RankWindow(rows[i],i+1))form.ShowDialog(this);};
     KeyDown+=(s,e)=>{
       if(!e.Control)return;
       switch(e.KeyCode){case Keys.O:SelectFile();break;case Keys.V:PasteImage();break;case Keys.C:CopyRows();break;case Keys.S:Export();break;default:return;}
       e.SuppressKeyPress=true;
     };
     Resize+=(s,e)=>Arrange();
     Shown+=(s,e)=>{if(!string.IsNullOrEmpty(file))LoadPath(file);};
     FormClosed+=(s,e)=>{if(image!=null)image.Dispose();if(!pending&&rd!=null)rd.Dispose();};
     FormClosing+=(s,e)=>{if(pending&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;status="正在完成当前识别，稍后可关闭";Invalidate();}};
     Arrange();RefreshView();
   }
   int Hit(Point pt){
      int y=pt.Y-list.AutoScrollPosition.Y;
      int i=y/174;
      if(pt.X>=list.ClientSize.Width-10||i<0||i>=rows.Count||y%174>161||rows[i].Parts.Count==0)return -1;
      return i;
   }
   void Arrange(){
      int w=ClientSize.Width,h=ClientSize.Height;
      int side=Math.Min(368,Math.Max(283,w/3));
      choose.Location=new Point(w-258,22);paste.Location=new Point(w-135,22);
      fontList.Bounds=new Rectangle(77,101,214,31);
      fontImport.Bounds=new Rectangle(303,96,98,36);
      manual.Location=new Point(435,99);
      blockX.Location=new Point(566,102);blockY.Location=new Point(657,102);
      apply.Bounds=new Rectangle(w-125,96,100,36);
      colorPick.Location=new Point(25,183);colorReset.Location=new Point(144,183);showStrokes.Location=new Point(253,185);
      left.Bounds=new Rectangle(25,230,side,h-303);
      list.Bounds=new Rectangle(49+side,189,w-68-side,h-262);
      again.Location=new Point(25,h-55);copy.Location=new Point(w-277,h-55);save.Location=new Point(w-155,h-55);
      Invalidate(true);
   }
   protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;Style.Set(g);int w=ClientSize.Width,h=ClientSize.Height;
      Style.Fill(g,0,0,w,82,Style.Deep);Style.Mark(g,25,24,12);
      Style.Text(g,"青格",77,9,92,62,28,Color.White,true);
      Style.Text(g,"微信字形比对",158,12,175,60,17,Style.Mint);
      Style.Text(g,"本机离线  /  无需账号",338,13,220,58,14,Color.FromArgb(195,218,204));
      Style.Fill(g,25,144,w-50,1,Style.Line);
      Style.Text(g,"字体",25,93,42,38,14,Style.Ink,true);
      Style.Text(g,"×",636,91,17,38,17,Style.Ink,false,1);
      Style.Text(g,manual.Checked?"px   ·   左宽 / 右高":"px   ·   自动测量",726,93,w-864,37,13,Style.Muted);
      Color sw=chosenColor!=Frame.NoPick?Color.FromArgb(chosenColor|unchecked((int)0xff000000)):rows.Count>0?rows[0].Region.BackColor:Style.Paper;
      Style.Fill(g,left.Right-28,193,17,17,Style.Line,3);Style.Fill(g,left.Right-26,195,13,13,sw,2);
      Style.Text(g,"原始截图",25,141,119,46,16,Style.Ink,true);
      if(image!=null)Style.Text(g,image.Width+" × "+image.Height+"  px",126,141,left.Width-104,46,13,Style.Muted,false,2);
      Style.Text(g,rows.Count>0?"候选文字   /   "+rows.Count+" 条":"候选文字",list.Left,141,183,46,16,Style.Ink,true);
      Style.Text(g,rows.Count>0?"点击卡片，查看逐字候选":"估读结果需要核对",list.Left+170,141,list.Width-179,46,13,Style.Muted,false,2);
      Style.Fill(g,24,h-66,w-48,1,Style.Line);
      Style.Text(g,status,again.Right+14,h-57,w-445,41,13,error?Style.Warn:Style.Muted);
   }
   void ShowImage(object s,PaintEventArgs e){
     var g=e.Graphics;Style.Set(g);int w=left.ClientSize.Width,h=left.ClientSize.Height;
     if(image==null){
       Style.Fill(g,13,14,w-26,h-28,Style.Light,12);
       using(var pen=new Pen(Color.FromArgb(131,171,142),1)){
         pen.DashStyle=DashStyle.Dash;g.DrawRectangle(pen,24,26,w-49,h-53);
       }
       int yy=h/2;
       Style.Fill(g,w/2-29,yy-84,58,58,Style.Deep,14);
       Style.Fill(g,w/2-12,yy-57,24,4,Style.Mint);Style.Fill(g,w/2-2,yy-67,4,24,Style.Mint);
       Style.Text(g,"拖入微信截图",10,yy-11,w-20,39,20,Style.Ink,true,1);
       Style.Text(g,"点击选图，或按 Ctrl + V 粘贴",9,yy+37,w-18,30,14,Style.Muted,false,1);
       Style.Text(g,"推荐原尺寸 PNG",10,yy+75,w-20,28,13,Style.Muted,false,1);
       return;
     }
     double zoom=Math.Min((w-24)/(double)image.Width,(h-70)/(double)image.Height);
     int iw=(int)(zoom*image.Width),ih=(int)(zoom*image.Height);
     var area=new Rectangle((w-iw)/2,(h-39-ih)/2,Math.Max(1,iw),Math.Max(1,ih));
     imageArea=area;
     g.InterpolationMode=zoom>=1?InterpolationMode.NearestNeighbor:InterpolationMode.HighQualityBicubic;
     g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(image,area,new Rectangle(0,0,image.Width,image.Height),GraphicsUnit.Pixel);
     if(showStrokes.Checked&&!picking){
       double zx=area.Width/(double)image.Width,zy=area.Height/(double)image.Height;
       var marked=rows.Where((_,i)=>hover<0||hover==i).SelectMany(row=>row.StrokePixels);
       using(var pen=new Pen(Color.FromArgb(255,163,38),1.15f)){
         foreach(var p in marked){
           float x1=(float)(area.X+(p.X+.5)*zx),y1=(float)(area.Y+(p.Y+.5)*zy);
           g.DrawEllipse(pen,x1-1.75f,y1-1.75f,3.5f,3.5f);
         }
       }
     }
     if(hover>=0 && hover<rows.Count){
       var r=rows[hover].Region;
       using(var p=new Pen(Style.Accent,2))g.DrawRectangle(p,(int)(area.X+zoom*r.L)-2,(int)(area.Y+zoom*r.U)-2,(int)(zoom*(r.R-r.L))+4,(int)(zoom*(r.D-r.U))+4);
     }
     string hint=picking?"点一下气泡内没有字的位置":grid!=""?"采样网格    "+grid:"点击更换图片";
     Style.Text(g,hint,8,h-43,w-16,33,13,Style.Muted,false,1);
   }
   void ShowItems(object s,PaintEventArgs e){
     var g=e.Graphics;Style.Set(g);int w=list.ClientSize.Width-6;
     if(rows.Count==0){
       Style.Fill(g,0,0,w,list.Height,Color.White,10);
       string[] titles={"01    截图保留完整气泡","02    逐位比较字形，不用语义补字","03    核对近似字，再复制或导出"};
       string[] desc={"自动识别单行消息的气泡底色，可手动取色。","按 14 像素采样，可切换字体、调整马赛克块宽和块高。","浅黄色标记表示存在近似字。仅保存你主动导出的图片。"};
       if(pending||error){
         Style.Text(g,pending?"正在比对字形…":"未得到可用结果",30,31,w-60,48,21,Style.Ink,true);
         Style.Text(g,status,30,82,w-60,45,14,Style.Muted);
         Style.Text(g,"请保留完整气泡和四周留白，使用未缩放的原图。",30,140,w-60,45,14,Style.Muted);
       }else{
         for(int i=0;i<3;i++){
           int y=19+i*Math.Min(115,(list.ClientSize.Height-55)/3);
           Style.Text(g,titles[i],28,y,w-52,47,17,Style.Ink,true);
           Style.Text(g,desc[i],28,y+43,w-52,34,14,Style.Muted);
         }
         Style.Text(g,"图片只在本机处理，不调用模型。",27,list.Height-62,w-57,40,14,Style.Accent,true);
       }
       return;
     }
     g.TranslateTransform(0,list.AutoScrollPosition.Y);
     for(int j=0;j<rows.Count;j++){
       int y=j*174;
       var r=rows[j]; bool warn=!r.Good||r.Parts.Any(t=>t.Weak);
       Style.Fill(g,0,y,w,161,j==hover?Style.Accent:Style.Line,11);Style.Fill(g,1,y+1,w-2,159,Color.White,10);
       Style.Fill(g,16,y+14,38,28,Style.Light,7);
       Style.Text(g,(j+1).ToString("00"),16,y+14,38,28,14,Style.Accent,true,1);
       Style.Text(g,r.Text,68,y+5,w-255,43,19,Style.Ink,true);
       Style.Text(g,r.Region.Grid,w-173,y+9,156,35,13,r.Region.Uncertain?Style.Warn:Style.Muted,false,2);
       if(r.StrokePixels.Count>0)Style.Text(g,r.StrokeSummary,w-173,y+44,156,24,12,Style.Warn,false,2);
       int half=w/2;
       Style.Text(g,"截图色块",17,y+46,180,22,12,Style.Muted);
       Style.Text(g,"候选字形",half+9,y+46,180,22,12,Style.Muted);
       Style.Patch(g,r.Seen,16,y+71,half-25,43,false,r.Region.BackColor,r.Region.LightInk);Style.Patch(g,r.Model,half+8,y+71,half-25,43,false,r.Region.BackColor,r.Region.LightInk);
       if(warn)Style.Fill(g,15,y+122,w-30,29,Style.Cream,6);
       Style.Text(g,r.Details,22,y+121,w-134,32,13,warn?Style.Warn:Style.Muted);
       if(r.Parts.Count>0)Style.Text(g,"逐字候选  ›",w-116,y+121,90,32,13,Style.Accent,true,2);
     }
   }
   void Notice(string msg){
     MessageBox.Show(this,msg,"青格",MessageBoxButtons.OK,MessageBoxIcon.Information);
   }
   void ImportFont(){
     if(pending)return;
     using(var f=new OpenFileDialog{Title="导入本地字体",Filter="字体文件（TTF / OTF / TTC）|*.ttf;*.otf;*.ttc",Multiselect=false}){
       if(f.ShowDialog(this)!=DialogResult.OK)return;
       try{
         var names=FontNames.Load(f.FileName);
         foreach(var n in names){
           bool seen=fontList.Items.Cast<FontChoice>().Any(t=>string.Equals(t.Path,n.Path,StringComparison.OrdinalIgnoreCase)&&t.Index==n.Index);
           if(!seen)fontList.Items.Add(n);
         }
         var pick=names.OrderByDescending(c=>{
           string label=c.Name.ToLowerInvariant();
           return (label.Contains("pingfang sc")||label.Contains("苹方-简")||label.Contains("蘋方-簡")?10:0)+(label.Contains("regular")||label.Contains("常规")||label.Contains("常規")?1:0);
         }).First();
         fontList.SelectedItem=fontList.Items.Cast<FontChoice>().First(t=>string.Equals(t.Path,pick.Path,StringComparison.OrdinalIgnoreCase)&&t.Index==pick.Index);
         status=names.Count>1?"已导入 "+names.Count+" 个字面，请选字体后点「应用设置」。":"已导入 "+names[0].Name+"，点「应用设置」重跑。";
         error=false;Invalidate();
         if(names.Count>1)fontList.DroppedDown=true;
       }catch(Exception e){Notice("导入失败："+e.Message);}
     }
   }
   void RefreshView(){
     manual.Enabled=fontImport.Enabled=fontList.Enabled=apply.Enabled=!pending;
     blockX.Enabled=blockY.Enabled=!pending&&manual.Checked;
     colorPick.Enabled=image!=null&&!pending;colorReset.Enabled=colorPick.Enabled&&(chosenColor!=Frame.NoPick||picking);
     choose.Enabled=paste.Enabled=!pending;again.Enabled=image!=null&&!pending;
     copy.Enabled=rows.Any(t=>t.Good)&&!pending;save.Enabled=rows.Count>0&&!pending;
     list.AutoScrollMinSize=new Size(0,rows.Count*174-(rows.Count==0?0:12));list.AutoScrollPosition=Point.Empty;
     hover=-1;Invalidate(true);
   }
   void SelectFile(){
     if(pending)return;
     using(var f=new OpenFileDialog{Title="选择微信截图",Filter="截图文件|*.png;*.bmp;*.jpg;*.jpeg",Multiselect=false}){
       if(f.ShowDialog(this)==DialogResult.OK)LoadPath(f.FileName);
     }
   }
   void LoadPath(string filename){
     if(pending)return;
     try{Use(Style.Open(filename),Path.GetFullPath(filename));}catch(Exception ex){Notice("图片打开失败："+ex.Message);}
   }
   void PasteImage(){
     if(pending)return;
     try{using(var pic=Clipboard.GetImage()){if(pic==null){Notice("剪贴板没有图片。");return;}Use(new Bitmap(pic),null);}}catch(Exception ex){Notice(ex.Message);}
   }
   void Use(Bitmap bmp,string filename){
     if(image!=null)image.Dispose();image=bmp;path=filename;chosenColor=Frame.NoPick;picking=false;left.Cursor=Cursors.Hand;Analyze();
   }
   async void Analyze(){
     if(image==null||pending)return;
     pending=true;rows.Clear();grid="";error=false;
     status="正在检测气泡底色…";RefreshView();
     var opt=new ScanOptions{Font=(FontChoice)fontList.SelectedItem,X=manual.Checked?(double)blockX.Value:0,Y=manual.Checked?(double)blockY.Value:0,Background=chosenColor};
     try{
       var pic=image;
       var data=await Task.Run(()=>{
         if(rd==null||opt.Font!=activeFont){
           if(rd!=null)rd.Dispose();rd=null;
           var a=new Reader(opt.Font);rd=a;activeFont=opt.Font;
         }
         return rd.Run(pic,(k,n)=>{if(!IsDisposed)BeginInvoke(new Action(()=>{status="正在识别    "+k+" / "+n;Invalidate();}));},opt);
       });
       rows=data;grid=(opt.X>0?"手动  ":"自动  ")+rd.GridInfo;
       if(opt.X==0 && rows.Count>0){
         blockX.Value=Math.Max(blockX.Minimum,Math.Min(blockX.Maximum,Math.Round((decimal)rd.WidthStep,2,MidpointRounding.AwayFromZero)));
         blockY.Value=Math.Max(blockY.Minimum,Math.Min(blockY.Maximum,Math.Round((decimal)rd.HeightStep,2,MidpointRounding.AwayFromZero)));
       }
       if(rows.Count==0){error=true;status="未找到气泡。可点选气泡里一处干净的底色再试。";grid="";}
       else status="测量 "+rows.Count+" 条气泡  ·  "+rows.Count(t=>t.Good)+" 条可读"+(rows.Any(t=>t.Region.Uncertain)?"  ·  估算值请核对":"");
     }catch(Exception e){error=true;status="识别失败："+e.Message;if(opt.Font.Family=="PingFang SC"&&e.Message.Contains("未安装苹方"))Notice(e.Message);}
     finally{pending=false;RefreshView();}
   }
   void CopyRows(){
     if(!copy.Enabled)return;
     try{Clipboard.SetText(string.Join(Environment.NewLine,rows.Where(r=>r.Good).Select(r=>r.Text)));status="已复制候选文字，请核对标记的位置。";Invalidate();}catch(Exception ex){Notice(ex.Message);}
   }
   void Export(){
     if(!save.Enabled)return;
     using(var f=new SaveFileDialog{Filter="PNG 对照图|*.png",FileName="字形对照_"+DateTime.Now.ToString("yyyyMMdd_HHmmss")+".png",OverwritePrompt=true,AddExtension=true}){
       if(f.ShowDialog(this)!=DialogResult.OK)return;
       try{
         if(string.Equals(Path.GetFullPath(f.FileName),path,StringComparison.OrdinalIgnoreCase)){Notice("请选择新文件名，保留原始截图。");return;}
         Style.SaveReport(rows,f.FileName,true);status="已保存对照图。";Invalidate();
       }catch(Exception ex){Notice("保存失败："+ex.Message);}
     }
   }
 }
 static class Program {
   [STAThread] public static int Main(string[] args){
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     if(args.Length>0&&args[0]=="--export"){
       if(args.Length!=3)return 2;
       try{using(var pic=Style.Open(args[1]))using(var rd=new Reader()){
         var rows=rd.Run(pic,null);if(rows.Count==0)return 3;
         Style.SaveReport(rows,args[2],false);return rows.Any(r=>r.Good)?0:4;
       }}catch{return 5;}
     }
     Application.Run(new Window(args.Length>0?args[0]:null));return 0;
   }
 }
}