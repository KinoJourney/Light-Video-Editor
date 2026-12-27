using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace Light {
    class Tests {
        static void Check(bool ok,string name) { if (!ok) throw new Exception(name); Console.WriteLine("OK "+name); }
        static readonly CancellationToken None = CancellationToken.None;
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
                    }
                }
                return 0;
            } catch(Exception e) {Console.WriteLine(e);return 1;}
            finally {Tools.Clean(dir);}
        }
    }
}
