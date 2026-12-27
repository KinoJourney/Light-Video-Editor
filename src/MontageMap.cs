using System;
using System.Collections.Generic;

namespace Light {
    // Both timelines use the render clock, including per-clip rounding and the actual overlap.
    internal sealed class MontageMap {
        public readonly double Length;
        public readonly int ShortCut=-1;
        public readonly double[] Start, End, Join;
        public readonly Clip[] Clips;
        readonly double fps, projectFps;

        public MontageMap(Export job) {
            var graph=new RenderGraph(job);
            fps=job.Fps;projectFps=job.ProjectFps;
            Length=graph.Length;
            Clips=job.Clips;
            Start=new double[Clips.Length];
            End=new double[Clips.Length];
            Join=new double[Clips.Length-1];
            for(int i=0;i<Clips.Length;i++){
                if(i>0) {
                    Start[i]=End[i-1]-graph.Overlap(i-1);
                    Join[i-1]=(Start[i]+End[i-1])/2;
                    if(ShortCut<0 && graph.IsShortTransition(i-1))ShortCut=i-1;
                }
                End[i]=Start[i]+graph.ClipLength(i);
            }
            End[End.Length-1]=Length;
        }

        public bool Matches(IList<Clip> source,double rate,double projectRate) {
            if(source.Count!=Clips.Length || fps!=rate || projectFps!=projectRate)return false;
            for(int i=0;i<source.Count;i++){
                var a=source[i];var b=Clips[i];
                if(a.Media!=b.Media || a.In!=b.In || a.Out!=b.Out || a.Speed!=b.Speed ||
                   a.Transition!=b.Transition || a.TransitionSeconds!=b.TransitionSeconds || a.Effect!=b.Effect)return false;
            }
            return true;
        }

        // At the midpoint of a dissolve the incoming clip becomes the active source.
        public int Locate(double second) {
            int hit=Array.BinarySearch(Join,second);
            return hit<0?~hit:hit+1;
        }

        public int SourceFrame(int index,double second) {
            var clip=Clips[index];
            double time=clip.Start+(second-Start[index])*clip.Speed;
            return Math.Max(clip.In,Math.Min(clip.Out-1,clip.Media.Floor(time+0.0000005)));
        }

        public double ProjectTime(int index,int frame) {
            var clip=Clips[index];
            if(frame<=clip.In)return Start[index];
            if(frame>=clip.Out)return End[index];
            return Math.Min(End[index],Start[index]+(clip.Media.Times[frame]-clip.Start)/clip.Speed);
        }

        public static Export CutPreview(Export job,int cut,string transition,double seconds) {
            if(cut<0 || cut>=job.Clips.Length-1)throw new ArgumentOutOfRangeException("cut");
            var left=job.Clips[cut].Copy();
            var right=job.Clips[cut+1].Copy();
            left.Transition=transition;left.TransitionSeconds=seconds;
            right.Transition=null;
            var sample=new Export {
                Clips=new[]{left,right},Mode=Mode.Exact,Audio=job.Audio,
                Width=job.Width,Height=job.Height,Fps=job.Fps,
                ProjectFps=job.ProjectFps>0?job.ProjectFps:job.Clips[0].Media.Fps
            };
            double overlap=sample.Overlap(0);
            // Keep at least one second of context and enough material to preserve the half-clip limit.
            double side=Math.Max(1+overlap,2*overlap);
            int first=left.Media.Floor(left.End-side*left.Speed);
            double boundary=right.Start+side*right.Speed;
            int last=right.Media.Floor(boundary);
            if(right.Media.Times[last]+0.0000005<boundary)last++;
            left.Set(Math.Max(left.In,first),left.Out);
            right.Set(right.In,Math.Min(right.Out,last));
            return sample;
        }
    }
}
