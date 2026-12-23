using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Drawing=System.Drawing;
using System.Threading;

partial class MusicBar {
 [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd,uint affinity);
 [DllImport("ntdll.dll")] static extern int RtlGetVersion([In,Out] int[] version);
 WriteableBitmap texture;
 ImageBrush surface;
 bool excluded;
 Capture worker;
 void BindBackdrop(){
  IsVisibleChanged+=delegate{RefreshBackdrop();};
  Closed+=delegate{ReleaseBuffer();};
 }
 void ReleaseBuffer(){
  CompositionTarget.Rendering-=OnRender;
  if(worker!=null){worker.Stop();worker=null;}
  texture=null;surface=null;glass.Background=null;
 }
 void RefreshBackdrop(){
  ReleaseBuffer();
  var hwnd=new WindowInteropHelper(this).Handle;
  if(hwnd==IntPtr.Zero)return;
  if(!IsVisible || theme!="Жидкое стекло"){
   if(excluded)SetWindowDisplayAffinity(hwnd,0);
   excluded=false;return;
  }
  glass.Background=Paint("#B8364353");
  // Windows before build 19041 replaces the excluded area with black.
  var version=new int[71];version[0]=284;
  if(RtlGetVersion(version)!=0 || version[3]<19041)return;
  excluded=SetWindowDisplayAffinity(hwnd,0x11);
  if(excluded){
   worker=new Capture(this);
   CompositionTarget.Rendering+=OnRender;
  }
 }
 TimeSpan lastRender=TimeSpan.MinValue;
 void OnRender(object sender,EventArgs args){
  var time=((RenderingEventArgs)args).RenderingTime;
  if(time==lastRender || worker==null || !IsVisible || glass.ActualWidth<1 || glass.ActualHeight<1)return;
  lastRender=time;
  Point a=glass.PointToScreen(new Point(0,0));
  Point b=glass.PointToScreen(new Point(glass.ActualWidth,glass.ActualHeight));
  int w=(int)Math.Round(b.X-a.X), h=(int)Math.Round(b.Y-a.Y);
  if(w<1 || h<1 || a.Y<System.Windows.Forms.SystemInformation.VirtualScreen.Top)return;
  int capacity=Math.Max(h,(int)Math.Ceiling(98.0*w/310)+2);
  if(texture==null || texture.PixelWidth!=w || texture.PixelHeight<capacity){
   texture=new WriteableBitmap(w,capacity,96,96,PixelFormats.Bgr32,null);
   surface=new ImageBrush(texture){Stretch=Stretch.Fill};
  }
  // Crop the fixed texture, so the existing pixels never stretch on hover.
  var view=new Rect(0,0,1,(double)h/texture.PixelHeight);
  if(surface.Viewbox!=view)surface.Viewbox=view;
  worker.Request(new Drawing.Rectangle((int)Math.Round(a.X),(int)Math.Round(a.Y),w,h),texture.PixelHeight);
 }
 // Only one frame may be in flight. No queue of stale desktop samples.
 sealed class Capture {
  readonly MusicBar owner;
  readonly AutoResetEvent ready=new AutoResetEvent(false);
  volatile bool stopped,waiting;
  Drawing.Rectangle area;
  int capacity;
  public Capture(MusicBar bar){
   owner=bar;
   new Thread(Loop){Name="Music Bar backdrop",IsBackground=true}.Start();
  }
  public void Request(Drawing.Rectangle bounds,int height){
   if(waiting || stopped)return;
   area=bounds;capacity=height;waiting=true;ready.Set();
  }
  public void Stop(){lock(ready){stopped=true;ready.Set();}}
  void Loop(){
   Drawing.Bitmap bitmap=null;
   Drawing.Graphics graphics=null;
   IntPtr pixels=IntPtr.Zero;
   try{
    while(ready.WaitOne() && !stopped){
     var region=area;
     int stride=region.Width*4;
     if(bitmap==null || bitmap.Width!=region.Width || bitmap.Height!=capacity){
      if(graphics!=null)graphics.Dispose();
      if(bitmap!=null)bitmap.Dispose();
      Marshal.FreeHGlobal(pixels);pixels=IntPtr.Zero;
      pixels=Marshal.AllocHGlobal(stride*capacity);
      bitmap=new Drawing.Bitmap(region.Width,capacity,stride,Drawing.Imaging.PixelFormat.Format32bppRgb,pixels);
      graphics=Drawing.Graphics.FromImage(bitmap);
     }
     try{
      graphics.CopyFromScreen(region.Location,Drawing.Point.Empty,region.Size);
      graphics.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
     }catch(System.ComponentModel.Win32Exception){Thread.Sleep(250);waiting=false;continue;}
     if(stopped)break;
     owner.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(delegate{
      try{
       if(stopped || owner.worker!=this)return;
       var texture=owner.texture;
       if(texture==null || texture.PixelWidth!=region.Width || texture.PixelHeight<region.Height)return;
       texture.WritePixels(new Int32Rect(0,0,region.Width,region.Height),pixels,stride*region.Height,stride);
       if(owner.glass.Background!=owner.surface)owner.glass.Background=owner.surface;
      }finally{waiting=false;}
     }));
    }
   }finally{
    if(graphics!=null)graphics.Dispose();
    if(bitmap!=null)bitmap.Dispose();
    Marshal.FreeHGlobal(pixels);
    lock(ready)ready.Dispose();
   }
  }
 }
}
