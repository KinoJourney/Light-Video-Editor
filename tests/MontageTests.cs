using System;
using System.IO;
using System.Linq;

namespace Light {
    partial class Tests {
        static Source Render(Export job,string dir,string name) {
            var path=Path.Combine(dir,name+".mp4");
            job.Save(path,None,null);
            return Source.Open(path,None);
        }
        static void VerifyMontage(string dir,Source input,Source silent,PluginCatalog catalog) {
            var blank=new Clip(Source.Black(1,320,180,30));
            var job=new Export{Width=320,Height=180,Clips=new[]{blank},Audio=true,ProjectFps=30,Mode=Mode.Exact};
            var black=Render(job,dir,"black");
            var luma=Tools.Run("ffmpeg","-v error -i "+Tools.Quote(black.File)+
                " -vf signalstats,metadata=print:key=lavfi.signalstats.YAVG:file=- -f null -",None);
            Check(!job.CanCopy && !black.Audio && black.Count==30 &&
                luma.Split('\n').Count(s=>s.Trim()=="lavfi.signalstats.YAVG=16")==30,"every output frame black and no audio stream");

            var single=new Clip(silent);single.Set(7,8);
            single.Transition="fade";
            job.Clips=new[]{single,single,single};
            var tiny=Render(job,dir,"tiny");
            Check(job.Overlap(0)==0 && tiny.Count==3 && Math.Abs(tiny.Duration-0.1)<0.002,"three single-frame pieces without audio");

            var irregular=Path.Combine(dir,"irregular.mp4");
            Tools.Run("ffmpeg","-v error -f lavfi -i testsrc2=s=320x180:r=30:d=4 -vf \"select='lt(n,30)+gte(n,60)*not(mod(n,3))'\" -fps_mode vfr -c:v libx264 "+Tools.Quote(irregular),None);
            var hold=new Clip(Source.Open(irregular,None));hold.Set(0,30);
            job.Clips=new[]{hold};
            var longLast=Render(job,dir,"hold");
            Check(longLast.Count==30 && Math.Abs(longLast.Duration-2)<0.002,"hold final VFR frame without losing duration");
            job.Clips=new[]{hold,blank};
            var joined=Render(job,dir,"hold-joined");
            Check(joined.Count==90 && Math.Abs(joined.Duration-3)<0.002,"VFR plus silent tail");

            var sync=Path.Combine(dir,"sync.mp4");
            Tools.Run("ffmpeg","-v error -f lavfi -i \"color=black:s=320x180:r=30:d=1[b];color=white:s=320x180:r=30:d=1[w];[b][w]concat=n=2:v=1:a=0\" "+
                "-f lavfi -i \"anoisesrc=d=1:r=48000:seed=0:a=0.25,adelay=1000:all=1\" -c:v libx264 -c:a aac "+Tools.Quote(sync),None);
            var change=new Clip(Source.Open(sync,None)){Speed=0.25};
            job.Clips=new[]{change};
            foreach(double speed in new[]{0.25,0.5,0.75}){
                change.Speed=speed;
                var slow=Render(job,dir,"slow-motion-"+Tools.N(speed));
                var quiet=Tools.Run("ffmpeg","-v error -i "+Tools.Quote(slow.File)+
                    " -af silencedetect=n=-40dB:d=0.25,ametadata=print:key=lavfi.silence_end:file=- -f null -",None);
                double end=Tools.Num(quiet.Split('\n').First(s=>s.StartsWith("lavfi.silence_end=")).Split('=')[1]);
                var dark=Tools.Run("ffmpeg","-v error -i "+Tools.Quote(slow.File)+
                    " -vf blackdetect=d=0.1:pix_th=0.03,metadata=print:key=lavfi.black_end:file=- -f null -",None);
                double frame=Tools.Num(dark.Split('\n').First(s=>s.StartsWith("lavfi.black_end=")).Split('=')[1]);
                Console.WriteLine("{0}x: white frame {1}s, audio {2}s",speed,frame,end);
                Check(Math.Abs(frame-end)<1.0/30,"slow motion onset within one frame");
            }

            var a=new Clip(input);a.Set(0,30);a.Speed=0.5;
            var b=new Clip(silent);b.Set(0,60);b.Speed=2;
            a.Transition="fade";blank.Transition="wipeleft";blank.TransitionSeconds=2;
            job.Clips=new[]{a,blank,b};
            Check(job.Overlap(1)==0.5 && job.Length==3,"transition overlap limited to half an adjacent clip");
            var timeline=Render(job,dir,"sequence");
            Check(timeline.Count==90 && timeline.Audio && Math.Abs(timeline.Duration-job.Length)<0.002,"two transitions, silence and pitch-preserving speed filters");

            job.ProjectFps=59.41884;
            job.Megabytes=0.3;job.Mode=Mode.Limited;
            var effects=catalog.Effects.ToArray();
            var speeds=catalog.Speeds.ToArray();
            int i=0;
            foreach(var transition in catalog.Transitions) {
                a.Transition=transition.Value;
                a.Speed=speeds[i%speeds.Length];
                a.Effect=effects[i%effects.Length].Value;
                blank.Transition=i%2==0?null:"fadeblack";
                job.Audio=i%3!=0;
                var output=Render(job,dir,"transition"+i);
                Check(output.Count==(int)Math.Round(job.Length*job.ProjectFps) && output.Audio==job.Audio &&
                      Math.Abs(output.Duration-job.Length)<0.01 && new FileInfo(output.File).Length<=300000,
                      "fractional FPS, "+transition.Value+", "+a.Speed+"x, "+a.Effect.Split('=')[0]);
                i++;
            }
        }
    }
}
