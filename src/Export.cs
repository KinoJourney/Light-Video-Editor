using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Light {
    internal enum Mode { Original, Exact, Limited }

    internal sealed class Export {
        public Clip[] Clips;
        public int Width, Height;
        public double Fps, ProjectFps;
        public bool Audio;
        public Mode Mode;
        public double Megabytes;
        public double Length {get {return new RenderGraph(this).Length;}}
        public double Overlap(int index) {return new RenderGraph(this).Overlap(index);}
        public bool CanCopy {
            get {
                var m=Clips[0].Media;
                return Clips.Length==1 && !m.IsBlank && Clips[0].Speed==1 && string.IsNullOrEmpty(Clips[0].Effect) &&
                    (!RenderGraph.ReadFromStart(m) || PreviousKey==0) &&
                    Width==m.Width && Height==m.Height && Fps==0 &&
                    new[]{"h264","hevc","vp9","av1","mpeg4"}.Contains(m.Codec) &&
                    (!Audio || !m.Audio || new[]{"aac","mp3","ac3","alac","opus"}.Contains(m.AudioCodec));
            }
        }
        public bool Aligned {get {return Clips[0].Start==Clips[0].Media.KeyBefore(Clips[0].Start);}}
        public double PreviousKey {get {return Clips[0].Media.IsBlank?0:Clips[0].Media.KeyBefore(Clips[0].Start);}}
        static string N(double n) {return Tools.N(n);}
        static string Q(string s) {return Tools.Quote(s);}
        const string Base="-hide_banner -v error -nostdin -y -progress pipe:1 -nostats ";
        const string Output=" -map_metadata -1 -map_chapters -1 -movflags +faststart -f mp4 ";
        string CopyArgs(string output) {
            var c=Clips[0];
            double start=RenderGraph.ReadFromStart(c.Media)?0:c.Media.VideoOffset+PreviousKey;
            string seek=start>0?"-ss "+N(start)+" ":"";
            return Base+seek+"-fflags +genpts -protocol_whitelist file -i "+Q(c.Media.File)+" -t "+N(c.End-PreviousKey)+
                " -map 0:V:0 -frames:v "+(c.Out-c.Media.Floor(PreviousKey))+" "+(Audio?"-map 0:a:0? ":"-an ")+"-c copy"+Output+Q(output);
        }
        bool IrregularTiming() {
            var clip=Clips[0];
            if(Clips.Length!=1 || Fps>0 || clip.Media.IsBlank || clip.Speed!=1)return false;
            var times=clip.Media.Times;
            double nominal=1/clip.Media.Fps;
            for(int i=clip.In;i<clip.Out;i++)
                if(Math.Abs(times[i+1]-times[i]-nominal)>nominal*0.15)return true;
            return false;
        }
        string EncodeArgs(string output, int kbps, int audioRate, RenderGraph graph) {
            var args=new StringBuilder(Base);
            args.Append(graph.Filters());
            if(graph.Audio) args.Append("-map \"[audio]\" -c:a aac -b:a "+audioRate+"k ");
            args.Append("-fps_mode vfr -enc_time_base 1:90000 -c:v libx264 -preset veryfast -threads 8 ");
            // B-frame reordering can shorten the last sample of a variable-rate selection in MP4.
            if(IrregularTiming())args.Append("-bf 0 ");
            args.Append(kbps<=0 ? "-crf 18 " : "-b:v "+kbps+"k -maxrate "+kbps+"k -bufsize "+(kbps*2)+"k ");
            return args+Output+Q(output);
        }
        public void Save(string path,CancellationToken cancel,Action<double> report) {
            path=Path.GetFullPath(path);
            if(Clips.Any(c=>string.Equals(path,c.Media.File,StringComparison.OrdinalIgnoreCase))) throw new IOException("Source file");
            if(File.Exists(path)) throw new IOException("File already exists");
            if(Mode==Mode.Original && !CanCopy) throw new InvalidOperationException("Stream copy unavailable");
            string temp=Path.Combine(Path.GetDirectoryName(path),".lve-"+Guid.NewGuid().ToString("N")+".mp4");
            var graph=new RenderGraph(this);
            double length=graph.Length;
            long limit=(long)(Megabytes*1000000);
            bool limited=Mode==Mode.Limited;
            int total=(int)Math.Min(121000,limit*8/length/1000*0.965);
            int audioRate=!limited?192:total<450?64:total<1200?96:160;
            int rate=limited?Math.Min(120000,total-(graph.Audio?audioRate:0)):0;
            try {
                for(int attempt=0;attempt<4;attempt++){
                    if(limited && rate<60) throw new InvalidOperationException("Size limit too low");
                    string cmd=Mode==Mode.Original?CopyArgs(temp):EncodeArgs(temp,rate,audioRate,graph);
                    Tools.Run("ffmpeg",cmd,cancel,line=>{
                        if(report!=null && line.StartsWith("out_time_us="))
                            report(Math.Max(0,Math.Min(0.995,Tools.Num(line.Substring(12))/1000000/length)));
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
