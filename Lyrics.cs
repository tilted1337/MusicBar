using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Documents;

partial class MusicBar {
 [DataContract] sealed class Record {
  [DataMember(Name="syncedLyrics")] public string Text {get;set;}
  [DataMember(Name="duration")] public double? Duration {get;set;}
 }
 sealed class Cue {
  public double Time;
  public double[] Marks,Stops;
  public string[] Tokens;
  public double End;
  public string Text {get;set;}
 }
 static readonly Regex stamp=new Regex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]");
 static readonly Regex wordStamp=new Regex(@"<(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?>");
 static double StampTime(Match m,int ms){
  return int.Parse(m.Groups[1].Value)*60+int.Parse(m.Groups[2].Value)
   +double.Parse("0."+m.Groups[3].Value,CultureInfo.InvariantCulture)-ms/1000.0;
 }
 static Cue MakeCue(string source,double time,int ms){
  var marks=new List<double>();
  var words=new List<string>();
  double pending=-1;
  foreach(Match token in Regex.Matches(source,@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>|[^\s<]+")){
   var tag=wordStamp.Match(token.Value);
   if(tag.Success){pending=StampTime(tag,ms);continue;}
   marks.Add(pending);words.Add(token.Value);pending=-1;
  }
  return new Cue{Time=time,Text=string.Join(" ",words),Marks=marks.ToArray(),End=pending};
 }
 static Cue[] ParseLrc(string source){
  var map=new SortedDictionary<double,Cue>();
  if(String.IsNullOrWhiteSpace(source))return new Cue[0];
  var offset=Regex.Match(source,@"\[offset:([+-]?\d+)\]",RegexOptions.IgnoreCase);
  int ms;int.TryParse(offset.Groups[1].Value,out ms);
  foreach(string line in source.Split('\n')){
   var tags=stamp.Matches(line);
   if(tags.Count==0)continue;
   string words=stamp.Replace(line,"").Trim();
   foreach(Match m in tags){
    double t=StampTime(m,ms);
    if(!map.ContainsKey(t) || words.Length>0)map[t]=MakeCue(words,t,ms);
   }
  }
  var list=new List<Cue>(map.Values);
  return list.Exists(c=>c.Text.Length>0)?list.ToArray():new Cue[0];
 }
 static HttpClient NewClient(){
  ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
  var client=new HttpClient{Timeout=TimeSpan.FromSeconds(8),MaxResponseContentBufferSize=1024*1024};
  client.DefaultRequestHeaders.UserAgent.ParseAdd("MusicBar/1.2 (+https://github.com/tilted1337/MusicBar)");
  return client;
 }
 static readonly HttpClient lyricsClient=NewClient();
 static async Task<Cue[]> FetchLyrics(string title,string singer,int seconds,CancellationToken cancel){
  var url="https://lrclib.net/api/get?track_name="+Uri.EscapeDataString(title)
     +"&artist_name="+Uri.EscapeDataString(singer)+"&duration="+seconds;
  using(var response=await lyricsClient.GetAsync(url,cancel).ConfigureAwait(false)){
   if(response.StatusCode==HttpStatusCode.NotFound)return new Cue[0];
   response.EnsureSuccessStatusCode();
   using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false)){
    var record=(Record)new DataContractJsonSerializer(typeof(Record)).ReadObject(stream);
    if(record==null || (record.Duration.HasValue && Math.Abs(record.Duration.Value-seconds)>3))return new Cue[0];
    return ParseLrc(record.Text);
   }
  }
 }
 readonly Dictionary<string,Cue[]> lyricCache=new Dictionary<string,Cue[]>();
 bool rendering;
 double anchor,correction,offsetSeconds;
 double previousSample=double.NaN;
 double TimelinePosition(double raw,double age,double speed){
  // Some sessions resend an unchanged position with a fresh timestamp.
  bool duplicate=raw==previousSample && speed>0 && lyricRate==speed && lyricClock.IsRunning;
  previousSample=raw;
  if(duplicate && lyricsOn)return LyricNow();
  return raw+(age<86400?age*speed:0);
 }
 string lyricAlbum;
 double[] starts;
 SolidColorBrush[] colours;
 readonly TranslateTransform pan=new TranslateTransform();
 int highlighted=-1;
 double lineEnd;
 Color muted {get{return theme=="Светлая"?Color.FromRgb(101,107,119):Color.FromRgb(164,166,174);}}
 Color accent {get{return theme=="Светлая"?Color.FromRgb(8,16,30):Colors.White;}}
 void Frames(bool enabled){
  if(rendering==enabled)return;
  rendering=enabled;
  if(enabled)CompositionTarget.Rendering+=LyricFrame;
  else CompositionTarget.Rendering-=LyricFrame;
 }
 void LyricFrame(object sender,EventArgs args){RenderLyrics();}
 readonly Stopwatch lyricClock=new Stopwatch();
 CancellationTokenSource lookup;
 Canvas verse;
 TextBlock currentLine,oldLine;
 Cue[] cues;
 bool lyricsOn,scrollLyrics;
 Cue[] sourceLyrics;
 double[] scrollPoints,scrollTimes,scrollSlopes;
 int shown=-1;
 double lyricRate;
 string lyricState="Выкл";
 DateTime retryAt;
 void InitLyrics(){
  verse=(Canvas)root.FindName("verse");
  currentLine=(TextBlock)root.FindName("currentLine");
  oldLine=(TextBlock)root.FindName("oldLine");
  verse.UseLayoutRounding=false;
  currentLine.RenderTransform=pan;
  verse.OpacityMask=null;
  oldLine.Foreground=new SolidColorBrush(muted);
  foreach(var block in new[]{currentLine,oldLine}){
   TextOptions.SetTextHintingMode(block,TextHintingMode.Animated);
   block.CacheMode=new BitmapCache{RenderAtScale=2};
  }
  IsVisibleChanged+=delegate{if(!IsVisible)ResetLyrics();};
  if(lyricsOn)lyricState="Вкл";
 }
 void ClearVerse(){
  shown=-1;verse.Visibility=Visibility.Collapsed;
  song.Visibility=artist.Visibility=Visibility.Visible;
  currentLine.Text=oldLine.Text="";
 }
 void ResetLyrics(){
  if(lookup!=null){lookup.Cancel();lookup=null;}
  Frames(false);previousSample=double.NaN;lyricClock.Reset();offsetSeconds=0;sourceLyrics=null;cues=null;retryAt=DateTime.MinValue;
  lyricState=lyricsOn?"Вкл":"Выкл";ClearVerse();
 }
 void AdjustTiming(double delta){
  offsetSeconds=Math.Round(Math.Max(-5,Math.Min(5,offsetSeconds+delta)),2);
  RenderLyrics();
 }
 void ToggleLyrics(){
  lyricsOn=!lyricsOn;ResetLyrics();Save();Tick();FinishMenu();
 }
 async void LookupLyrics(){
  if(lookup!=null || DateTime.UtcNow<retryAt || duration<1 || duration>3600)return;
  string title=song.Text.Trim(),singer=artist.Text.Trim();
  if(singer=="Music Bar"){
   var parts=Regex.Split(title,@"\s+[-–—]\s+");
   if(parts.Length!=2){lyricState="Нет исполнителя";return;}
   singer=parts[0];title=parts[1];
  }
  if(title.Length>240 || singer.Length>240 || title=="Сейчас играет")return;
  int seconds=(int)Math.Round(duration);
  string id=singer+"\n"+title+"\n"+lyricAlbum+"\n"+seconds;
  var request=lookup=new CancellationTokenSource();
  lyricState="Поиск…";
  try{
   Cue[] result;
   if(!lyricCache.TryGetValue(id,out result)){
    result=await SearchLyrics(title,singer,lyricAlbum,seconds,request.Token);
    if(request!=lookup)return;
    if(lyricCache.Count>=40)lyricCache.Clear();
    lyricCache[id]=result;
   }
   sourceLyrics=result;
   cues=Paginate(result,seconds);
   lyricState=cues.Length==0?"Нет синхронизации":Array.Exists(result,c=>c.Stops!=null)?"По словам":"По строкам";
  }catch(Exception){
   if(request==lookup){lyricState="Ошибка поиска";retryAt=DateTime.UtcNow.AddSeconds(45);}
  }finally{
   if(request==lookup)lookup=null;
   request.Dispose();
  }
  if(cues!=null && cues.Length>0 && IsVisible){Frames(lyricRate>0);RenderLyrics();}
 }
 double LyricNow(){
  double elapsed=lyricClock.Elapsed.TotalSeconds;
  return anchor+elapsed*lyricRate+correction*(1-Math.Exp(-elapsed*3));
 }
 void SyncLyrics(double rate){
  if(!lyricsOn || !IsVisible || hidden)return;
  double predicted=LyricNow();
  double delta=position-predicted;
  bool jump=!lyricClock.IsRunning || Math.Abs(delta)>.75 || rate!=lyricRate || rate==0;
  anchor=jump?position:predicted;
  correction=jump || rate==0 || Math.Abs(delta)<.03?0:Math.Max(-.035,Math.Min(.035,delta));
  lyricRate=rate;lyricClock.Restart();
  if(cues==null)LookupLyrics();
  else if(cues.Length>0){Frames(rate>0);RenderLyrics();}
 }
 static double Weight(string word){
  int vowels=Regex.Matches(word,@"[аеёиоуыэюяaeiouy]+",RegexOptions.IgnoreCase).Count;
  return .52+.5*Math.Max(1,vowels)+.045*word.Length+(".,!?;:—".Contains(word.Substring(word.Length-1))?.48:0);
 }
 static double[] WordTimes(Cue cue,string[] words,double end){
  // Interpolate only the gaps between explicit Enhanced LRC timestamps.
  int n=words.Length;
  var times=new double[n+1];
  times[0]=cue.Time;times[n]=end;
  int i=0;
  while(i<n){
   if(cue.Marks[i]>=times[i] && cue.Marks[i]<end)times[i]=cue.Marks[i];
   int j=i+1;
   while(j<n && (cue.Marks[j]<=times[i] || cue.Marks[j]>=end))j++;
   if(j<n)times[j]=cue.Marks[j];
   double sum=0;
   for(int k=i;k<j;k++)sum+=Weight(words[k]);
   double unit=(times[j]-times[i])/sum;
   for(int k=i+1;k<j;k++)times[k]=times[k-1]+unit*Weight(words[k-1]);
   i=j;
  }
  return times;
 }
 double VerseWidth(){return Math.Max(40,(rail.ActualWidth>0?rail.ActualWidth:153)-14);}
 double MeasurePhrase(string text){
  var face=new Typeface(currentLine.FontFamily,currentLine.FontStyle,currentLine.FontWeight,currentLine.FontStretch);
  return new FormattedText(text,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,face,14,Brushes.White,
   VisualTreeHelper.GetDpi(currentLine).PixelsPerDip).WidthIncludingTrailingWhitespace;
 }
 static double TypicalBeat(Cue[] source){
  // Infer the typical seconds per vocal unit from neighbouring line starts.
  var samples=new List<double>();
  for(int n=0;n+1<source.Length;n++){
   double span=source[n+1].Time-source[n].Time;
   if(span<.7 || span>10 || source[n].Marks.Length<3)continue;
   double units=0;
   foreach(string w in source[n].Text.Split(' '))units+=Weight(w);
   samples.Add(span/units);
  }
  if(samples.Count<3)return .32;
  samples.Sort();
  return Math.Max(.095,Math.Min(.65,samples[samples.Count/2]));
 }
 Cue[] Paginate(Cue[] source,int seconds){
  var pages=new List<Cue>();
  double beat=TypicalBeat(source);
  double width=VerseWidth();
  for(int n=0;n<source.Length;n++){
   var cue=source[n];
   if(String.IsNullOrWhiteSpace(cue.Text))continue;
   var words=cue.Tokens??cue.Text.Split(' ');
   double end=n+1<source.Length?source[n+1].Time:seconds;
   if(cue.End>cue.Time)end=Math.Min(end,cue.End);
   else if(!Array.Exists(cue.Marks,t=>t>=0)){
    double units=0;foreach(var w in words)units+=Weight(w);
    // Don't stretch a short line across a musical break.
    double expected=Math.Max(.9,units*beat);
    if(end-cue.Time>expected*1.35+.55)end=cue.Time+expected+.18;
   }
   if(end<=cue.Time)continue;
   var times=WordTimes(cue,words,end);
   double[] sizes=Array.ConvertAll(words,w=>MeasurePhrase(w+" "));
   int i=0;
   while(i<words.Length && times[i]<end){
    int j=i+1;double used=sizes[i];
    while(j<words.Length && times[j]<end && (scrollLyrics || used+sizes[j]<=width+3)){
     if(cue.Stops!=null && times[j]-cue.Stops[j-1]>.62)break;
     used+=sizes[j++];
    }
    if(!scrollLyrics && j==words.Length-1 && j-i>=3 && sizes[j]+sizes[j-1]<=width && (cue.Stops==null || times[j]-cue.Stops[j-1]<.62))j--;
    var page=new Cue{Time=times[i],End=Math.Min(times[j],end),Tokens=new string[j-i],Marks=new double[j-i]};
    Array.Copy(words,i,page.Tokens,0,j-i);Array.Copy(times,i,page.Marks,0,j-i);
    page.Text=String.Join(" ",page.Tokens);
    if(cue.Stops!=null){
     page.Stops=new double[j-i];Array.Copy(cue.Stops,i,page.Stops,0,j-i);
     page.End=Math.Min(page.End,cue.Stops[j-1]);
    }
    if(page.End>page.Time)pages.Add(page);
    i=j;
   }
  }
  return pages.ToArray();
 }
 static DoubleAnimation Glide(double from,double to,int duration){
  return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?duration:0)){
   EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
 }
 void SelectDisplay(bool scroll){
  if(scrollLyrics!=scroll){
   scrollLyrics=scroll;
   if(sourceLyrics!=null){
    cues=Paginate(sourceLyrics,(int)Math.Round(duration));
    shown=-2;RenderLyrics();
   }
   Save();
  }
  FinishMenu();
 }
 // Keep both ends visible briefly. Constrain the path at each word boundary,
 // then use monotone cubics so a change of speed never reverses the line.
 void PrepareScroll(Cue cue,double width,double length){
  scrollPoints=null;
  verse.OpacityMask=null;
  if(!scrollLyrics || length<=width)return;
  verse.OpacityMask=new LinearGradientBrush(new GradientStopCollection{
   new GradientStop(Colors.Transparent,0),new GradientStop(Colors.Black,.04),
   new GradientStop(Colors.Black,.96),new GradientStop(Colors.Transparent,1)},0);
  int count=cue.Tokens.Length;
  double travel=length-width;
  double hold=Math.Min(.32,(cue.End-cue.Time)*.13);
  double begin=cue.Time+hold,finish=cue.End-hold;
  var times=new List<double>{begin};
  var offsets=new List<double>{0};
  var widths=Array.ConvertAll(cue.Tokens,w=>MeasurePhrase(w+" "));
  double total=-MeasurePhrase(" ");
  foreach(double size in widths)total+=size;
  double left=0;
  for(int i=1;i<count;i++){
   double time=cue.Marks[i];
   double previous=left;
   left+=widths[i-1];
   if(time<=times[times.Count-1]+.015 || time>=finish-.015)continue;
   double limit=(left+widths[i])*length/total-width;
   double max=previous*length/total;
   double target=travel*(time-begin)/(finish-begin);
   double x=limit<=max?Math.Max(limit,Math.Min(max,target)):left*length/total-width*.5;
   times.Add(time);offsets.Add(Math.Max(offsets[offsets.Count-1],Math.Min(travel,x)));
  }
  times.Add(finish);offsets.Add(travel);
  scrollPoints=offsets.ToArray();scrollTimes=times.ToArray();scrollSlopes=new double[times.Count];
  for(int i=1;i<times.Count-1;i++){
   double a=(offsets[i]-offsets[i-1])/(times[i]-times[i-1]);
   double b=(offsets[i+1]-offsets[i])/(times[i+1]-times[i]);
   if(a>0 && b>0)scrollSlopes[i]=2*a*b/(a+b);
  }
 }
 double ScrollAt(double time){
  int last=scrollTimes.Length-1;
  if(time<=scrollTimes[0])return 0;
  if(time>=scrollTimes[last])return scrollPoints[last];
  int i=Array.BinarySearch(scrollTimes,time);
  if(i>=0)return scrollPoints[i];
  i=~i-1;
  double span=scrollTimes[i+1]-scrollTimes[i],t=(time-scrollTimes[i])/span;
  return scrollPoints[i]+(scrollPoints[i+1]-scrollPoints[i])*t*t*(3-2*t)
    +span*t*(1-t)*((1-t)*scrollSlopes[i]-t*scrollSlopes[i+1]);
 }
 void ShowVerse(int index,double end){
  var cue=cues[index];
  var words=cue.Tokens;
  int ms=(int)Math.Max(70,Math.Min(270,(end-cue.Time)*420));
  oldLine.Text=shown<0?"":currentLine.Text;
  oldLine.FontSize=currentLine.FontSize;
  oldLine.Foreground=new SolidColorBrush(muted);
  Canvas.SetLeft(oldLine,pan.X);
  var outgoing=new TranslateTransform();
  oldLine.RenderTransform=outgoing;
  outgoing.BeginAnimation(TranslateTransform.YProperty,Glide(0,-18,ms));
  oldLine.BeginAnimation(OpacityProperty,Glide(.85,0,ms*2/3));
  shown=index;highlighted=-1;
  song.Visibility=artist.Visibility=Visibility.Hidden;
  verse.Visibility=Visibility.Visible;verse.ToolTip=cue.Text;
  currentLine.Inlines.Clear();currentLine.FontSize=14;
  colours=new SolidColorBrush[words.Length];
  for(int n=0;n<words.Length;n++){
   colours[n]=new SolidColorBrush(muted);
   currentLine.Inlines.Add(new Run(words[n]+(n+1<words.Length?" ":"")){Foreground=colours[n]});
  }
  var available=new Size(double.PositiveInfinity,32);
  currentLine.Measure(available);
  double width=VerseWidth();
  if(!scrollLyrics && currentLine.DesiredSize.Width>width){
   currentLine.FontSize=Math.Max(1,14*width/currentLine.DesiredSize.Width);
   currentLine.Measure(available);
  }
  PrepareScroll(cue,width,currentLine.DesiredSize.Width);
  pan.X=scrollPoints==null?Math.Round((width+14-currentLine.DesiredSize.Width)/2):7;
  Canvas.SetTop(currentLine,Math.Round((32-currentLine.DesiredSize.Height)/2));
  lineEnd=end;starts=cue.Marks;
  pan.BeginAnimation(TranslateTransform.YProperty,Glide(15,0,ms));
  currentLine.BeginAnimation(OpacityProperty,Glide(0,1,ms));
 }
 void Tint(int word,Color target,int ms){
  if(word<0 || word>=colours.Length)return;
  var brush=colours[word];
  brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(brush.Color,target,
   TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation?ms:0)));
 }
 void RenderLyrics(){
  if(cues==null || !IsVisible || cues.Length==0)return;
  double now=LyricNow()+offsetSeconds;
  int lo=0,hi=cues.Length;
  while(lo<hi){int mid=(lo+hi)/2;if(cues[mid].Time<=now)lo=mid+1;else hi=mid;}
  int index=lo-1;
  if(index>=0 && shown==index && now>=cues[index].End && lo<cues.Length && cues[lo].Time-now<.55){
   if(highlighted>=0){Tint(highlighted,muted,100);highlighted=-1;}
   return;
  }
  if(index<0 || now>=duration || now>=cues[index].End){
   if(shown!=-1){
    ClearVerse();Rise(song,5,220);Rise(artist,6,245);
   }
   return;
  }
  var cue=cues[index];
  if(index!=shown || cue.End!=lineEnd)ShowVerse(index,cue.End);
  if(scrollPoints!=null)pan.X=7-ScrollAt(now);
  int word=Array.BinarySearch(starts,now);
  if(word<0)word=~word-1;
  if(word>=0 && cue.Stops!=null && now>=cue.Stops[word])word=-1;
  if(word!=highlighted){
   Tint(highlighted,muted,115);Tint(word,accent,65);highlighted=word;
  }
 }
}
