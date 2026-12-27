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
