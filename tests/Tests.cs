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
                var c=new Clip(m);
                c.Set(21,51);c.Slide(4.7,c.Length);
                Check(c.In==120 && c.Out==150,"move selection, clamp to end");
                c.Set(-1,0);Check(c.In==0 && c.Out==1,"one-frame minimum");
                Check(m.Nearest(2.01)==60 && m.KeyBefore(2.44)==2,"seek and sync frame");
                var other=Source.Open(Make(Path.Combine(dir,"ролик 2.mp4"),false),None);
                Check(!other.Audio,"silent clip");
                foreach(var f in Directory.GetFiles(".","*.mp4").Take(1)){
                    var local=Source.Open(f,None);
                    Console.WriteLine("Sample: {0}x{1} / {2} frames / {3} keys, {4}s",local.Width,local.Height,local.Count,local.Keys.Length,local.Duration);
                    Check(local.Times.All(t=>local.Times[local.Nearest(t)]==t),"sample timestamp roundtrip");
                }
                return 0;
            } catch(Exception e) {Console.WriteLine(e);return 1;}
            finally {Tools.Clean(dir);}
        }
    }
}
