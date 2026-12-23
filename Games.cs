using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using D=System.Drawing;
using Forms=System.Windows.Forms;

partial class MusicBar {
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
 [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Bounds rect);
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref D.Point point);
 [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int index);
 [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h,int index,int style);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,System.Text.StringBuilder name,int length);
 [StructLayout(LayoutKind.Sequential)] struct Bounds {public int left,top,right,bottom;}
 readonly DispatcherTimer gameTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(90)};
 IntPtr foreground,handle;
 D.Rectangle arena;
 D.Point relative,dragOrigin,dragStart;
 string gameName,profile;
 bool dragging,passThrough,scanPending;
 int polls;
 double dpi=1;
 bool InGame {get{return !arena.IsEmpty;}}
 bool Attached {get{return docked && (!InGame || relative.Y==0);}}
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 const int PreviousId=0x451,NextId=0x452;
 bool previousKey,nextKey;
 bool Dota {get{return InGame && string.Equals(gameName,"dota2",StringComparison.OrdinalIgnoreCase);}}
 Cursor dotaCursor;
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
 static extern bool QueryFullProcessImageName(IntPtr process,int flags,System.Text.StringBuilder path,ref int length);
 [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access,bool inherit,int pid);
 [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
 static Cursor LoadDotaCursor(string executable){
  var folder=Path.GetDirectoryName(executable);
  var path=Path.GetFullPath(Path.Combine(folder,@"..\..\dota\resource\cursor\cursor_default.ani"));
  return File.Exists(path)?new Cursor(path):null;
 }
 void UpdateGameCursor(int pid){
  if(Dota && dotaCursor==null){
   // PROCESS_QUERY_LIMITED_INFORMATION only locates the installed game's resources.
   IntPtr process=OpenProcess(0x1000,false,pid);
   if(process!=IntPtr.Zero){
    try{
     var path=new System.Text.StringBuilder(32768);
     int length=path.Capacity;
     if(QueryFullProcessImageName(process,0,path,ref length))
      dotaCursor=LoadDotaCursor(path.ToString());
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
     catch(System.ComponentModel.Win32Exception){}catch(System.Runtime.InteropServices.COMException){}
    finally{CloseHandle(process);}
   }
  }
  root.Cursor=Dota?dotaCursor:null;
  root.ForceCursor=root.Cursor!=null;
 }
 int focusMisses;
 void TrackKeys(bool enable){
  if(enable){
   // Ctrl + Shift + arrows, MOD_NOREPEAT
   if(!previousKey)previousKey=RegisterHotKey(handle,PreviousId,0x4006,0x25);
   if(!nextKey)nextKey=RegisterHotKey(handle,NextId,0x4006,0x27);
  }else{
   if(previousKey)UnregisterHotKey(handle,PreviousId);
   if(nextKey)UnregisterHotKey(handle,NextId);
   previousKey=nextKey=false;
  }
 }
 IntPtr TrackMessage(IntPtr hwnd,int msg,IntPtr id,IntPtr data,ref bool handled){
  if(msg==0x21 && InGame){handled=true;return new IntPtr(3);} // MA_NOACTIVATE
  if(msg==0x312 && Dota && IsVisible && GetForegroundWindow()==foreground &&
    (id==(IntPtr)PreviousId || id==(IntPtr)NextId)){
   handled=true;
   ControlTrack(id==(IntPtr)NextId?1:-1);
  }
  return IntPtr.Zero;
 }
 void PlaceUnderTimer(){
  // Default HUD ends 54 px down at 1440p. Account for the floating window margin.
  int y=(int)Math.Round(arena.Height*54.0/1440)+Px(10)-(docked?0:Px(8));
  relative=ClampPosition(new D.Point((arena.Width-Px(Width))/2,y));
  scanPending=false;Opacity=1;
 }
 // Direct button clicks in Dota without expanding or activating the overlay.
 readonly DispatcherTimer buttonTimer=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(8)};
 bool DotaControlsOnly {get{return Dota && GetAsyncKeyState(0x12)>=0;}}
 bool OverControl(FrameworkElement button,Point screen){
  if(!button.IsVisible || !button.IsEnabled)return false;
  Point local=button.PointFromScreen(screen);
  return local.X>=0 && local.Y>=0 && local.X<button.ActualWidth && local.Y<button.ActualHeight;
 }
 bool OverControls(Point screen){
  return OverControl(prev,screen) || OverControl(toggle,screen) || OverControl(next,screen);
 }
 void UpdateButtons(){
  if(!Dota || !IsVisible || dragging || options.IsOpen || Mouse.Captured!=null)return;
  bool compact=DotaControlsOnly;
  var cursor=Forms.Cursor.Position;
  SetPass(compact && !OverControls(new Point(cursor.X,cursor.Y)));
  if(compact && expanded)Expand(false);
  else if(!compact && root.IsMouseOver && !expanded)Expand(true);
 }
 void SetupGames(){
  Closed+=delegate{if(dotaCursor!=null)dotaCursor.Dispose();};
  buttonTimer.Tick+=delegate{UpdateButtons();};
  SourceInitialized+=delegate{handle=new WindowInteropHelper(this).Handle;HwndSource.FromHwnd(handle).AddHook(TrackMessage);};
  IsVisibleChanged+=delegate{
   if(IsVisible){gameTimer.Start();CheckGame();}
   else {gameTimer.Stop();LeaveGame();observed=foreground=IntPtr.Zero;}
  };
  gameTimer.Tick+=delegate{CheckGame();};
  root.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
   if(!InGame || passThrough || DotaControlsOnly || !(cover.IsMouseOver || song.IsMouseOver || verse.IsMouseOver || artist.IsMouseOver))return;
   dragStart=Forms.Cursor.Position;dragOrigin=relative;
   dragging=root.CaptureMouse();e.Handled=dragging;
  };
  root.PreviewMouseMove+=delegate{
   if(!dragging)return;
   var p=Forms.Cursor.Position;
   relative=ClampPosition(new D.Point(dragOrigin.X+p.X-dragStart.X,dragOrigin.Y+p.Y-dragStart.Y));
   PositionBar();
  };
  root.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
   if(!dragging)return;
   dragging=false;root.ReleaseMouseCapture();e.Handled=true;
   try{File.WriteAllText(profile,relative.X+","+relative.Y);}
   catch(IOException){}catch(UnauthorizedAccessException){}
  };
  root.LostMouseCapture+=delegate{dragging=false;};
 }
 void SetPass(bool pass){
  if(handle==IntPtr.Zero || (InGame && pass==passThrough))return;
  int flags=GetWindowLong(handle,-20);
  SetWindowLong(handle,-20,(InGame?flags|0x08000000:flags&~0x08000000) & ~0x20 | (pass?0x20:0));
  passThrough=pass;
  if(pass)Expand(false);else if(InGame && !DotaControlsOnly && root.IsMouseOver)Expand(true);
 }
 void LeaveGame(){
  buttonTimer.Stop();TrackKeys(false);focusMisses=0;
  arena=D.Rectangle.Empty;scanPending=false;Opacity=1;
  UpdateGameCursor(0);SetPass(false);PositionBar();
 }
 static bool GameWindow(IntPtr hwnd,string exe){
  var name=new System.Text.StringBuilder(128);
  GetClassName(hwnd,name,128);
  switch(name.ToString()){
   case "UnityWndClass":case "UnrealWindow":case "GLFW30":case "Valve001":return true;
  }
  switch(exe.ToLowerInvariant()){
   case "cs2":case "dota2":case "gta5":case "gta5_enhanced":case "robloxplayerbeta":
   case "minecraft.windows":case "valorant-win64-shipping":case "league of legends":
   case "fortniteclient-win64-shipping":case "r5apex":case "overwatch":return true;
   default:return false;
  }
 }
 int Px(double value){return (int)Math.Round(value*dpi);}
 D.Point ClampPosition(D.Point p){
  return new D.Point(Math.Max(0,Math.Min(arena.Width-Px(Width),p.X)),
   Math.Max(0,Math.Min(arena.Height-Px(114),p.Y)));
 }
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
 IntPtr observed;
 string observedName="";
 static bool TemporaryOverlay(string name){
  switch(name.ToLowerInvariant()){
   case "screenclippinghost":case "screensketch":case "snippingtool":case "screensnippinghost":
   case "sharex":case "greenshot":case "lightshot":case "flameshot":case "picpick":
   case "snipaste":case "gamebar":case "gamebarftserver":case "gameoverlayui":
   case "shellexperiencehost":case "startmenuexperiencehost":case "searchhost":
   case "nvidia overlay":case "textinputhost":return true;
   default:return false;
  }
 }
 static string ProcessName(int pid){
  try{using(var proc=Process.GetProcessById(pid))return proc.ProcessName;}
  catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  return "";
 }
 void CheckGame(){
  if(!IsVisible || handle==IntPtr.Zero)return;
  var hwnd=GetForegroundWindow();
  TrackKeys(Dota && hwnd==foreground && !options.IsOpen);
  if(options.IsOpen || dragging || hwnd==handle || hwnd==IntPtr.Zero)return;
  bool switched=hwnd!=observed;
  if(switched || ++polls>=6){
   polls=0;
   int pid;GetWindowThreadProcessId(hwnd,out pid);
   if(switched || observedName=="")observedName=ProcessName(pid);
   observed=hwnd;
   // Do not replace the game or run a HUD scan while a capture surface has focus.
   if(TemporaryOverlay(observedName) || (GetWindowLong(hwnd,-20)&0x80)!=0)return;
   if(!Forms.Screen.FromHandle(hwnd).Primary){
    if(InGame && (!IsWindowVisible(foreground) || IsIconic(foreground) ||
        !Forms.Screen.FromHandle(foreground).Primary))LeaveGame();
    return;
   }
   bool changed=hwnd!=foreground;
   if(changed && Dota && ++focusMisses<3){polls=6;return;}
   focusMisses=0;
   Bounds rect;var origin=new D.Point();
   if(hwnd==GetShellWindow() || observedName=="" || observedName.Equals("explorer",StringComparison.OrdinalIgnoreCase) ||
      !GetClientRect(hwnd,out rect) || !ClientToScreen(hwnd,ref origin)){
    if(InGame)LeaveGame();return;
   }
   var monitor=Forms.Screen.PrimaryScreen.Bounds;
   var client=new D.Rectangle(origin.X,origin.Y,rect.right,rect.bottom);
   if(client.Contains(monitor) && (client.Width>monitor.Width+16 || client.Height>monitor.Height+16))return;
   var area=D.Rectangle.Intersect(monitor,client);
   dpi=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;
   bool full=area.Width>=monitor.Width-2 && area.Height>=monitor.Height-2;
   if(area.Width<Px(Width) || area.Height<Px(180) || (!full && !GameWindow(hwnd,observedName))){
    if(InGame)LeaveGame();return;
   }
   foreground=hwnd;
   gameName=observedName;
   if(changed || arena.Size!=area.Size){
    arena=area;
    UpdateGameCursor(pid);
    buttonTimer.IsEnabled=Dota;
    TrackKeys(Dota);
    profile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MusicBar."+gameName+(Dota?".timer.":".")+area.Width+"x"+area.Height+".position");
    relative=new D.Point((area.Width-Px(Width))/2,0);
    scanPending=!RestorePosition();
    if(Dota && scanPending)PlaceUnderTimer();
    if(scanPending)Opacity=0;
    else Opacity=1;
    PositionBar();
    SetPass(true);
    RaiseBar();return;
   }
   if(arena!=area){arena=area;PositionBar();}
   RaiseBar();
  }
  if(!InGame || hwnd!=foreground)return;
  if(scanPending){
   scanPending=false;
   try{relative=ClampPosition(FindSpace(arena,Px(Width),Px(48),docked?0:Px(8)));}
   catch(System.ComponentModel.Win32Exception){}catch(ArgumentException){}
   finally{PositionBar();Opacity=1;}
  }
  if(Dota){UpdateButtons();return;}
  SetPass(GetAsyncKeyState(0x12)>=0 && !seek.IsMouseCaptured && !volume.IsMouseCaptured && Mouse.Captured==null);
 }
 void RaiseBar(){
  // HWND_TOPMOST, no movement, resize or focus change.
  SetWindowPos(handle,new IntPtr(-1),0,0,0,0,0x13);
 }
 bool RestorePosition(){
  try{
   if(!File.Exists(profile))return false;
   var parts=File.ReadAllText(profile).Split(',');
   int x,y;
   if(parts.Length!=2 || !int.TryParse(parts[0],out x) || !int.TryParse(parts[1],out y))return false;
   relative=ClampPosition(new D.Point(x,y));return true;
  }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 void ResetPlacement(){
  try{if(File.Exists(profile))File.Delete(profile);}
  catch(IOException){}catch(UnauthorizedAccessException){}
  if(Dota){PlaceUnderTimer();PositionBar();return;}
  scanPending=true;Opacity=0;
 }
 static D.Point FindSpace(D.Rectangle area,int width,int height,int inset){
  int depth=Math.Min(area.Height-height-inset,(int)(area.Height*.13));
  int center=(area.Width-width)/2;
  int offset=Math.Min(center,(int)(area.Width*.24));
  int left=center-offset;
  using(var image=new D.Bitmap(width+offset*2,depth+height+inset)){
   using(var g=D.Graphics.FromImage(image))g.CopyFromScreen(area.X+left,area.Y,0,0,image.Size);
   return PickSpace(image,width,height,inset,depth,offset,left);
  }
 }
 // Prefer the top centre. Dense short edges are common in lettering and HUD icons.
 static D.Point PickSpace(D.Bitmap image,int width,int height,int inset,int depth,int offset,int left){
  double best=double.MaxValue;
  var result=new D.Point();
  for(int row=0;row<=4;row++)for(int col=-2;col<=2;col++){
   int x0=offset+col*offset/2,y0=row*depth/4;
   int edges=0,count=0;
   for(int y=y0+inset+2;y<y0+inset+height-2;y+=4)
    for(int x=x0+4;x<x0+width-4;x+=4){
     var c=image.GetPixel(x,y);
     if(Contrast(c,image.GetPixel(x+2,y)) || Contrast(c,image.GetPixel(x,y+2)))edges++;
     count++;
    }
   double score=edges/(double)Math.Max(1,count)+row*.009+Math.Abs(col)*.022;
   if(score<best){best=score;result=new D.Point(left+x0,y0);}
  }
  return result;
 }
 static bool Contrast(D.Color a,D.Color b){
  return Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B)>120;
 }
}
