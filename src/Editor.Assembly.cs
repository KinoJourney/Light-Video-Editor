using System;
using System.Linq;
using System.Windows.Controls;

namespace Light {
    internal partial class Editor {
        readonly MontageTrack assembly=new MontageTrack();
        double cue=-1;
        int cueIndex, cueFrame;

        void InitAssembly() {
            Find<Grid>("AssemblyAxis").Children.Add(assembly);
            assembly.Seek=ScrubAssembly;
            assembly.Play=seconds=>PlayAssembly();
            assembly.Cut=index=>WatchCut(index,clips[index].Transition,clips[index].TransitionSeconds);
            assembly.MoveClip=MoveAssembly;
            assembly.Trim=TrimAssembly;
        }

        void CloseAssembly(){
            assembly.Bind(null,null);
            cue=-1;
        }

        void UpdateAssembly() {
            if(current==null || clips.Count<2) {
                if(assembly.Map!=null)CloseAssembly();
                return;
            }
            int index=clips.IndexOf(current);
            if(index<0)return;
            var map=assembly.Map;
            if(map==null || !map.Matches(clips,fps,first.Fps)){
                map=new MontageMap(Project());
                cue=-1;
            }
            if(cueIndex!=index || cueFrame!=current.Cursor)cue=-1;
            assembly.Bind(map,strips);
            double t=cue>=0?cue:map.ProjectTime(index,current.Cursor);
            assembly.Position(index,t);
            Find<TextBlock>("AssemblyTime").Text=Timeline.Clock(t)+" / "+Timeline.Clock(map.Length);
        }

        void ScrubAssembly(double seconds) {
            if(busy || assembly.Map==null)return;
            int i=assembly.Map.Locate(seconds);
            int frame=assembly.Map.SourceFrame(i,seconds);
            if(current!=clips[i])Select(clips[i]);
            cue=seconds;cueIndex=i;cueFrame=frame;
            Seek(frame);
        }

        void MoveAssembly(int from,int to) {
            if(busy || from==to)return;
            Pause();Remember();
            var item=clips[from];
            clips.RemoveAt(from);clips.Insert(to,item);
            Select(item);
        }

        void TrimAssembly(int index,bool left,double delta) {
            if(busy || clips[index]!=current)return;
            double t=(left?current.Start:current.End)+delta*current.Speed;
            int frame=current.Media.Nearest(t);
            int start=left?Math.Min(current.Out-1,frame):current.In;
            int end=left?current.Out:Math.Max(current.In+1,frame);
            if(current.In==start && current.Out==end)return;
            Remember();current.Set(start,end);
            Seek(left?start:end-1);
        }

        void PlayAssembly(){
            if(busy || current==null)return;
            Pause();
            MontagePreview.Show(Window,Project(),strips,Math.Max(0,cue));
        }

        void PreviewCut() {
            int i=CutIndex;
            if(i>=0)WatchCut(i,clips[i].Transition,clips[i].TransitionSeconds);
        }

        void PreviewCut(string transition,double seconds) {
            int i=CutIndex;
            if(i>=0)WatchCut(i,transition,seconds);
        }

        void WatchCut(int index,string transition,double seconds) {
            if(busy || index<0 || index>=clips.Count-1)return;
            Pause();
            var sample=MontageMap.CutPreview(Project(),index,transition,seconds);
            var preset=plugins.Installed.SelectMany(m=>m.Transitions).FirstOrDefault(p=>p.Value==transition);
            string name=preset==null?T("Склейка","Cut"):PresetName(preset);
            string label=(index+1)+" → "+(index+2)+"   ·   "+name;
            bool apply=clips[index].Transition!=transition;
            if(MontagePreview.Show(Window,sample,strips,0,label,apply,index) && apply)
                SetTransition(index,transition);
        }
    }
}
