using System;
using System.IO;
using System.Xml;
using System.Net.Http;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading;
using System.Threading.Tasks;

partial class MusicBar {
 [DataContract] sealed class BetterResponse {
  [DataMember(Name="ttml")] public string Ttml {get;set;}
  [DataMember(Name="lyrics")] public string Qrc {get;set;}
 }
 static double Seconds(string value){
  if(String.IsNullOrEmpty(value))return -1;
  bool ms=value.EndsWith("ms");
  double result=0;
  foreach(string part in value.TrimEnd('s','m').Split(':')){
   double v;
   if(!double.TryParse(part,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out v))return -1;
   result=result*60+v;
  }
  return ms?result/1000:result;
 }
 sealed class Words {
  public List<string> text=new List<string>();
  public List<double> at=new List<double>(),until=new List<double>();
  bool space=true;
  public void Add(string chunk,double begin,double end){
   foreach(Match m in Regex.Matches(chunk,@"\S+|\s+")){
    if(Char.IsWhiteSpace(m.Value[0])){space=true;continue;}
    if(begin<0 || end<=begin)continue;
    int i=text.Count-1;
    if(!space && i>=0 && begin-until[i]<.32){
     text[i]+=m.Value;until[i]=Math.Max(until[i],end);
    }else if(i<0 || begin>at[i]){
     text.Add(m.Value);at.Add(begin);until.Add(end);
    }else{text[i]+=" "+m.Value;until[i]=Math.Max(until[i],end);}
    space=false;
   }
  }
  public Cue Build(){
   if(at.Count==0)return null;
   return new Cue{Time=at[0],End=until[until.Count-1],Marks=at.ToArray(),Stops=until.ToArray(),Tokens=text.ToArray(),Text=String.Join(" ",text)};
  }
 }
 static void ReadSpans(XmlNode parent,Words line){
  foreach(XmlNode child in parent.ChildNodes){
   if(child.NodeType!=XmlNodeType.Element){
    if(String.IsNullOrWhiteSpace(child.Value))line.Add(" ",0,0);
    continue;
   }
   var node=(XmlElement)child;
   if(node.LocalName!="span")continue;
   string role=node.GetAttribute("role","http://www.w3.org/ns/ttml#metadata");
   if(role.Contains("bg") || role.Contains("translat") || role.Contains("roman"))continue;
   if(node.SelectSingleNode("./*[local-name()='span']")!=null)ReadSpans(node,line);
   else line.Add(node.InnerText,Seconds(node.GetAttribute("begin")),Seconds(node.GetAttribute("end")));
  }
 }
 static Cue[] TimedXml(string xml,int duration){
  if(String.IsNullOrWhiteSpace(xml))return new Cue[0];
  var doc=new XmlDocument{PreserveWhitespace=true,XmlResolver=null};
  using(var reader=XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1048576}))doc.Load(reader);
  var result=new SortedDictionary<double,Cue>();
  foreach(XmlElement node in doc.SelectNodes("//*[local-name()='body']//*[local-name()='p']")){
   var words=new Words();ReadSpans(node,words);
   var cue=words.Build();
   if(cue==null){
    double start=Seconds(node.GetAttribute("begin")),end=Seconds(node.GetAttribute("end"));
    if(start<0 || end<=start || String.IsNullOrWhiteSpace(node.InnerText))continue;
    cue=MakeCue(node.InnerText,start,0);cue.End=end;
   }
   if(cue.Time<duration && cue.End>cue.Time && cue.Text.Length>0)result[cue.Time]=cue;
  }
  return new List<Cue>(result.Values).ToArray();
 }
 static Cue[] Qrc(string xml,int duration){
  if(String.IsNullOrWhiteSpace(xml))return new Cue[0];
  var result=new SortedDictionary<double,Cue>();
  foreach(Match line in Regex.Matches(System.Net.WebUtility.HtmlDecode(xml),@"\[(\d+),(\d+)\]([^\[\r\n]+)")){
   var words=new Words();
   foreach(Match token in Regex.Matches(line.Groups[3].Value,@"([^()]+)\((\d+),(\d+)\)")){
    double start=Seconds(token.Groups[2].Value)/1000;
    words.Add(token.Groups[1].Value,start,start+Seconds(token.Groups[3].Value)/1000);
   }
   var cue=words.Build();
   if(cue==null || cue.Time>=duration || cue.End<=cue.Time)continue;
   if(cue.Time<40 && (Regex.IsMatch(cue.Text,@"[:：]| - |作词|作曲|编曲") || cue.Time==0 && cue.End>7))continue;
   result[cue.Time]=cue;
  }
  return new List<Cue>(result.Values).ToArray();
 }
 static async Task<Cue[]> Better(string query,int seconds,bool qq,CancellationToken cancel){
  using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
   timeout.CancelAfter(3700);
   try{
    string url="https://api.betterlyrics.org/"+(qq?"qq/":"")+"getLyrics?"+query;
    using(var response=await lyricsClient.GetAsync(url,timeout.Token).ConfigureAwait(false)){
     if(!response.IsSuccessStatusCode)return new Cue[0];
     using(var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false)){
      var data=(BetterResponse)new DataContractJsonSerializer(typeof(BetterResponse)).ReadObject(stream);
      return qq?Qrc(data.Qrc,seconds):TimedXml(data.Ttml,seconds);
     }
    }
   }catch(Exception){cancel.ThrowIfCancellationRequested();return new Cue[0];}
  }
 }
 static async Task<Cue[]> SearchLyrics(string title,string singer,string album,int seconds,CancellationToken cancel){
  string query="s="+Uri.EscapeDataString(title)+"&a="+Uri.EscapeDataString(singer)+"&al="+Uri.EscapeDataString(album??"")+"&d="+seconds;
  var precise=await Better(query,seconds,false,cancel).ConfigureAwait(false);
  if(Array.Exists(precise,c=>c.Stops!=null && c.Stops.Length>1))return precise;
  var qq=await Better(query,seconds,true,cancel).ConfigureAwait(false);
  if(Array.Exists(qq,c=>c.Stops.Length>1))return qq;
  if(precise.Length>0)return precise;
  return await FetchLyrics(title,singer,seconds,cancel).ConfigureAwait(false);
 }
}
