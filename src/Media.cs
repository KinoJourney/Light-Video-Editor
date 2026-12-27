using System;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Light {
    internal static class Tools {
        public static string Folder = AppDomain.CurrentDomain.BaseDirectory;
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string N(double n) { return n.ToString("0.######", Inv); }
        public static double Num(string s) {
            double n;
            return double.TryParse(s, NumberStyles.Float, Inv, out n) && !double.IsInfinity(n) && !double.IsNaN(n) ? n : 0;
        }
        public static string Quote(string s) { return "\"" + s.Replace("\"","\\\"") + "\""; }
        public static string Run(string name, string args, CancellationToken token, Action<string> progress = null) {
            token.ThrowIfCancellationRequested();
            var info = new ProcessStartInfo(Path.Combine(Folder, name+".exe"), args) {
                CreateNoWindow=true, UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true,
                StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8
            };
            using (var p = Process.Start(info))
            using (token.Register(delegate {try {p.Kill();} catch (InvalidOperationException) {} catch (System.ComponentModel.Win32Exception) {} })) {
                var errors = p.StandardError.ReadToEndAsync();
                var result = new StringBuilder();
                string line;
                while ((line=p.StandardOutput.ReadLine()) != null) {
                    if (progress != null) progress(line);
                    else result.AppendLine(line);
                }
                p.WaitForExit();
                token.ThrowIfCancellationRequested();
                if (p.ExitCode != 0) throw new IOException(name+" ("+p.ExitCode+")\n"+errors.Result.Trim());
                return result.ToString();
            }
        }
        public static string Temp() {
            string d = Path.Combine(Path.GetTempPath(), "LightVideoEditor", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(d);
            return d;
        }
        public static void Clean(string dir) {
            try {Directory.Delete(dir,true);} catch (IOException) {} catch (UnauthorizedAccessException) {}
        }
    }

    internal sealed class Source {
        public string File, Codec, AudioCodec;
        public int Width, Height;
        public double Fps, Duration, VideoOffset;
        public bool Audio, IsBlank;
        public double[] Times, Keys;
        public long[] Bytes;
        public readonly SortedSet<int> Pins = new SortedSet<int>();
        public int Count { get {return Times.Length-1;} }
        public int Floor(double t) {
            int i=Array.BinarySearch(Times,t);
            return i<0 ? Math.Max(0,~i-1) : i;
        }
        public int Nearest(double t) {
            int i=Floor(t);
            return i<Count && t-Times[i]>Times[i+1]-t ? i+1 : i;
        }
        public double KeyBefore(double t) {
            int i=Array.BinarySearch(Keys,t);
            return i>=0 ? t : (~i==0 ? 0 : Keys[~i-1]);
        }
        public static Source Black(double seconds,int width,int height,double fps) {
            double rate=fps>0 && fps<=240 ? fps : 30;
            int frames=Math.Max(1,(int)Math.Round(Math.Min(600,seconds)*rate));
            var m=new Source {IsBlank=true,Width=width,Height=height,Fps=rate,Duration=frames/rate,
                Times=new double[frames+1],Keys=new[]{0.0},Bytes=new long[frames+1]};
            for(int i=0;i<=frames;i++)m.Times[i]=i/rate;
            return m;
        }
        public class StreamData {
            public string codec_type {get;set;} public string codec_name {get;set;}
            public int width {get;set;} public int height {get;set;}
            public string avg_frame_rate {get;set;} public string duration {get;set;} public string start_time {get;set;}
            public SideData[] side_data_list {get;set;} public Dictionary<string,int> disposition {get;set;}
        }
        public class SideData {public int rotation {get;set;}}
        public class Probe {public StreamData[] streams {get;set;} public StreamData format {get;set;}}
        class Packet { public double Time, Duration; public bool Key; public long Size; }
        public static Source Open(string path, CancellationToken token) {
            if (!System.IO.File.Exists(path)) throw new FileNotFoundException(path);
            string input=Tools.Quote(Path.GetFullPath(path));
            string json=Tools.Run("ffprobe","-v error -protocol_whitelist file -show_entries stream=codec_type,codec_name,width,height,avg_frame_rate,duration:stream_disposition=attached_pic:stream_side_data=rotation:format=duration,start_time -of json "+input,token);
            var p=new JavaScriptSerializer().Deserialize<Probe>(json);
            var v=p.streams.FirstOrDefault(x=>x.codec_type=="video" && (x.disposition==null || !x.disposition.ContainsKey("attached_pic") || x.disposition["attached_pic"]==0));
            if(v==null || v.width<=0 || v.height<=0) throw new InvalidDataException("No video stream");
            var a=p.streams.FirstOrDefault(x=>x.codec_type=="audio");
            var m=new Source {File=Path.GetFullPath(path),Codec=v.codec_name,Width=v.width,Height=v.height,Audio=a!=null,AudioCodec=a==null?"":a.codec_name};
            if(v.side_data_list!=null && v.side_data_list.Any(s=>Math.Abs(s.rotation)%180==90)) {m.Width=v.height;m.Height=v.width;}
            var rate=(v.avg_frame_rate??"").Split('/');
            if (rate.Length==2 && Tools.Num(rate[1])>0) m.Fps=Tools.Num(rate[0])/Tools.Num(rate[1]);
            var packets=new List<Packet>();
            Tools.Run("ffprobe","-v error -fflags +genpts -protocol_whitelist file -select_streams V:0 -show_packets -show_entries packet=pts_time,duration_time,size,flags -of csv=p=0 "+input, token, line=>{
                var f=line.Split(',');
                long size; double pts;
                if(f.Length>=4 && double.TryParse(f[0],NumberStyles.Float,Tools.Inv,out pts) && long.TryParse(f[2],out size) && !f[3].Contains("D"))
                    packets.Add(new Packet {Time=pts,Duration=Tools.Num(f[1]),Key=f[3].Contains("K"),Size=size});
            });
            if(packets.Count==0) throw new InvalidDataException("Missing video timestamps");
            packets.Sort((l,r)=>l.Time.CompareTo(r.Time));
            double origin=packets[0].Time;
            m.VideoOffset=Math.Max(0,origin-Tools.Num(p.format.start_time));
            m.Duration=Tools.Num(v.duration);
            if(m.Duration<=0) m.Duration=Tools.Num(p.format.duration)-m.VideoOffset;
            var times=new List<double>(); var keys=new List<double>(); var sizes=new List<long>();
            long bytes=0;
            foreach(var frame in packets) {
                var t=Math.Round(frame.Time-origin,6);
                if(times.Count==0 || t>times[times.Count-1]) { times.Add(t);sizes.Add(bytes); }
                if(frame.Key) keys.Add(t);
                bytes+=frame.Size;
            }
            double last=times[times.Count-1];
            if (m.Duration<=last || (last>0 && m.Duration-last>1.5 && Tools.Num(v.duration)<=0)) {
                double hold=packets[packets.Count-1].Duration;
                m.Duration=last+(hold>0?hold:1/(m.Fps>0?m.Fps:30));
            }
            if(m.Fps<=0) m.Fps=times.Count/m.Duration;
            times.Add(m.Duration);sizes.Add(bytes);
            m.Times=times.ToArray();m.Keys=keys.ToArray();m.Bytes=sizes.ToArray();
            return m;
        }
    }

    // Frame indexes form a half-open range [In, Out). The last boundary is the end of the stream.
    internal sealed class Clip {
        public Source Media;
        public int In, Out, Cursor;
        public double Speed=1, TransitionSeconds=0.5;
        public string Effect {get;set;}
        public string Transition {get;set;}
        public double OutputLength {get{return Length/Speed;}}
        public Clip(Source media) {Media=media;Out=media.Count;}
        public double Start {get{return Media.Times[In];}}
        public double End {get{return Media.Times[Out];}}
        public double Length {get{return End-Start;}}
        public double Position {get{return Media.Times[Cursor];}}
        public double Estimate {get{return (Media.Bytes[Out]-Media.Bytes[In]+Length*(Media.Audio?24000:0))*1.003/1000000;}}
        public void Set(int a,int b) {
            In=Math.Max(0,Math.Min(Media.Count-1,a));
            Out=Math.Min(Media.Count,Math.Max(In+1,b));
        }
        public void Slide(double start, double length) {
            double t=Math.Max(0,Math.Min(Media.Duration-length,start));
            Set(Media.Nearest(t),Media.Nearest(t+length));
        }
        public Clip Copy() {return (Clip)MemberwiseClone();}
    }
}
