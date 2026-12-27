using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;

namespace Light {
    internal enum Mode { Original, Exact, Limited }

    internal sealed class Export {
        public Clip[] Clips;
        public int Width, Height;
        public double Fps;
        public bool Audio;
        public Mode Mode;
        public double Megabytes;
        public double Length { get {return Clips.Sum(c=>c.Length);} }
        public bool CanCopy {
            get {
                var m=Clips[0].Media;
                return Clips.Length==1 && Width==m.Width && Height==m.Height && Fps==0 &&
                    new[]{"h264","hevc","vp9","av1","mpeg4"}.Contains(m.Codec) &&
                    (!Audio || !m.Audio || new[]{"aac","mp3","ac3","alac","opus"}.Contains(m.AudioCodec));
            }
        }
        public bool Aligned {get {return Clips[0].Start==Clips[0].Media.KeyBefore(Clips[0].Start);}}
        public double PreviousKey {get {return Clips[0].Media.KeyBefore(Clips[0].Start);}}
        static string N(double n) {return Tools.N(n);}
        static string Q(string s) {return Tools.Quote(s);}
        const string Base="-hide_banner -v error -nostdin -y -progress pipe:1 -nostats ";
        const string Output=" -map_metadata -1 -map_chapters -1 -movflags +faststart -f mp4 ";
        string CopyArgs(string output) {
            var c=Clips[0];
            return Base+"-ss "+N(PreviousKey)+" -protocol_whitelist file -i "+Q(c.Media.File)+" -t "+N(c.End-PreviousKey)+
                " -map 0:V:0 -frames:v "+(c.Out-c.Media.Floor(PreviousKey))+" "+(Audio?"-map 0:a:0? ":"-an ")+"-c copy"+Output+Q(output);
        }
        // Every piece starts at time zero. Supply silence when only some pieces have audio.
        string EncodeArgs(string output, int kbps, int audioRate) {
            bool audio=Audio && Clips.Any(c=>c.Media.Audio);
            var args=new StringBuilder(Base);
            var filters=new List<string>();
            var join=new StringBuilder();
            int w=Width-Width%2, h=Height-Height%2;
            for(int i=0;i<Clips.Length;i++){
                var c=Clips[i];
                string duration=N(c.Length);
                args.Append("-ss "+N(Math.Max(0,c.Start-0.00005))+" -t "+N(c.Length)+" -protocol_whitelist file -i "+Q(c.Media.File)+" ");
                string fit="scale="+w+":"+h+":force_original_aspect_ratio=decrease:force_divisible_by=2:reset_sar=1,pad="+w+":"+h+":(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p";
                filters.Add("["+i+":V:0]setpts=PTS-STARTPTS,"+fit+",settb=AVTB[v"+i+"]");
                join.Append("[v"+i+"]");
                if(audio) {
                    var track=c.Media.Audio ? "["+i+":a:0]aresample=48000:async=1:first_pts=0,aformat=channel_layouts=stereo,apad" : "anullsrc=r=48000:cl=stereo";
                    filters.Add(track+",atrim=duration="+duration+",asetpts=PTS-STARTPTS[a"+i+"]");
                    join.Append("[a"+i+"]");
                }
            }
            filters.Add(join+"concat=n="+Clips.Length+":v=1:a="+(audio?"1":"0")+"[joined]"+(audio?"[audio]":""));
            filters.Add("[joined]"+(Fps>0?"fps="+N(Fps):"null")+"[video]");
            args.Append("-filter_complex "+Q(string.Join(";",filters))+" -map \"[video]\" ");
            if(audio) args.Append("-map \"[audio]\" -c:a aac -b:a "+audioRate+"k ");
            args.Append("-fps_mode vfr -enc_time_base 1:90000 -c:v libx264 -preset veryfast -threads 8 ");
            args.Append(kbps<=0 ? "-crf 18 " : "-b:v "+kbps+"k -maxrate "+kbps+"k -bufsize "+(kbps*2)+"k ");
            return args+Output+Q(output);
        }
        public void Save(string path,CancellationToken cancel,Action<double> report) {
            path=Path.GetFullPath(path);
            if(Clips.Any(c=>string.Equals(path,c.Media.File,StringComparison.OrdinalIgnoreCase))) throw new IOException("Source file");
            if(File.Exists(path)) throw new IOException("File already exists");
            if(Mode==Mode.Original && !CanCopy) throw new InvalidOperationException("Stream copy unavailable");
            string temp=Path.Combine(Path.GetDirectoryName(path),".lve-"+Guid.NewGuid().ToString("N")+".mp4");
            long limit=(long)(Megabytes*1000000);
            bool limited=Mode==Mode.Limited;
            int total=(int)(limit*8/Length/1000*0.965);
            int audioRate=total<450?64:total<1200?96:160;
            int rate=limited?Math.Min(120000,total-(Audio && Clips.Any(c=>c.Media.Audio)?audioRate:0)):0;
            try {
                for(int attempt=0;attempt<4;attempt++){
                    if(limited && rate<60) throw new InvalidOperationException("Size limit too low");
                    string cmd=Mode==Mode.Original?CopyArgs(temp):EncodeArgs(temp,rate,audioRate);
                    Tools.Run("ffmpeg",cmd,cancel,line=>{
                        if(report!=null && line.StartsWith("out_time_us="))
                            report(Math.Max(0,Math.Min(0.995,Tools.Num(line.Substring(12))/1000000/Length)));
                    });
                    cancel.ThrowIfCancellationRequested();
                    long bytes=new FileInfo(temp).Length;
                    if(bytes<128) throw new InvalidDataException("Empty output");
                    if(!limited || bytes<=limit){
                        string first=Tools.Run("ffprobe","-v error -select_streams V:0 -show_entries stream=codec_type -of csv=p=0 "+Q(temp),cancel);
                        if(!first.Contains("video")) throw new InvalidDataException("Empty video");
                        cancel.ThrowIfCancellationRequested();
                        File.Move(temp,path);
                        if(report!=null) report(1);
                        return;
                    }
                    rate=(int)(rate*limit/(double)bytes*0.92);
                }
                throw new IOException("Size limit too low");
            } finally {try {File.Delete(temp);} catch (IOException) {}}
        }
    }
}
