using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Light {
    internal partial class Editor {
        static void Click(Button button) {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static MontageTrack TrackIn(Window view) {
            var axis=(Grid)view.FindName("AssemblyAxis");
            return axis.Children.OfType<MontageTrack>().Single();
        }

        // Exercise the real popup row, including its binding to the active cut.
        static Button FindPreview(DependencyObject node,string name) {
            var b=node as Button;
            if(b!=null && b.Name==name)return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++) {
                var hit=FindPreview(VisualTreeHelper.GetChild(node,i),name);
                if(hit!=null)return hit;
            }
            return null;
        }
        void Audition(string transition) {
            int index=Array.FindIndex(plugins.Transitions.ToArray(),item=>item.Value==transition);
            if(index<0)throw new Exception("Test transition missing");
            Click(B("Transition"));
            foreach(PresentationSource source in PresentationSource.CurrentSources) {
                var root=source.RootVisual;
                if(root==null || root is Window)continue;
                var panel=root as UIElement;
                if(panel!=null)panel.UpdateLayout();
                var button=FindPreview(root,"PreviewPreset"+(index+1));
                if(button!=null){Click(button);return;}
            }
            throw new Exception("Preview button missing in transition menu");
        }

        // Poll while ShowDialog is running its dispatcher. Never leave a failed preview open.
        void InspectPreview(Action open,Action<Window> inspect,bool duringLoad=false,Func<Window,bool> ready=null) {
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(duringLoad?10:50)};
            var deadline=DateTime.UtcNow.AddSeconds(25);
            bool seen=false;
            Exception failure=null;
            timer.Tick+=(o,e)=>{
                if(Window.OwnedWindows.Count==0)return;
                var view=Window.OwnedWindows[0];
                try {
                    if(!duringLoad && (!((StackPanel)view.FindName("Controls")).IsVisible ||
                        (ready!=null && !ready(view)))) {
                        if(DateTime.UtcNow>=deadline || ((TextBlock)view.FindName("Details")).IsVisible)
                            throw new Exception("Preview did not load");
                        return;
                    }
                    timer.Stop();
                    seen=true;
                    view.UpdateLayout();
                    inspect(view);
                }catch(Exception error){failure=error;}
                finally {
                    if(seen || failure!=null) {
                        timer.Stop();
                        if(view.IsVisible)view.Close();
                    }
                }
            };
            timer.Start();
            try{open();}finally{timer.Stop();}
            if(failure!=null)throw failure;
            if(!seen || Window.OwnedWindows.Count!=0)throw new Exception("Modal preview did not open and close");
        }

        void CaptureAssembly(string language) {
            var w=Window;
            double normalWidth=w.Width,normalHeight=w.Height;
            try {
                Capture(w,"assembly-"+language);
                w.Width=w.MinWidth;w.Height=w.MinHeight;
                Capture(w,"assembly-min-"+language);
                var axis=Find<Grid>("AssemblyAxis");
                AssertUI(axis.IsVisible && axis.ActualWidth>0 && axis.ActualHeight>0 &&
                    Find<Grid>("Video").ActualHeight>=100 && B("PreviewCut").IsVisible && B("PlayAssembly").IsVisible,
                    "assembly and both preview controls visible at minimum dimensions in "+language);
            }finally{w.Width=normalWidth;w.Height=normalHeight;w.UpdateLayout();}
        }

        async Task VerifyAssemblyUI() {
            var track=TrackIn(Window);
            AssertUI(track.Map.Clips.Length==3 && Math.Abs(track.Map.Length-6.5)<0.00001,
                "three edited sources on a single timeline");
            track.ScrubTo(-1);
            AssertUI(current==clips[0] && current.Cursor==30,"scrub before project start selects first in-point");
            track.ScrubTo(1);
            await WaitFor(()=>video.Ready && Math.Abs(video.Tick()-1.5)<0.02,"scrub to a slowed and trimmed source in mpv");
            await WaitFor(()=>clips.All(c=>strips[c.Media]!=null),"all three thumbnail strips ready");
            CaptureAssembly("ru");
            Ui.Settings.English=true;
            var english=TestWindow();
            try {
                english.first=first;english.width=width;english.height=height;english.fps=fps;
                english.clips.AddRange(Project().Clips);
                foreach(var c in clips)english.strips[c.Media]=strips[c.Media];
                english.Select(english.clips[0]);
                english.CaptureAssembly("en");
            }finally{english.Window.Close();Ui.Settings.English=false;}

            var before=new Snapshot(this);
            track.Trim(0,true,1);
            AssertUI(current.In==45 && current.Out==90 && track.Map.Length==5.5,
                "left trim respects slow motion and changes total length");
            Undo();
            track.Trim(0,false,-1);
            AssertUI(current.In==30 && current.Out==75 && track.Map.Length==5.5,"right trim respects slow motion");
            Undo();
            track.Trim(0,true,100);
            AssertUI(current.In==89 && current.Out==90,"dragging across the other edge leaves one source frame");
            Undo();
            track.MoveClip(0,2);
            AssertUI(current==clips[2] && current.Speed==0.5 && clips[0].Speed==2 &&
                current.Media.Pins.Contains(45) && track.Map.Clips[2].Media==current.Media,
                "move a clip together with its edits and pins");
            Undo();
            AssertUI(before.Same(this),"undo all assembly trims and reorder");
            track.ScrubTo(4.5);
            await WaitFor(()=>current==clips[1] && current.Cursor==60 && video.Ready &&
                Math.Abs(video.Tick()-2.0)<0.02,"seek into second source at double speed in mpv");
            track.ScrubTo(track.Map.Length+1);
            AssertUI(current==clips[2] && current.Cursor==24,"seek after project end selects final frame");
            InspectPreview(()=>track.ActivateAt(4.5),view=>{
                var review=TrackIn(view);
                var clock=(Slider)view.FindName("Scrub");
                AssertUI(review.Map.Clips.Length==3 && Math.Abs(clock.Value-4.5)<0.2 && clock.Maximum==6.5,
                    "double-click action starts the full montage at the chosen time");
                Click((Button)view.FindName("PreviousCut"));
                AssertUI(Math.Abs(clock.Value-track.Map.Join[0])<0.02,"jump to previous cut");
                Click((Button)view.FindName("NextCut"));
                AssertUI(Math.Abs(clock.Value-track.Map.Join[1])<0.02,"jump to next cut");
                review.ScrubTo(2);
                Click((Button)view.FindName("Next"));
                AssertUI(Math.Abs(clock.Value-2-1.0/30)<0.001,"advance an output frame after scrubbing the preview");
                review.OpenJoin(0);
                AssertUI(Math.Abs(clock.Value-track.Map.Join[0])<0.02,"marker in playback seeks within the rendered video");
                Capture(view,"assembly-review");
                view.Width=view.MinWidth;view.Height=view.MinHeight;
                Capture(view,"assembly-review-min");
            });

            var passed=new bool[3];
            InspectPreview(()=>track.ActivateAt(3.2),view=>{
                var sequence=TrackIn(view).Map.Clips;
                AssertUI(passed.All(reached=>reached) && sequence[0].Transition=="fade" && sequence[1].Transition=="wipeleft",
                    "continuous preview crosses both transitions and plays all three sources");
            },ready:view=>{
                double position=((Slider)view.FindName("Scrub")).Value;
                passed[track.Map.Locate(position)]=true;
                return position>6.05;
            });

            track.ScrubTo(1);
            before=new Snapshot(this);
            InspectPreview(()=>track.OpenJoin(1),view=>{
                var cut=TrackIn(view);
                AssertUI(cut.NumberOffset==1 && cut.Map.Clips.Length==2 && cut.Map.Clips[0].Transition=="wipeleft" &&
                    cut.Map.Clips[1].Media==clips[2].Media && ((Button)view.FindName("Loop")).Content.ToString().Contains("✓") &&
                    !((Button)view.FindName("Apply")).IsVisible,"marker loops the selected join without changing clip selection");
            });
            InspectPreview(()=>Audition("circleopen"),view=>{
                AssertUI(((Button)view.FindName("Apply")).IsVisible && TrackIn(view).Map.Clips[0].Transition=="circleopen",
                    "menu opens a different preset for audition");
                Capture(view,"transition-review");
            });
            AssertUI(before.Same(this),"closing an audition does not apply the transition");
            InspectPreview(()=>PreviewCut("fadeblack",0.5),view=>{
                AssertUI(!((Button)view.FindName("Apply")).IsVisible,"cancel preview before Apply becomes available");
            },true);
            AssertUI(before.Same(this),"cancelling a render preserves selection and undo history");
            InspectPreview(()=>Audition("circleopen"),view=>{
                var apply=(Button)view.FindName("Apply");
                if(!apply.IsVisible)throw new Exception("Missing Apply button");
                Click(apply);
            });
            AssertUI(current==clips[0] && current.Transition=="circleopen" && current.TransitionSeconds==0.5 &&
                before.SameClip(this,1) && before.SameClip(this,2),"apply the next preview to only the intended cut");
            Undo();
            AssertUI(before.Same(this),"single undo restores the original preset and source pins");
            Select(clips[2]);
            before=new Snapshot(this);
            AddBlack();
            var duration=Find<TextBox>("Length");
            duration.Text="1.5";Edit(duration);
            SetTransition(2,"fade");
            AssertUI(track.Map.Clips.Length==4 && track.Map.Clips[3].Media.IsBlank &&
                Math.Abs(track.Map.Length-7.5)<0.0001,"fourth black clip and third transition included in assembly");
            InspectPreview(PreviewCut,view=>{
                var cut=TrackIn(view);
                AssertUI(cut.NumberOffset==2 && cut.Map.Clips[1].Media.IsBlank &&
                    !((Button)view.FindName("Mute")).IsEnabled,"preview from last clip loops the join into silent black");
            });
            Undo();Undo();Undo();
            AssertUI(before.Same(this) && track.Map.Clips.Length==3,"undo black insertion, its duration and its transition");
            track.Trim(2,true,100);
            InspectPreview(PreviewCut,view=>{
                var warning=(TextBlock)view.FindName("ShortOverlap");
                AssertUI(warning.IsVisible && warning.Text.StartsWith("2 → 3"),
                    "one-frame source shows a warning with the actual pair of clip numbers");
                view.Width=view.MinWidth;view.Height=view.MinHeight;
                Capture(view,"transition-short");
            });
            Undo();
            AssertUI(before.Same(this) && track.Map.ShortCut==-1,"restoring normal duration clears the warning");
        }
    }
}
