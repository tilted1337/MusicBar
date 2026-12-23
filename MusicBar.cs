using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Status = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

partial class MusicBar : Window {
 const string Layout = @"
<Border xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' Background='#0C0C0C' Padding='7,6,8,6' TextOptions.TextFormattingMode='Ideal' TextOptions.TextRenderingMode='Grayscale' TextElement.FontFamily='Segoe UI'>
 <Border.Effect><DropShadowEffect BlurRadius='9' ShadowDepth='2' Opacity='.35'/></Border.Effect>
 <Grid>
 <Border Name='glass' Margin='-7,-6,-8,-6' IsHitTestVisible='False' Visibility='Collapsed'/>
 <Border Name='glassRim' Margin='-7,-6,-8,-6' IsHitTestVisible='False' Visibility='Collapsed' BorderThickness='1'>
  <Border.BorderBrush>
   <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
    <GradientStop Color='#80FFFFFF' Offset='0'/>
    <GradientStop Color='#44FFFFFF' Offset='.58'/>
    <GradientStop Color='#61FFFFFF' Offset='1'/>
   </LinearGradientBrush>
  </Border.BorderBrush>
 </Border>
 <Grid ClipToBounds='True'>
 <Grid Height='36' VerticalAlignment='Top'>
  <Grid.ColumnDefinitions><ColumnDefinition Width='36'/><ColumnDefinition/><ColumnDefinition Width='Auto'/></Grid.ColumnDefinitions>
  <Border Background='#282828' CornerRadius='11'>
   <Path Stroke='White' StrokeThickness='2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' HorizontalAlignment='Center' VerticalAlignment='Center' Data='M1,7 V11 M5,4 V14 M9,1 V17 M13,5 V13 M17,7 V11'/>
  </Border>
  <Border Name='cover' CornerRadius='11'/>
  <Grid Grid.Column='1' Margin='9,0,9,0'>
   <TextBlock Name='song' Foreground='{DynamicResource ink}' FontSize='14' FontWeight='SemiBold' TextTrimming='CharacterEllipsis'/>
   <TextBlock Name='artist' Foreground='{DynamicResource secondary}' Margin='0,17,0,0' FontSize='12' TextTrimming='CharacterEllipsis'/>
   <Border Name='lyricPlate' Margin='0,1,0,4' CornerRadius='8' Visibility='{Binding Visibility, ElementName=verse, FallbackValue=Collapsed}'/>
   <Canvas Name='verse' Visibility='Collapsed' ClipToBounds='True' Background='Transparent' Margin='0,0,0,3'>
    <TextBlock Name='oldLine' Canvas.Top='5' Canvas.Left='0' Foreground='{DynamicResource ink}' FontWeight='SemiBold'/>
    <TextBlock Name='currentLine' Canvas.Top='5' Canvas.Left='0' Foreground='{DynamicResource ink}' FontWeight='SemiBold'/>
   </Canvas>
   <Border Name='rail' VerticalAlignment='Bottom' Height='2' Background='{DynamicResource line}' CornerRadius='1'>
    <Border Name='progress' Background='{DynamicResource ink}' HorizontalAlignment='Left' CornerRadius='1'/>
   </Border>
  </Grid>
  <StackPanel Grid.Column='2' Orientation='Horizontal'>
   <StackPanel.Resources>
    <Style TargetType='Button'>
     <Setter Property='Cursor' Value='Hand'/>
     <Setter Property='Background' Value='Transparent'/><Setter Property='Width' Value='27'/><Setter Property='Height' Value='28'/>
     <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border Name='disc' CornerRadius='16' Background='{TemplateBinding Background}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border>
      <ControlTemplate.Triggers>
       <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='disc' Property='Background' Value='{DynamicResource line}'/></Trigger>
       <Trigger Property='IsPressed' Value='True'><Setter TargetName='disc' Property='Opacity' Value='.65'/></Trigger>
       <Trigger Property='IsEnabled' Value='False'><Setter TargetName='disc' Property='Opacity' Value='.32'/></Trigger>
      </ControlTemplate.Triggers>
     </ControlTemplate></Setter.Value></Setter>
    </Style>
   </StackPanel.Resources>
   <Button Name='prev' ToolTip='Предыдущий трек'>
    <Path Fill='{DynamicResource ink}' Data='M0,1 A1,1 0 0 1 2,1 V11 A1,1 0 0 1 0,11 Z M3,5 Q2,6 3,7 L11,12 Q13,13 13,11 V1 Q13,-1 11,0 Z'/>
   </Button>
   <Button Name='toggle' Width='32' Height='32' Margin='1,0'>
    <Grid Width='29' Height='29'>
     <Ellipse Fill='{DynamicResource ink}'/>
     <Path Name='pause' Fill='{DynamicResource paper}' Data='M9.5,10 A1.75,1.75 0 0 1 13,10 V19 A1.75,1.75 0 0 1 9.5,19 Z M16,10 A1.75,1.75 0 0 1 19.5,10 V19 A1.75,1.75 0 0 1 16,19 Z'/>
     <Path Name='play' Fill='{DynamicResource paper}' Visibility='Collapsed' Data='M10,9.5 Q10,7 12.2,8.3 L21,13.2 Q23,14.5 21,15.8 L12.2,20.7 Q10,22 10,19.5 Z'/>
    </Grid>
   </Button>
   <Button Name='next' ToolTip='Следующий трек'>
    <Path Fill='{DynamicResource ink}' Data='M11,1 A1,1 0 0 1 13,1 V11 A1,1 0 0 1 11,11 Z M10,5 Q11,6 10,7 L2,12 Q0,13 0,11 V1 Q0,-1 2,0 Z'/>
   </Button>
  </StackPanel>
 </Grid>
 <StackPanel Margin='5,38,5,0' Height='48' VerticalAlignment='Top' TextElement.FontSize='11' TextElement.Foreground='{DynamicResource secondary}'>
  <Grid Height='24'>
   <TextBlock Name='elapsed' VerticalAlignment='Center'/>
   <Grid Name='seek' Background='Transparent' Margin='45,0'>
    <Border Height='4' CornerRadius='2' Background='{DynamicResource line}'/>
    <Border Name='played' Height='4' Width='0' CornerRadius='2' HorizontalAlignment='Left' Background='{DynamicResource ink}'>
     <Ellipse Width='9' Height='9' HorizontalAlignment='Right' Margin='-5,-3,-5,-3' Fill='{DynamicResource ink}'/>
    </Border>
   </Grid>
   <TextBlock Name='total' HorizontalAlignment='Right' VerticalAlignment='Center'/>
  </Grid>
  <Grid Height='24'>
   <TextBlock Text='Звук Windows' VerticalAlignment='Center'/>
   <Grid Name='volume' Cursor='Hand' Background='Transparent' Margin='85,0,45,0'>
    <Border Height='4' CornerRadius='2' Background='{DynamicResource line}'/>
    <Border Name='level' Height='4' Width='0' CornerRadius='2' HorizontalAlignment='Left' Background='{DynamicResource ink}'>
     <Ellipse Width='9' Height='9' HorizontalAlignment='Right' Margin='-5,-3,-5,-3' Fill='{DynamicResource ink}'/>
    </Border>
   </Grid>
   <TextBlock Name='percent' HorizontalAlignment='Right' VerticalAlignment='Center'/>
  </Grid>
 </StackPanel>
 </Grid>
 </Grid>
</Border>";
 Border root;
 UIElement play,pause;
 bool docked=true;
 readonly string preference=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MusicBar.mode");
 void PositionBar(){
  double w=SystemParameters.PrimaryScreenWidth,h=SystemParameters.PrimaryScreenHeight;
  double x=InGame?(arena.X+relative.X)/dpi:Math.Round((w-Width)/2);
  double y=InGame?(arena.Y+relative.Y)/dpi:(docked?0:SystemParameters.WorkArea.Top);
  Left=Math.Max(0,Math.Min(w-Width,x));
  Top=Math.Max(0,Math.Min(h-114,y));
  var corners=Attached?new CornerRadius(0,0,18,18):new CornerRadius(17);
  if(root.CornerRadius!=corners){root.CornerRadius=corners;FitGlass();}
 }
 void SetMode(bool edge){
  docked=edge;
  if(Dota && !RestorePosition())PlaceUnderTimer();

  root.Margin=new Thickness(8,edge?0:8,8,8);
  BeginAnimation(HeightProperty,null);
  Height=(edge?56:64)+(expanded?50:0);
  PositionBar();
  FitGlass();if(IsVisible)AnimateIn();
 }
 void AnimateIn(){
  if(Dota || !SystemParameters.ClientAreaAnimation)return;
  var motion=new System.Windows.Media.Animation.DoubleAnimation(docked?-48:-8,0,TimeSpan.FromMilliseconds(240)){
   EasingFunction=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut}
  };
  root.RenderTransform=new TranslateTransform();
  root.RenderTransform.BeginAnimation(TranslateTransform.YProperty,motion);
 }
 Border cover,rail,progress;
 TextBlock song,artist;
 Button prev,next,toggle;
 Forms.NotifyIcon tray;
 DispatcherTimer timer = new DispatcherTimer();
 Manager manager;
 Session active;
 DateTime refresh,nextArt;
 int artAttempts;
 bool loadingArt;
 int trackVersion;
 bool busy,hidden;
 string key;
 int failures;

 static T Result<T>(IAsyncOperation<T> operation) {
  for(int i=0;operation.Status==AsyncStatus.Started;i++){
   if(i>=200){operation.Cancel();throw new TimeoutException();}
   Thread.Sleep(15);
  }
  return operation.GetResults();
 }
 static BitmapImage Art(IRandomAccessStreamReference reference){
  if(reference==null)return null;
  try {
   using(var stream=Result(reference.OpenReadAsync())){
    if(stream.Size==0 || stream.Size>10000000)return null;
    using(var reader=new DataReader(stream)){
     var load=reader.LoadAsync((uint)stream.Size);
     for(int i=0;load.Status==AsyncStatus.Started;i++){
      if(i>=200){load.Cancel();return null;}
      Thread.Sleep(15);
     }
     byte[] bytes=new byte[load.GetResults()];
     reader.ReadBytes(bytes);
     var img=new BitmapImage();
     img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;
     img.DecodePixelWidth=110;img.StreamSource=new MemoryStream(bytes);
     img.EndInit();img.Freeze();return img;
    }
   }
  }catch{return null;}
 }
 MusicBar(){
  WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
  ResizeMode=ResizeMode.NoResize;Topmost=true;ShowActivated=false;ShowInTaskbar=false;
  Width=326;UseLayoutRounding=true;Title="Music Bar";
  root=(Border)XamlReader.Parse(Layout);Content=root;
  play=(UIElement)root.FindName("play");pause=(UIElement)root.FindName("pause");
  try{if(File.Exists(preference)){
   var lines=File.ReadAllLines(preference);
   if(lines.Length>0)docked=lines[0]!="floating";
   if(lines.Length>1)theme=lines[1];
   lyricsOn=lines.Length>2 && lines[2]=="lyrics";
   scrollLyrics=lines.Length>3 && lines[3]=="scroll";
  }}catch(IOException){}
  SetMode(docked);
  cover=(Border)root.FindName("cover");rail=(Border)root.FindName("rail");progress=(Border)root.FindName("progress");
  song=(TextBlock)root.FindName("song");artist=(TextBlock)root.FindName("artist");
  prev=(Button)root.FindName("prev");toggle=(Button)root.FindName("toggle");next=(Button)root.FindName("next");
  prev.Click+=delegate{ControlTrack(-1);};next.Click+=delegate{ControlTrack(1);};toggle.Click+=delegate{ControlTrack(0);};
  tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath),Text="Music Bar"};
  InitLyrics();Motion();Setup();SetupGames();ApplyTheme();
  tray.DoubleClick+=delegate{ToggleHidden();};tray.Visible=true;
  Application.Current.Exit+=delegate{tray.Dispose();};
  timer.Interval=TimeSpan.FromMilliseconds(350);timer.Tick+=delegate{Tick();};timer.Start();
 }
 async void ControlTrack(int direction){
  var s=active;if(s==null)return;
  if(direction!=0)this.direction=direction;
  try{await System.Threading.Tasks.Task.Run(()=>Result(direction<0?s.TrySkipPreviousAsync():direction>0?s.TrySkipNextAsync():s.TryTogglePlayPauseAsync()));}catch{}
  refresh=DateTime.MinValue;Tick();
 }
 static bool HasState(Session s,Status state){
  try{return s!=null && s.GetPlaybackInfo().PlaybackStatus==state;}catch{return false;}
 }
 async void LoadCover(GlobalSystemMediaTransportControlsSessionMediaProperties meta,int version){
  loadingArt=true;
  BitmapImage image=null;
  try{
   image=await System.Threading.Tasks.Task.Run(()=>Art(meta.Thumbnail));
  }catch(Exception){}
  finally{loadingArt=false;}
  if(version!=trackVersion)return;
  artAttempts++;
  if(image!=null){
   cover.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};
   if(artAttempts==1)cover.BeginAnimation(OpacityProperty,Tween(0,1,230));
  }
  // Some players publish the previous thumbnail briefly after a track change.
  nextArt=cover.Background!=null && artAttempts>=2?DateTime.MaxValue:
   DateTime.UtcNow.AddSeconds(artAttempts<=3?1:artAttempts<=6?4:15);
 }
 async void Tick(){
  if(busy||hidden)return;
  busy=true;
  try{
   if(manager==null)manager=await System.Threading.Tasks.Task.Run(()=>Result(Manager.RequestAsync()));
   var s=manager.GetCurrentSession();
   if(!HasState(s,Status.Playing)){
    var current=s;
    s=null;
    Session paused=null;
    foreach(var item in manager.GetSessions()){
     if(HasState(item,Status.Playing)){s=item;break;}
     if(active!=null && HasState(item,Status.Paused) &&
        (item==active || item.SourceAppUserModelId==active.SourceAppUserModelId))paused=item;
    }
    if(s==null)s=paused;
    if(s==null && HasState(current,Status.Paused))s=current;
   }
   if(s==null){Hide();active=null;trackVersion++;return;}
   bool playing=HasState(s,Status.Playing);
   var info=s.GetPlaybackInfo();
   if(active!=s || DateTime.UtcNow>=refresh){
    var meta=await System.Threading.Tasks.Task.Run(()=>Result(s.TryGetMediaPropertiesAsync()));
    refresh=DateTime.UtcNow.AddSeconds(1);
    var id=s.SourceAppUserModelId+"|"+meta.Title+"|"+meta.Artist+"|"+meta.AlbumTitle;
    if(id!=key || active==null){
     if(seek.IsMouseCaptured)seek.ReleaseMouseCapture();
     ResetLyrics();trackVersion++;artAttempts=0;nextArt=DateTime.MinValue;
     cover.Background=null;
     song.Text=String.IsNullOrWhiteSpace(meta.Title)?"Сейчас играет":meta.Title;
     artist.Text=String.IsNullOrWhiteSpace(meta.Artist)?(String.IsNullOrWhiteSpace(meta.AlbumArtist)?"Music Bar":meta.AlbumArtist):meta.Artist;
     lyricAlbum=meta.AlbumTitle;song.ToolTip=song.Text;artist.ToolTip=artist.Text;key=id;TrackTransition();
    }
    if(!loadingArt && DateTime.UtcNow>=nextArt)LoadCover(meta,trackVersion);
   }
   active=s;
   if((play.Visibility==Visibility.Visible)==playing)Rise(playing?pause:play,3,155);
   play.Visibility=playing?Visibility.Collapsed:Visibility.Visible;
   pause.Visibility=playing?Visibility.Visible:Visibility.Collapsed;
   toggle.ToolTip=playing?"Пауза":"Продолжить";
   prev.IsEnabled=info.Controls.IsPreviousEnabled;next.IsEnabled=info.Controls.IsNextEnabled;
   toggle.IsEnabled=info.Controls.IsPlayPauseToggleEnabled;
   var t=s.GetTimelineProperties();
   start=t.StartTime.TotalSeconds;
   duration=(t.EndTime-t.StartTime).TotalSeconds;
   canSeek=duration>0 && info.Controls.IsPlaybackPositionEnabled;
   minSeek=Math.Max(start,t.MinSeekTime.TotalSeconds);
   maxSeek=t.MaxSeekTime>t.MinSeekTime?Math.Min(t.EndTime.TotalSeconds,t.MaxSeekTime.TotalSeconds):t.EndTime.TotalSeconds;
   canSeek=canSeek && maxSeek>minSeek;
   position=(t.Position-t.StartTime).TotalSeconds;
   double speed=playing?(info.PlaybackRate??1):0;
   if(playing && speed<=0)speed=1;
   double age=Math.Max(0,(DateTimeOffset.UtcNow-t.LastUpdatedTime).TotalSeconds);
   position=TimelinePosition(position,age,speed);
   rail.Visibility=!expanded && duration>0?Visibility.Visible:Visibility.Hidden;
   PositionBar();
   if(!hidden&&!IsVisible){Show();UpdateLayout();AnimateIn();}
   SyncLyrics(speed);
   if(!seek.IsMouseCaptured && !seeking)DrawTrack(position);
   if(expanded && !volume.IsMouseCaptured)DrawVolume(null);
   failures=0;tray.Text="Music Bar";
  }catch(Exception e){
   manager=null;
   if(++failures>=3){Hide();tray.Text="Music Bar • "+e.GetType().Name;}
  }finally{busy=false;}
 }
 [STAThread] static void Main(string[] args){
  bool first;
  using(var mutex=new Mutex(true,"Local\\MusicBar.Windows.SingleInstance",out first)){
   if(!first)return;
   var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
   var bar=new MusicBar();
   app.Startup+=delegate{bar.Tick();};
   app.Run();
  }
 }
}
