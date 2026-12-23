using Point4DProxy=System.Windows.Media.Media3D.Point4D;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Input;
using Forms=System.Windows.Forms;

sealed class GlassEffect:ShaderEffect {
 public static readonly DependencyProperty InputProperty=RegisterPixelShaderSamplerProperty("Input",typeof(GlassEffect),0);
 public static readonly DependencyProperty ShapeProperty=DependencyProperty.Register("Shape",typeof(Point4DProxy),typeof(GlassEffect),new UIPropertyMetadata(new Point4DProxy(310,48,17,17),PixelShaderConstantCallback(0)));
 public GlassEffect(){
  var shader=new PixelShader();
  using(var stream=typeof(GlassEffect).Assembly.GetManifestResourceStream("Glass.ps"))shader.SetStreamSource(stream);
  PixelShader=shader;UpdateShaderValue(InputProperty);UpdateShaderValue(ShapeProperty);
 }
}
partial class MusicBar {
 Popup options=new Popup{AllowsTransparency=true,StaysOpen=false,PopupAnimation=PopupAnimation.None};
 Border glass,glassRim;
 GlassEffect effect;
 int direction=1;
 static SolidColorBrush Paint(string hex){return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));}
 static DoubleAnimation Tween(double from,double to,int ms){
  return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?ms:0)){
   EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
 }
 static void Rise(UIElement element,double offset,int ms){
  var move=new TranslateTransform();
  element.RenderTransform=move;
  move.BeginAnimation(TranslateTransform.YProperty,Tween(offset,0,ms));
  element.BeginAnimation(OpacityProperty,Tween(0,1,ms));
 }
 static void Spring(Button button,double depth){
  var scale=new ScaleTransform();
  button.RenderTransformOrigin=new Point(.5,.5);
  button.RenderTransform=scale;
  Action<double,int> resize=(size,ms)=>{
   var anim=Tween(scale.ScaleX,size,ms);
   scale.BeginAnimation(ScaleTransform.ScaleXProperty,anim);
   scale.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
  };
  button.MouseEnter+=delegate{resize(1.045,150);};
  button.MouseLeave+=delegate{resize(1,180);};
  button.PreviewMouseLeftButtonDown+=delegate{resize(depth,85);};
  button.LostMouseCapture+=delegate{resize(button.IsMouseOver?1.045:1,190);};
  button.Click+=delegate{
   var pop=Tween(depth,button.IsMouseOver?1.045:1,270);
   pop.EasingFunction=new BackEase{Amplitude=.65,EasingMode=EasingMode.EaseOut};
   scale.BeginAnimation(ScaleTransform.ScaleXProperty,pop);
   scale.BeginAnimation(ScaleTransform.ScaleYProperty,pop);
  };
 }
 void TrackTransition(){
  if(!IsVisible)return;
  Rise(song,9*direction,280);Rise(artist,13*direction,350);
  var zoom=new ScaleTransform();
  cover.RenderTransformOrigin=new Point(.5,.5);
  cover.RenderTransform=zoom;
  zoom.BeginAnimation(ScaleTransform.ScaleXProperty,Tween(.66,1,360));
  zoom.BeginAnimation(ScaleTransform.ScaleYProperty,Tween(.66,1,360));
  cover.BeginAnimation(OpacityProperty,Tween(.1,1,280));
  direction=1;
 }
 void FitGlass(){
  if(glass==null)return;
  glassRim.CornerRadius=glass.CornerRadius=root.CornerRadius;
  glassRim.BorderThickness=new Thickness(1,Attached?0:1,1,1);
  if(effect!=null)effect.SetValue(GlassEffect.ShapeProperty,new Point4DProxy(glass.ActualWidth,glass.ActualHeight,root.CornerRadius.BottomLeft,root.CornerRadius.TopLeft));
 }
 static LinearGradientBrush Aurora(){
  var gradient=new LinearGradientBrush{StartPoint=new Point(0,.15),EndPoint=new Point(1,.85)};
  string[] palette={"#446787","#132335","#374064","#684F77","#182A45","#357A82"};
  for(int i=0;i<palette.Length;i++)gradient.GradientStops.Add(new GradientStop(Paint(palette[i]).Color,i*.2));
  return gradient;
 }
 void UpdateGlass(){
  bool enabled=theme=="Жидкое стекло";
  glassRim.Visibility=glass.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
  RefreshBackdrop();
  if(!enabled){glass.Background=null;glass.Effect=null;return;}
  root.Background=Paint("#19202B");root.Resources["paper"]=Paint("#162033");
  if(effect==null)effect=new GlassEffect();
  glass.Effect=effect;FitGlass();
 }
 void Motion(){
  glassRim=(Border)root.FindName("glassRim");
  glass=(Border)root.FindName("glass");
  BindBackdrop();
  glass.SizeChanged+=delegate{FitGlass();};
  Spring(prev,.76);Spring(next,.76);Spring(toggle,.81);
  options.Closed+=delegate{if(!root.IsMouseOver)closeDelay.Start();};
  tray.MouseUp+=delegate(object sender,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Right)OpenOptions(true);};
 }
 static TextBlock Label(string text,double size,string color){
  return new TextBlock{Text=text,Foreground=Paint(color),FontSize=size,VerticalAlignment=VerticalAlignment.Center};
 }
 static Button Choice(string text,string glyph,bool selected,Action action,Brush sample=null){
  var line=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
  if(sample!=null)line.Children.Add(new Border{Width=15,Height=15,CornerRadius=new CornerRadius(8),Background=sample,BorderBrush=Paint("#55FFFFFF"),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,7,0)});
  else if(glyph=="edge" || glyph=="float"){
   var iconFrame=new Grid{Width=17,Height=14,Margin=new Thickness(0,0,6,0)};
   iconFrame.Children.Add(new Border{Height=1,VerticalAlignment=VerticalAlignment.Top,Background=Paint("#ABB6CA")});
   iconFrame.Children.Add(new Border{Width=13,Height=8,VerticalAlignment=VerticalAlignment.Top,
    CornerRadius=glyph=="edge"?new CornerRadius(0,0,4,4):new CornerRadius(4),
    Margin=new Thickness(0,glyph=="edge"?0:4,0,0),Background=Brushes.White});
   line.Children.Add(iconFrame);
  }
  else {
   var icon=Label(glyph,13,"#EBEEF8");icon.FontFamily=new FontFamily("Segoe MDL2 Assets");
   icon.Margin=new Thickness(0,0,6,0);line.Children.Add(icon);
  }
  line.Children.Add(Label(text,12,"#FAFAFE"));
  var b=new Button{Content=line,Margin=new Thickness(3),Height=36,Cursor=Cursors.Hand,
   Background=Paint(selected?"#394460":"#292B32"),BorderBrush=Paint(selected?"#ACC6FF":"#12FFFFFF")};
  var frame=new FrameworkElementFactory(typeof(Border));
  frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(11));
  frame.SetValue(Border.BorderThicknessProperty,new Thickness(1));
  frame.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(BackgroundProperty));
  frame.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(BorderBrushProperty));
  frame.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
  b.Template=new ControlTemplate(typeof(Button)){VisualTree=frame};
  var idle=b.Background;
  b.MouseEnter+=delegate{b.Background=Paint("#464D60");};
  b.MouseLeave+=delegate{b.Background=idle;};
  Spring(b,.94);
  b.Click+=delegate{action();};
  return b;
 }
 Border PanelMenu(){
  var body=new StackPanel();
  var title=Label("Внешний вид",16,"#FFFFFF");title.FontWeight=FontWeights.SemiBold;
  title.Margin=new Thickness(6,0,0,9);body.Children.Add(title);
  var themes=new UniformGrid{Columns=2};
  foreach(string name in new[]{"Тёмная","Светлая","Графит","Жидкое стекло"}){
   Brush swatch=name=="Жидкое стекло"?(Brush)Aurora():Paint(name=="Тёмная"?"#090909":name=="Светлая"?"#FFFFFF":"#505967");
   themes.Children.Add(Choice(name,"",theme==name,delegate{
    theme=name;ApplyTheme();Save();FinishMenu();
   },swatch));
  }
  body.Children.Add(themes);
  var lyrics=Choice("Текст   ·   "+lyricState,"\uE8D2",lyricsOn,ToggleLyrics);
  lyrics.ToolTip="Better Lyrics и LRCLIB · трек, исполнитель, альбом и длительность";
  body.Children.Add(lyrics);
  if(lyricsOn){
   var displays=new UniformGrid{Columns=2};
   displays.Children.Add(Choice("Фразы","\uE8C4",!scrollLyrics,delegate{SelectDisplay(false);}));
   displays.Children.Add(Choice("Прокрутка","\uE72A",scrollLyrics,delegate{SelectDisplay(true);}));
   body.Children.Add(displays);
   var timing=new UniformGrid{Columns=2};
   Action update=delegate{lyrics.Content=Label("Текст  ·  "+lyricState+"  "+(-offsetSeconds).ToString("+0.0;-0.0;0.0")+" с",12,"#FFFFFF");
    ((TextBlock)lyrics.Content).HorizontalAlignment=HorizontalAlignment.Center;};
   if(offsetSeconds!=0)update();
   timing.Children.Add(Choice("Раньше 0,2 с","\uE76B",false,delegate{AdjustTiming(.2);update();}));
   timing.Children.Add(Choice("Позже 0,2 с","\uE76C",false,delegate{AdjustTiming(-.2);update();}));
   body.Children.Add(timing);
  }
  var place=Label("Расположение",12,"#ADB4C4");place.Margin=new Thickness(6,11,0,4);body.Children.Add(place);
  var positions=new UniformGrid{Columns=2};
  positions.Children.Add(Choice("У верхнего края","edge",docked,delegate{SetMode(true);Save();FinishMenu();}));
  positions.Children.Add(Choice("С отступом","float",!docked,delegate{SetMode(false);Save();FinishMenu();}));
  body.Children.Add(positions);
  if(InGame)body.Children.Add(Choice(Dota?"Вернуть под таймер":"Заново подобрать место","\uE72C",false,delegate{ResetPlacement();FinishMenu();}));
  body.Children.Add(new Border{Height=1,Background=Paint("#23FFFFFF"),Margin=new Thickness(5,11,5,10)});
  var actions=new UniformGrid{Columns=2};
  actions.Children.Add(Choice(hidden?"Показать":"Скрыть","\uE7B3",false,delegate{ToggleHidden();options.IsOpen=false;}));
  actions.Children.Add(Choice("Выход","\uE711",false,delegate{Application.Current.Shutdown();}));
  body.Children.Add(actions);
  var panel=new Border{Child=body,Width=312,Padding=new Thickness(11,14,11,11),CornerRadius=new CornerRadius(20),
   Background=Paint("#191A20"),BorderBrush=Paint("#40434E"),BorderThickness=new Thickness(1),Margin=new Thickness(9),
   Effect=new DropShadowEffect{BlurRadius=12,ShadowDepth=3,Opacity=.38}};
  TextOptions.SetTextRenderingMode(panel,TextRenderingMode.Grayscale);
  return new Border{Child=panel};
 }
 void FinishMenu(){
  var fade=Tween(1,0,135);
  var child=options.Child;
  fade.Completed+=delegate{if(options.Child==child)options.IsOpen=false;};
  child.BeginAnimation(OpacityProperty,fade);
  child.IsHitTestVisible=false;
 }
 void ToggleHidden(){hidden=!hidden;if(hidden)Hide();else Tick();}
 void OpenOptions(bool fromTray){
  if(options.IsOpen){options.IsOpen=false;return;}
  var panel=PanelMenu();
  options.PlacementTarget=fromTray?null:root;
  options.Placement=fromTray?PlacementMode.MousePoint:PlacementMode.Bottom;
  options.HorizontalOffset=fromTray?0:-10;
  options.VerticalOffset=fromTray?0:-5;
  options.Child=panel;
  options.IsOpen=true;
  Rise(panel.Child,fromTray?9:-9,210);
  panel.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape)FinishMenu();};
  panel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
 }
}
