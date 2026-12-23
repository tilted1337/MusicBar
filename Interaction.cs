using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

partial class MusicBar {
 bool expanded, seeking, canSeek;
 double duration,position,start,minSeek,maxSeek;
 string theme="Тёмная";
 Grid seek,volume;
 Border played,level;
 TextBlock elapsed,total,percent;

 DispatcherTimer closeDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(280)};
 void Setup(){
  seek=(Grid)root.FindName("seek"); volume=(Grid)root.FindName("volume");
  played=(Border)root.FindName("played");level=(Border)root.FindName("level");
  elapsed=(TextBlock)root.FindName("elapsed");total=(TextBlock)root.FindName("total");percent=(TextBlock)root.FindName("percent");
  root.MouseEnter+=delegate{closeDelay.Stop();if(!passThrough && !DotaControlsOnly)Expand(true);};
  root.MouseLeave+=delegate{closeDelay.Start();};
  closeDelay.Tick+=delegate{
   if(options.IsOpen || seek.IsMouseCaptured || volume.IsMouseCaptured)return;
   closeDelay.Stop();
   if(!root.IsMouseOver)Expand(false);
  };

  root.MouseRightButtonUp+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
   e.Handled=true;
   OpenOptions(false);
  };
  IsVisibleChanged+=delegate{if(!IsVisible)Expand(false);};
  BindDrag(seek,true);
  BindDrag(volume,false);
  seek.SizeChanged+=delegate{DrawTrack(position);};
  volume.SizeChanged+=delegate{if(expanded)DrawVolume(null);};
 }
 void Expand(bool show){
  if(expanded==show)return;
  expanded=show;
  if(show){DrawVolume(null);DrawTrack(position);}
  rail.Visibility=!show && duration>0?Visibility.Visible:Visibility.Hidden;
  double from=Height;
  BeginAnimation(HeightProperty,null);
  Height=(docked?56:64)+(show?50:0);
  if(IsVisible && SystemParameters.ClientAreaAnimation){
   BeginAnimation(HeightProperty,new DoubleAnimation(from,Height,TimeSpan.FromMilliseconds(165)){
    FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
  }
 }
 static string Clock(double seconds){
  var time=TimeSpan.FromSeconds(Math.Max(0,seconds));
  return time.ToString(time.TotalHours>=1?@"h\:mm\:ss":@"m\:ss");
 }
 void DrawTrack(double seconds){
  double ratio=duration>0?Math.Min(1,Math.Max(0,seconds/duration)):0;
  played.Width=ratio*seek.ActualWidth;
  progress.Width=ratio*rail.ActualWidth;
  elapsed.Text=duration>0?Clock(duration*ratio):"—";
  total.Text=duration>0?Clock(duration):"—";
  seek.Cursor=canSeek?System.Windows.Input.Cursors.Hand:System.Windows.Input.Cursors.Arrow;
  seek.Opacity=canSeek?1:.45;
  seek.ToolTip=canSeek?"Перемотка":"Плеер не поддерживает перемотку";
 }
 void DrawVolume(double? target){
  double v=OutputVolume.Access(target);
  level.Width=Math.Max(0,v)*volume.ActualWidth;
  percent.Text=v<0?"—":Math.Round(v*100)+"%";
 }
 void BindDrag(Grid bar,bool track){
  Action update=delegate{
   double x=System.Windows.Input.Mouse.GetPosition(bar).X;
   double ratio=Math.Max(0,Math.Min(1,x/Math.Max(1,bar.ActualWidth)));
   if(track)DrawTrack(ratio*duration);else DrawVolume(ratio);
  };
  bar.MouseLeftButtonDown+=delegate{
   if(track && (!canSeek || seeking))return;
   if(bar.CaptureMouse())update();
  };
  bar.MouseMove+=delegate{if(bar.IsMouseCaptured)update();};
  bar.MouseLeftButtonUp+=delegate{
   if(!bar.IsMouseCaptured)return;
   update();
   double ratio=played.Width/Math.Max(1,seek.ActualWidth);
   bar.ReleaseMouseCapture();
   if(track && canSeek)SeekTo(ratio);
  };
 }
 async void SeekTo(double ratio){
  var s=active;
  if(s==null)return;
  long ticks=TimeSpan.FromSeconds(Math.Max(minSeek,Math.Min(maxSeek,start+ratio*duration))).Ticks;
  seeking=true;
  try{
   bool ok=await System.Threading.Tasks.Task.Run(()=>Result(s.TryChangePlaybackPositionAsync(ticks)));
   if(ok && active==s){position=duration*ratio;lyricClock.Reset();SyncLyrics(lyricRate);}
  }catch(Exception){}
  finally{seeking=false;Tick();}
 }
 void ApplyTheme(){
  bool light=theme=="Светлая";
  root.Background=light?Brushes.White:theme=="Графит"?new SolidColorBrush(Color.FromRgb(43,47,54)):new SolidColorBrush(Color.FromRgb(12,12,12));
  root.Resources["paper"]=root.Background;
  root.Resources["ink"]=light?Brushes.Black:Brushes.White;
  root.Resources["secondary"]=light?Brushes.DimGray:Brushes.LightGray;
  root.Resources["line"]=light?Brushes.Gainsboro:new SolidColorBrush(Color.FromArgb(58,255,255,255));
  ((Border)root.FindName("lyricPlate")).Background=light?Paint("#F1F3F6"):Brushes.Transparent;
  if(shown>=0){shown=-2;RenderLyrics();}
  UpdateGlass();
 }
 void Save(){
  try{File.WriteAllLines(preference,new[]{docked?"edge":"floating",theme,lyricsOn?"lyrics":"metadata",scrollLyrics?"scroll":"phrases"});}
  catch(IOException){}catch(UnauthorizedAccessException){}
 }
}
