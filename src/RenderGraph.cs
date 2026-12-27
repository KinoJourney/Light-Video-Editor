using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Light {
    // All non-trivial edits share a frame clock. A plain single clip keeps its original timestamps.
    internal sealed class RenderGraph {
        readonly Clip[] clips;
        readonly double fps;
        readonly bool timed, transitions;
        readonly int width, height;
        readonly int[] frames, overlaps;
        public readonly double Length;
        public readonly bool Audio;

        public RenderGraph(Export job) {
            clips=job.Clips;
            width=Math.Max(2,job.Width-job.Width%2);
            height=Math.Max(2,job.Height-job.Height%2);
            Audio=job.Audio && clips.Any(c=>c.Media.Audio);
            timed=job.Fps>0 || clips.Length>1 || clips[0].Media.IsBlank || clips[0].Speed!=1;
            double requested=job.Fps>0?job.Fps:job.ProjectFps>0?job.ProjectFps:clips[0].Media.Fps;
            fps=requested>0 && requested<=240?requested:30;
            frames=new int[clips.Length];
            overlaps=new int[clips.Length];
            for(int i=0;i<clips.Length;i++) {
                if(!(clips[i].Speed>0) || double.IsInfinity(clips[i].Speed))
                    throw new ArgumentOutOfRangeException("Speed");
                frames[i]=Math.Max(1,ToFrames(clips[i].OutputLength));
            }
            // Reserve half of each clip for the opposite cut, so adjacent dissolves cannot collide.
            for(int i=0;i+1<clips.Length;i++) {
                if(string.IsNullOrEmpty(clips[i].Transition) || clips[i].TransitionSeconds<=0)continue;
                int available=Math.Min(frames[i],frames[i+1])/2;
                overlaps[i]=Math.Min(available,ToFrames(clips[i].TransitionSeconds));
            }
            transitions=overlaps.Any(count=>count>0);
            Length=timed?(frames.Sum()-overlaps.Sum())/fps:clips[0].Length;
        }
        int ToFrames(double seconds) {return (int)Math.Round(seconds*fps,MidpointRounding.AwayFromZero);}
        public double Overlap(int index) {return index<0 || index>=clips.Length ? 0 : overlaps[index]/fps;}
        public bool IsShortTransition(int index) {return index>=0 && index<clips.Length-1 &&
            !string.IsNullOrEmpty(clips[index].Transition) && overlaps[index]<2;}
        public double ClipLength(int index) {return timed?frames[index]/fps:clips[index].Length;}
        static string N(double value) {return Tools.N(value);}

        // FLV indexes and reconstructed AVI timestamps can seek past the requested keyframe.
        public static bool ReadFromStart(Source media) {
            string ext=Path.GetExtension(media.File);
            return string.Equals(ext,".flv",StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext,".avi",StringComparison.OrdinalIgnoreCase);
        }

        string Video(int index,int input) {
            var c=clips[index];
            string chain;
            if(c.Media.IsBlank) {
                chain="color=c=black:s="+width+"x"+height+":r="+N(fps)+",fps="+N(fps);
            } else {
                int first=ReadFromStart(c.Media)?c.In:0;
                chain="["+input+":V:0]trim=start_frame="+first+":end_frame="+(first+c.Out-c.In)+",settb=AVTB,setpts=(PTS-STARTPTS)/"+N(c.Speed)+
                    ",scale="+width+":"+height+":force_original_aspect_ratio=decrease:force_divisible_by=2:reset_sar=1"+
                    ",pad="+width+":"+height+":(ow-iw)/2:(oh-ih)/2,setsar=1";
                // Hold a late or solitary frame until the selected end time, even with no audio stream.
                if(timed)chain+=",tpad=stop_mode=clone:stop=-1,fps="+N(fps)+":round=up";
            }
            if(timed)chain+=",trim=end_frame="+frames[index]+",settb=1/("+N(fps)+"),setpts=N";
            if(!string.IsNullOrEmpty(c.Effect))chain+=","+c.Effect;
            return chain+",format="+(transitions?"yuv444p":"yuv420p")+"[v"+index+"]";
        }

        // atempo preserves pitch. Factors outside 0.5..2 need multiple passes to avoid dropping samples.
        static string Tempo(double speed) {
            var chain=new StringBuilder();
            while(speed>2){chain.Append(",atempo=2");speed/=2;}
            while(speed<0.5){chain.Append(",atempo=0.5");speed*=2;}
            if(speed!=1)chain.Append(",atempo="+N(speed));
            return chain.ToString();
        }

        string Sound(int index,int input) {
            var c=clips[index];
            string offset=ReadFromStart(c.Media)?"asetpts=PTS-"+N(c.Start+c.Media.VideoOffset)+"/TB,":"";
            string chain=c.Media.Audio
                ? "["+input+":a:0]"+offset+"aresample=48000:async=1:first_pts=0,aformat=channel_layouts=stereo,atrim=duration="+N(c.Length)
                : "anullsrc=r=48000:cl=stereo";
            if(c.Media.Audio && c.Speed!=1) {
                // Rubber Band tracks transients closely. Its analysis window can mute very short accelerated cuts.
                string tempo=c.OutputLength<0.1 && c.Speed>1 ? Tempo(c.Speed) :
                    ",rubberband=tempo="+N(c.Speed)+":window=short:transients=crisp:channels=together";
                chain+=",apad=pad_dur=0.1"+tempo;
                // At 48 kHz the short window advances slow transients by part of a 512-sample block.
                // Compensate for the stretched part without shifting normal or accelerated audio.
                if(c.Speed<1 && c.OutputLength>=0.1) {
                    int delay=(int)Math.Round(512*(1/c.Speed-1));
                    chain+=",adelay="+delay+"S:all=1";
                }
            }
            double duration=timed?frames[index]/fps:c.Length;
            return chain+",apad,atrim=duration="+N(duration)+",asetpts=N/SR/TB[a"+index+"]";
        }

        public string Filters() {
            var inputs=new StringBuilder();
            var filters=new List<string>();
            int input=0;
            for(int i=0;i<clips.Length;i++) {
                var c=clips[i];
                if(!c.Media.IsBlank) {
                    double start=Math.Max(0,c.Media.VideoOffset+c.Start-0.00005);
                    if(ReadFromStart(c.Media))inputs.Append("-fflags +genpts ");
                    else inputs.Append("-ss "+N(start)+" -t "+N(c.Length)+" ");
                    inputs.Append("-protocol_whitelist file -i "+Tools.Quote(c.Media.File)+" ");
                }
                filters.Add(Video(i,input));
                if(Audio)filters.Add(Sound(i,input));
                if(!c.Media.IsBlank)input++;
            }
            int elapsed=frames[0];
            string video="[v0]", audio="[a0]";
            for(int i=1;i<clips.Length;i++) {
                string combinedVideo="[cut"+i+"]", combinedAudio="[mix"+i+"]";
                int overlap=overlaps[i-1];
                string duration=N(overlap/fps);
                string edit=overlap>0
                    ? "xfade=transition="+clips[i-1].Transition+":duration="+duration+":offset="+N((elapsed-overlap)/fps)
                    : "concat=n=2:v=1:a=0";
                // concat uses microseconds, while xfade requires matching time bases on both sides.
                filters.Add(video+"[v"+i+"]"+edit+",settb=1/("+N(fps)+"),setpts=N"+combinedVideo);
                if(Audio) {
                    string mix=overlap>0?"acrossfade=d="+duration:"concat=n=2:v=0:a=1";
                    filters.Add(audio+"[a"+i+"]"+mix+",asetpts=N/SR/TB"+combinedAudio);
                }
                video=combinedVideo;
                audio=combinedAudio;
                elapsed+=frames[i]-overlap;
            }
            filters.Add(video+"format=yuv420p[video]");
            if(Audio)filters.Add(audio+"anull[audio]");
            return inputs+"-filter_complex_threads 4 -filter_complex "+Tools.Quote(string.Join(";",filters))+" -map \"[video]\" ";
        }
    }
}
