using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace Light {
    partial class Tests {
        static void Check(bool ok,string name) { if (!ok) throw new Exception(name); Console.WriteLine("OK "+name); }
        static readonly CancellationToken None = CancellationToken.None;
        static string MakeSolid(string folder,string name,string color,int seconds,int rate) {
            var file=Path.Combine(folder,name+".mp4");
            Tools.Run("ffmpeg","-v error -nostdin -f lavfi -i color=c="+color+":s=320x180:r="+rate+":d="+seconds+
                " -c:v libx264 -pix_fmt yuv420p "+Tools.Quote(file),None);
            return file;
        }
        static string Make(string name, bool audio) {
            var args="-nostdin -loglevel error -y -f lavfi -i testsrc2=size=480x270:rate=30:duration=5 ";
            if(audio) args+="-f lavfi -i anullsrc=r=48000:cl=stereo:d=5 -c:a aac ";
            Tools.Run("ffmpeg",args+"-c:v libx264 -g 30 -pix_fmt yuv420p "+Tools.Quote(name),None);
            return name;
        }
        [STAThread] static int Main() {
            Tools.Folder=Path.GetFullPath("artifacts/app");
            string dir=Tools.Temp();
            try {
                var empty=new PluginCatalog(Path.Combine(dir,"no-modules"),null);
                Check(!empty.Active.Any() && empty.Speeds.Single()==1,"editor defaults without plugins");
                File.WriteAllText(Path.Combine(dir,"broken.lve.dll"),"invalid library");
                Check(new PluginCatalog(dir,null).Errors.Count==1,"isolate invalid plugin");
                var catalog=new PluginCatalog(Path.Combine(Tools.Folder,"Plugins"),null);
                Check(!catalog.Errors.Any() && catalog.Installed.Count==5,"load five plugin DLLs");
                Check(catalog.Speeds.SequenceEqual(new[]{0.25,0.5,0.75,1,1.25,1.5,2,3,4}) && catalog.Effects.Count()==8,"speed and effect registry");
                Check(catalog.Transitions.Count()==12,"expanded transition presets");
                catalog.Disabled.Add("transition-pack");
                Check(catalog.Transitions.Count()==3,"base transitions work independently");
                catalog.Disabled.Clear();catalog.Disabled.Add("transitions");catalog.Disabled.Add("slow-motion");
                Check(!catalog.Transitions.Any() && catalog.Speeds.Min()==1,"dependent pack and slow motion disabled independently");
                catalog.Disabled.Clear();
                var blank=new Clip(Source.Black(2.5,1920,1080,30));
                Check(!blank.Media.Audio && blank.Media.IsBlank && blank.Out==75 && blank.Media.File==null,"generated black source without audio");
                var altered=blank.Copy();altered.Speed=0.5;
                Check(altered.OutputLength==5 && blank.OutputLength==2.5,"source and output durations");
                var m=Source.Open(Make(Path.Combine(dir,"video test 1.mp4"),true),None);
                Check(m.Audio && m.Width==480 && m.Height==270 && m.Count==150 && m.Keys.Length==5,"av metadata and index");
                var strip=Strip.Generate(m,None);
                Check(strip.Frames!=null && strip.Wave!=null,"timeline thumbnails and waveform");
                var c=new Clip(m);
                c.Set(21,51);c.Slide(4.7,c.Length);
                Check(c.In==120 && c.Out==150,"move selection, clamp to end");
                c.Set(-1,0);Check(c.In==0 && c.Out==1,"one-frame minimum");
                Check(m.Nearest(2.01)==60 && m.KeyBefore(2.44)==2,"seek and sync frame");
                var other=Source.Open(Make(Path.Combine(dir,"ролик 2.mp4"),false),None);
                Check(!other.Audio,"silent clip");
                if(Environment.GetEnvironmentVariable("LVE_UI")=="1")
                    Editor.Verify(m,other,MakeSolid(dir,"third","blue",1,25),MakeSolid(dir,"longer","white",6,24));
                VerifyMontage(dir,m,other,catalog);
                VerifyAssembly(dir,m,other);
                c.Set(30,90);
                var job=new Export {Clips=new[]{c},Audio=true,Width=480,Height=270,Mode=Mode.Original};
                var dest=Path.Combine(dir,"copy.mp4");
                job.Save(dest,None,null);
                var copy=Source.Open(dest,None);
                Console.WriteLine("copy: {0}s, {1} frames, {2} audio",copy.Duration,copy.Count,copy.Audio);
                Check(copy.Audio && Math.Abs(copy.Duration-2)<0.12,"original with keyframe cut");
                bool refused=false;
                try {job.Save(m.File,None,null);} catch(IOException){refused=true;}
                Check(refused,"protect original");
                var next=new Clip(other);next.Set(0,60);c.Set(91,150);
                job.Clips=new[]{c,next};job.Mode=Mode.Exact;job.Fps=24;
                dest=Path.Combine(dir,"join.mp4");
                job.Save(dest,None,null);
                var join=Source.Open(dest,None);
                Check(join.Audio && Math.Abs(join.Fps-24)<0.1 && Math.Abs(join.Duration-job.Length)<0.08,"two sources with silence, fps");
                var cancelled=new CancellationToken(true);
                dest=Path.Combine(dir,"cancel.mp4");
                try {job.Save(dest,cancelled,null);} catch(OperationCanceledException){}
                Check(!File.Exists(dest) && Directory.GetFiles(dir,".lve-*").Length==0,"cancel without partial file");
                string interleaved=Path.Combine(dir,"bframes.avi");
                Tools.Run("ffmpeg","-v error -nostdin -f lavfi -i testsrc2=size=320x180:rate=30:duration=4 -c:v mpeg4 -bf 2 "+Tools.Quote(interleaved),None);
                Check(Source.Open(interleaved,None).Count==120,"reconstruct missing AVI presentation timestamps");
                foreach(string ext in new[]{"mkv","mov","avi","webm"}){
                    string path=Path.Combine(dir,"test."+ext);
                    var codec=ext=="webm"?"libvpx-vp9 -deadline realtime -cpu-used 8":ext=="avi"?"mpeg4":"libx264";
                    Tools.Run("ffmpeg","-v error -nostdin -f lavfi -i testsrc2=size=320x240:duration=2:rate=25 -c:v "+codec+" "+Tools.Quote(path),None);
                    var media=Source.Open(path,None);
                    var section=new Clip(media);section.Set(7,32);
                    var exact=new Export{Width=320,Height=240,Mode=Mode.Exact,Clips=new[]{section}};
                    var output=path+".mp4";
                    exact.Save(output,None,null);
                    var checkedVideo=Source.Open(output,None);
                    Console.WriteLine("{0}: {1} in, {2} out, {3}s",ext,media.Count,checkedVideo.Count,checkedVideo.Duration);
                    Check(media.Count==50 && checkedVideo.Count==25 && Math.Abs(checkedVideo.Duration-1)<0.05,ext+" trimming");
                }
                foreach(var f in Directory.GetFiles(".","*.mp4").Take(1)){
                    var local=Source.Open(f,None);
                    Console.WriteLine("Sample: {0}x{1} / {2} frames / {3} keys, {4}s",local.Width,local.Height,local.Count,local.Keys.Length,local.Duration);
                    Check(local.Times.All(t=>local.Times[local.Nearest(t)]==t),"sample timestamp roundtrip");
                    if(Environment.GetEnvironmentVariable("LVE_SAMPLE")=="1") {
                        var span=new Clip(local);
                        span.Set(local.Nearest(20),local.Nearest(30));
                        job=new Export{Clips=new[]{span},Width=local.Width,Height=local.Height,Audio=true,Mode=Mode.Limited,Megabytes=20};
                        dest=Path.Combine(dir,"limited.mp4");
                        job.Save(dest,None,null);
                        var shortFile=Source.Open(dest,None);
                        long size=new FileInfo(dest).Length;
                        Console.WriteLine("{0} bytes, {1}s, {2}/{3} frames",size,shortFile.Duration,shortFile.Count,span.Out-span.In);
                        Check(size<=20000000 && shortFile.Audio==local.Audio && Math.Abs(shortFile.Duration-span.Length)<0.05 && shortFile.Count==span.Out-span.In,"target size / original timestamps");
                        if(job.CanCopy){
                            job.Mode=Mode.Original;
                            dest=Path.Combine(dir,"original.mp4");
                            job.Save(dest,None,null);
                            var original=Source.Open(dest,None);
                            Console.WriteLine("Copy starts at {0}s, duration {1}s",job.PreviousKey,original.Duration);
                            Check(original.Audio==local.Audio && original.Codec==local.Codec && Math.Abs(original.Duration-(span.End-job.PreviousKey))<0.08,"sample stream copy");
                        }
                        var tail=new Clip(local);tail.Set(local.Nearest(local.Duration-1.5),local.Count);
                        var head=new Clip(m);head.Set(0,45);
                        job=new Export{Clips=new[]{tail,head},Width=640,Height=360,Fps=30,Audio=true,Mode=Mode.Exact};
                        dest=Path.Combine(dir,"mixed.mp4");
                        job.Save(dest,None,null);
                        var mixed=Source.Open(dest,None);
                        Check(mixed.Width==640 && mixed.Height==360 && Math.Abs(mixed.Duration-job.Length)<0.07 && mixed.Audio,"sample tail + second recording head");
                        var gap=new Clip(Source.Black(1,local.Width,local.Height,local.Fps));
                        tail.Speed=0.5;tail.Effect="hue=s=0";tail.Transition="fadeblack";
                        gap.Transition="circleopen";span.Speed=2;
                        job=new Export{Clips=new[]{tail,gap,span},ProjectFps=local.Fps,Width=1280,Height=720,Audio=true,Mode=Mode.Limited,Megabytes=20};
                        var montage=Render(job,dir,"sample-montage");
                        Console.WriteLine("Mixed sample: {0}s, {1} frames, {2} bytes",montage.Duration,montage.Count,new FileInfo(montage.File).Length);
                        Check(montage.Count==(int)Math.Round(job.Length*local.Fps) && Math.Abs(montage.Duration-job.Length)<0.025 && montage.Audio==local.Audio &&
                            new FileInfo(montage.File).Length<=20000000,"sample, black, effects, speed and two transitions");
                    }
                }
                return 0;
            } catch(Exception e) {Console.WriteLine(e);return 1;}
            finally {Tools.Clean(dir);}
        }
    }
}
namespace Light {
    using System.Windows;
    using System.Windows.Threading;
    using System.Windows.Media;
    using System.Windows.Media.Imaging;
    using System.Threading.Tasks;

    internal partial class Editor {
        static void Capture(Window w,string file) {
            w.UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(w);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var output=File.Create("artifacts/"+file+".png"))png.Save(output);
        }
        static async Task WaitFor(Func<bool> ready,string action) {
            for(int i=0;i<100 && !ready();i++)await Task.Delay(100);
            if(!ready())throw new Exception(action);
            Console.WriteLine("OK "+action);
        }
        public static void Verify(Source m,Source other,string third,string replacement) {
            Exception failure=null;
            var app=new Application();
            Ui.Theme();
            var original=Ui.Settings;
            Ui.Settings=new Preferences{Folder=Path.GetDirectoryName(m.File),Volume=0};
            var edit=new Editor{SkipSave=true};
            var w=edit.Window;
            w.ShowInTaskbar=false;
            w.ShowActivated=false;
            w.Loaded+=async (o,e)=>{
                try {
                    await Task.Delay(150);
                    Capture(w,"empty");
                    await edit.ImportFiles(new[]{m.File});
                    await WaitFor(()=>edit.video!=null && edit.video.Ready,"load video in mpv");
                    edit.current.Set(30,90);edit.Seek(57);edit.Pin();
                    await WaitFor(()=>Math.Abs(edit.video.Tick()-1.9)<0.02,"mpv: frame 57");
                    edit.Seek(58);
                    await WaitFor(()=>Math.Abs(edit.video.Tick()-58.0/30)<0.01,"mpv: adjacent frame");
                    edit.Play(false);
                    await WaitFor(()=>edit.current.Cursor>62,"mpv playback");
                    edit.Pause();edit.Seek(57);
                    await WaitFor(()=>edit.strips[edit.current.Media]!=null,"strip displayed");
                    Capture(w,"editor");
                    var job=new Export{Width=m.Width,Height=m.Height,Audio=true,Clips=edit.clips.ToArray()};
                    var modal=new ExportDialog(w,job);
                    var inspect=w.Dispatcher.BeginInvoke(new Action(()=>{
                        var dialog=w.OwnedWindows[0];Capture(dialog,"export");dialog.Close();
                    }),DispatcherPriority.ApplicationIdle);
                    modal.Show();
                    await inspect;
                    await edit.VerifyPluginUI();
                    var session=TestWindow();
                    try{
                        await session.VerifyImportUI(m,other,third,replacement);
                        await session.VerifyAssemblyUI();
                    }
                    finally{session.Window.Close();}
                    Ui.Settings.English=true;
                    var english=(Window)Ui.Resource("Main");
                    if(((System.Windows.Controls.Button)english.FindName("Pick")).Content.ToString()!="Choose video")throw new Exception("Localization");
                    english.Close();
                    Console.WriteLine("OK export dialog and EN localization");
                } catch(Exception ex){failure=ex;}
                finally {Ui.Settings=original;edit.SkipSave=true;w.Close();}
            };
            app.Run(w);
            if(failure!=null)throw failure;
        }
    }
}
