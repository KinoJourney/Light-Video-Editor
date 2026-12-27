using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Light {
    internal partial class Editor {
        static void AssertUI(bool ok,string label) {
            if(!ok)throw new InvalidOperationException(label);
            Console.WriteLine("OK "+label);
        }
        // Capture the source-specific pins separately since Clip.Copy shares the Source instance.
        sealed class Snapshot {
            readonly Clip[] saved;
            readonly int[][] pins;
            readonly int selected,history,outputWidth,outputHeight;
            readonly double rate;
            readonly Source original;
            public Snapshot(Editor e) {
                saved=e.clips.Select(c=>c.Copy()).ToArray();
                pins=saved.Select(c=>c.Media.Pins.ToArray()).ToArray();
                selected=e.clips.IndexOf(e.current);
                history=e.undo.Count;
                original=e.first;
                outputWidth=e.width;outputHeight=e.height;rate=e.fps;
            }
            public bool SameClip(Editor edit,int n) {
                if(n>=edit.clips.Count)return false;
                var a=saved[n];var b=edit.clips[n];
                return a.Media==b.Media && a.In==b.In && a.Out==b.Out && a.Cursor==b.Cursor &&
                    a.Speed==b.Speed && a.Effect==b.Effect && a.Transition==b.Transition &&
                    a.TransitionSeconds==b.TransitionSeconds && pins[n].SequenceEqual(b.Media.Pins);
            }
            public bool Same(Editor e) {
                return !e.busy && original==e.first && outputWidth==e.width && outputHeight==e.height &&
                    rate==e.fps && selected==e.clips.IndexOf(e.current) && history==e.undo.Count &&
                    saved.Length==e.clips.Count && Enumerable.Range(0,saved.Length).All(i=>SameClip(e,i));
            }
        }
        static Editor TestWindow() {
            var e=new Editor{SkipSave=true};
            e.Window.ShowActivated=false;e.Window.ShowInTaskbar=false;e.Window.Show();
            return e;
        }
        async Task VerifyImportUI(Source firstFile,Source secondFile,string third,string replacement) {
            var files=new[]{firstFile.File,secondFile.File,third};
            AssertUI(await ImportFiles(files) && clips.Count==3,"open three separate sources");
            for(int i=0;i<clips.Count;i++){
                Select(clips[i]);Seek(15+i);Pin();
            }
            Select(clips[1]);SetSpeed(2);SetEffect("hflip");SetTransition(1,"wipeleft");
            Select(clips[0]);current.Set(30,90);Seek(45);Pin();
            SetSpeed(0.5);SetEffect("hue=s=0");SetTransition(0,"fade");
            await WaitFor(()=>video.Ready,"load selected source before replacement");

            var initial=new Snapshot(this);
            AssertUI(!await ImportFiles(new string[0],true) && initial.Same(this),"dismiss file selection without discarding the project");
            AssertUI(!await ImportFiles(new[]{firstFile.File},true) && initial.Same(this),"same-file replacement is a no-op");
            AssertUI(!await ImportFiles(new[]{third,replacement},true) && initial.Same(this),"reject ambiguous multi-file replacement");
            var cancelled=new CancellationToken(true);
            AssertUI(!await ImportFiles(new[]{replacement},true,cancelled) && initial.Same(this),"cancel replacement without changing clips or undo");
            using(var cancel=new CancellationTokenSource()) {
                var loading=ImportFiles(new[]{replacement},true,cancel.Token);
                AssertUI(busy && !await ImportFiles(new[]{third}),"ignore a second import while reading a replacement");
                cancel.Cancel();
                AssertUI(!await loading && initial.Same(this),"cancel during probing without changing clips or undo");
            }
            var pending=ImportFiles(new[]{replacement},true);
            Select(clips[1]);
            AssertUI(!await pending && current==clips[1] &&
                Find<System.Windows.Controls.TextBlock>("TitleText").Text==Label(current.Media),
                "discard a stale replacement and keep the new selection title");
            Select(clips[0]);
            AssertUI(initial.Same(this),"stale replacement preserves all source edits");
            var corrupt=Path.Combine(Path.GetDirectoryName(third),"invalid.mp4");
            File.WriteAllText(corrupt,"Not a media file");
            foreach(bool replace in new[]{true,false}) {
                bool failed=false;
                try {failed=!await ImportFiles(replace?new[]{corrupt}:new[]{replacement,corrupt},replace);}
                catch(IOException) {failed=true;}
                catch(InvalidDataException) {failed=true;}
                AssertUI(failed && initial.Same(this),replace?"failed replacement keeps all clips":"failed batch appends nothing");
            }
            AssertUI(await ImportFiles(new[]{replacement},true) && clips.Count==3 && current==clips[0] &&
                current.Media.File==replacement && initial.SameClip(this,1) && initial.SameClip(this,2),
                "replace only the first of three clips");
            AssertUI(current.Speed==0.5 && current.Effect=="hue=s=0" && current.Transition=="fade" &&
                current.TransitionSeconds==0.5 && current.Media.Pins.Count==0 &&
                Math.Abs(current.Start-1)<0.001 && Math.Abs(current.End-3)<0.001 && Math.Abs(current.Position-1.5)<0.001,
                "replacement preserves timing, speed and outgoing transition, without foreign pins");
            Undo();
            AssertUI(initial.Same(this),"one undo restores the old source, selection, pins, transitions and history");
            AssertUI(await ImportFiles(new[]{third},true) && current.In==0 && current.Out==current.Media.Count &&
                Find<FrameworkElement>("OutsideRange").Visibility==Visibility.Visible &&
                initial.SameClip(this,1) && initial.SameClip(this,2),"out-of-range selection resets only the target and shows a notice");
            Undo();
            AssertUI(initial.Same(this) && Find<FrameworkElement>("OutsideRange").Visibility==Visibility.Collapsed,
                "undo out-of-range replacement clears the notice");

            Select(clips[2]);
            var full=new Snapshot(this);
            AssertUI(await ImportFiles(new[]{replacement},true) && current==clips[2] &&
                current.In==0 && current.Out==current.Media.Count && current.Media.Duration>5.9 &&
                full.SameClip(this,0) && full.SameClip(this,1),"replace a full source with the entire longer source");
            Undo();
            AssertUI(full.Same(this),"restore original after full-source replacement");
            AssertUI(await ImportFiles(new[]{replacement}) && clips.Count==4 && current==clips[3] &&
                current.Media.File==replacement && full.SameClip(this,0) && full.SameClip(this,1) && full.SameClip(this,2),
                "append a fourth distinct file without changing the existing three edits");
            Undo();
            AssertUI(full.Same(this),"undo adding a fourth file");
            AssertUI(await ImportFiles(new[]{firstFile.File}) && clips.Count==4 &&
                clips[0]!=clips[3] && clips[0].Media==clips[3].Media &&
                clips[3].Media.Pins.Contains(45) && clips[3].In==0 && clips[3].Speed==1,
                "append a second edit of the same source with shared pins but independent trim");
            current.Set(1,12);
            AssertUI(full.SameClip(this,0) && full.SameClip(this,1) && full.SameClip(this,2),"editing the duplicate leaves the originals untouched");
            Undo();
            AssertUI(full.Same(this),"undo duplicate append");
            AssertUI(await ImportFiles(new[]{firstFile.File},true) && clips.Count==3 &&
                clips[2].Media==clips[0].Media && clips[2].Media.Pins.Contains(45),"replacement with already loaded source reuses its pins");
            Undo();
            AssertUI(full.Same(this),"undo source reuse");

            var independent=TestWindow();
            try {
                AssertUI(await independent.ImportFiles(new[]{firstFile.File}) && independent.clips.Count==1 &&
                    independent.current.Media!=clips[0].Media && independent.current.Media.Pins.Count==0,
                    "an independent project has its own source and pins");
                independent.Seek(27);independent.Pin();independent.AddBlack();
                AssertUI(full.Same(this),"changes to another editor keep this assembly intact");
            }finally{independent.Window.Close();}
            AssertUI(Window.IsVisible && full.Same(this),"closing a separate project leaves all three clips open");
        }
    }
}
