using System;
using System.Linq;

namespace Light {
    partial class Tests {
        static void VerifyAssembly(string dir, Source video, Source silent) {
            var a=new Clip(video){Speed=0.5,Transition="fade",TransitionSeconds=0.5};
            a.Set(30,90); // four seconds of output from two seconds of source
            var gap=new Clip(Source.Black(1,320,180,30)){Transition="wipeleft",TransitionSeconds=0.25};
            var c=new Clip(silent){Speed=2};c.Set(15,135);
            var project=new Export{Width=320,Height=180,ProjectFps=30,Mode=Mode.Exact,Audio=true,Clips=new[]{a,gap,c}};
            var map=new MontageMap(project);
            Check(Math.Abs(map.Length-187.0/30)<0.00001 && map.Length==project.Length &&
                Math.Abs(map.Start[1]-3.5)<0.00001 && Math.Abs(map.Start[2]-(4.5-8.0/30))<0.00001,
                "three-piece assembly uses frame-rounded overlaps, not requested seconds");
            Check(map.Join.Length==2 && map.Locate(0)==0 && map.Locate(map.Join[0]-0.0001)==0 &&
                map.Locate(map.Join[0])==1 && map.Locate(map.Join[1])==2 && map.Locate(map.Length)==2,
                "incoming source owns the midpoint of each transition");
            Check(map.SourceFrame(0,0)==30 && map.SourceFrame(0,1.0)==45 &&
                map.SourceFrame(2,map.Start[2]+0.5)==45 && map.SourceFrame(2,map.Length)==134 &&
                map.SourceFrame(1,0)==0 && map.SourceFrame(0,map.Length)==89,
                "scrubbing maps speed, trim and end boundaries back to source frames");
            Check(Enumerable.Range(0,project.Clips.Length).All(i=>{
                var piece=project.Clips[i];
                return Enumerable.Range(piece.In,piece.Out-piece.In).All(f=>map.SourceFrame(i,map.ProjectTime(i,f))==f);
            }),"source to assembly frame roundtrip");
            var snapshot=project.Clips.Select(piece=>piece.Copy()).ToArray();
            var preview=MontageMap.CutPreview(project,0,"circleopen",0.75);
            Check(preview.Clips.Length==2 && preview.Clips[0].Out==a.Out && preview.Clips[0].In>a.In &&
                preview.Clips[0].Speed==a.Speed && preview.Clips[1].Media.IsBlank &&
                preview.Clips[0].Transition=="circleopen" && preview.Clips[1].Transition==null &&
                preview.Overlap(0)==0.5 && preview.Length<project.Length && map.Matches(snapshot,0,30),
                "preset preview uses only the join and never mutates the project");
            snapshot[0].Transition="fadeblack";
            Check(!map.Matches(snapshot,0,30) && !map.Matches(project.Clips,24,30),
                "timeline cache invalidates on preset and output FPS changes");
            var sample=Render(preview,dir,"transition-sample");
            Check(sample.Count==Math.Round(preview.Length*30) && sample.Audio,"render audition matches the assembly clock");
            var single=new MontageMap(new Export{Clips=new[]{a},Width=320,Height=180,ProjectFps=30});
            Check(single.Join.Length==0 && single.Length==4 && single.Locate(single.Length)==0,"single clip has no join");
            var shortClip=new Clip(silent){Transition="fade"};
            var adjacent=new Export{Width=320,Height=180,ProjectFps=30,Clips=new[]{shortClip,gap},Mode=Mode.Exact};
            shortClip.Set(0,1);
            Check(new MontageMap(adjacent).ShortCut==0 && adjacent.Overlap(0)==0,"flag a transition with no available overlap");
            shortClip.Set(0,2);
            Check(new MontageMap(adjacent).ShortCut==0 && Math.Abs(adjacent.Overlap(0)-1.0/30)<0.00001,
                "flag a transition with only one overlapping frame");
            shortClip.Set(0,4);
            Check(new MontageMap(adjacent).ShortCut==-1,"two overlapping frames can show a transition");
            shortClip.Set(0,1);shortClip.Transition=null;
            Check(new MontageMap(adjacent).ShortCut==-1,"deliberate hard cuts have no warning");
            for(int i=0;i<2;i++) {
                bool caught=false;
                try {MontageMap.CutPreview(project,i==0?-1:2,"fade",0.5);}
                catch(ArgumentOutOfRangeException){caught=true;}
                Check(caught,"reject invalid join "+i);
            }
            project.Fps=60000.0/1001;
            var fractional=new MontageMap(project);
            var playback=MontagePreview.ForPreview(project);
            var output=Render(project,dir,"assembly-frac");
            Check(Math.Abs(fractional.Length-playback.Length)<0.00001 &&
                Math.Abs(output.Duration-playback.Length)<1/project.Fps &&
                output.Count==Math.Round(fractional.Length*project.Fps),
                "fractional-rate assembly, player and export agree");
        }
    }
}
