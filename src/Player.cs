using System;
using System.IO;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;

namespace Light {
    // All mpv objects are owned by the UI thread. Commands are queued to avoid blocking a drag.
    internal partial class Player : HwndHost {
        const string Dll = "libmpv-2.dll";
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr mpv_create();
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int mpv_initialize(IntPtr p);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern void mpv_terminate_destroy(IntPtr p);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int mpv_set_option_string(IntPtr p,string k,string v);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int mpv_command_async(IntPtr p,ulong id,IntPtr[] cmd);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern int mpv_get_property(IntPtr p,string key,int format,ref double value);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr mpv_wait_event(IntPtr p,double timeout);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex,string cls,string text,int style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr inst,IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        IntPtr ctx;
        public bool Ready;
        public string Error;
        public Action LoadedFile;
        protected override HandleRef BuildWindowCore(HandleRef parent) {
            var hwnd=CreateWindowEx(0,"static","",0x50000004,0,0,1,1,parent.Handle,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
            try {
                ctx=mpv_create();
                if(ctx==IntPtr.Zero) throw new Exception("libmpv");
                Option("wid",hwnd.ToInt64().ToString()); Option("vo","gpu"); Option("gpu-api","d3d11");
                Option("config","no"); Option("hwdec","auto-copy"); Option("keep-open","always");
                Option("pause","yes"); Option("idle","yes"); Option("input-default-bindings","no");
                Option("audio-file-auto","no"); Option("sub-auto","no"); Option("osc","no"); Option("osd-level","0");
                Option("hr-seek","yes"); Option("volume-max","100"); Option("audio-display","no");
                if(mpv_initialize(ctx)<0) throw new Exception("mpv_initialize");
            } catch(Exception e){Error=e.Message;}
            return new HandleRef(this,hwnd);
        }
        void Option(string key,string value) {mpv_set_option_string(ctx,key,value);}
        protected override void DestroyWindowCore(HandleRef handle) {
            if(ctx!=IntPtr.Zero) {mpv_terminate_destroy(ctx);ctx=IntPtr.Zero;}
            DestroyWindow(handle.Handle);
        }
        void Send(params string[] args){
            if(ctx==IntPtr.Zero || Error!=null)return;
            var cmd=new IntPtr[args.Length+1];
            try {
                for(int i=0;i<args.Length;i++){
                    var bytes=Encoding.UTF8.GetBytes(args[i]+"\0");
                    cmd[i]=Marshal.AllocHGlobal(bytes.Length);
                    Marshal.Copy(bytes,0,cmd[i],bytes.Length);
                }
                mpv_command_async(ctx,0,cmd);
            } finally {foreach(var p in cmd) if(p!=IntPtr.Zero) Marshal.FreeHGlobal(p);}
        }
        public void Open(Source m) {Ready=false;Pause(true);Send("loadfile",m.File,"replace","-1",m.Audio?"aid=1":"aid=no");}
        public void Pause(bool pause){Send("set","pause",pause?"yes":"no");}
        public void Volume(double vol) {Send("set","volume",Tools.N(vol));}
        public void SetEdit(double speed,string effect) {
            Send("set","speed",Tools.N(speed));
            Send("vf","set",string.IsNullOrEmpty(effect)?"":"lavfi=["+effect+"]");
        }
        public void Seek(double t){Send("seek",Tools.N(t),"absolute+exact");}
        public double Tick() {
            if(ctx==IntPtr.Zero || Error!=null)return -1;
            for(int i=0;i<100;i++){
                var ev=mpv_wait_event(ctx,0);
                int type=Marshal.ReadInt32(ev);
                if(type==0) break;
                if(type==8){Ready=true;if(LoadedFile!=null) LoadedFile();}
                if(type==7 && Marshal.ReadInt32(Marshal.ReadIntPtr(ev,16))==4) return -2;
            }
            double seconds=0;
            return Ready && mpv_get_property(ctx,"time-pos",5,ref seconds)>=0 ? seconds : -1;
        }
    }

    internal sealed class Strip {
        public BitmapImage Frames,Wave;
        static BitmapImage Read(string path) {
            if(!File.Exists(path))return null;
            var img=new BitmapImage();
            using(var f=File.OpenRead(path)){
                img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.StreamSource=f;img.EndInit();
            }
            img.Freeze();return img;
        }
        public static Strip Generate(Source src,CancellationToken cancel) {
            string d=Tools.Temp();
            var strip=new Strip();
            try {
                string args="-v error -nostdin -threads 4 -protocol_whitelist file -i "+Tools.Quote(src.File)+" ";
                string frames=Path.Combine(d,"frames.jpg"),wave=Path.Combine(d,"wave.png");
                try{
                    int count=Math.Max(1,Math.Min(18,src.Count));
                    Tools.Run("ffmpeg",args+"-an -vf \"fps="+Tools.N(count/src.Duration)+":round=up,scale=160:90:force_original_aspect_ratio=increase,crop=160:90,tile="+count+"x1\" -frames:v 1 -q:v 3 "+Tools.Quote(frames),cancel);
                    strip.Frames=Read(frames);
                }catch(IOException){}
                if(src.Audio)try {
                    Tools.Run("ffmpeg",args+"-filter_complex \"[0:a:0]aresample=8000,showwavespic=s=1800x44:colors=0xdce9f5:scale=sqrt:filter=peak,format=rgba[w]\" -map \"[w]\" -frames:v 1 "+Tools.Quote(wave),cancel);
                    strip.Wave=Read(wave);
                }catch(IOException){}
                return strip;
            } finally {Tools.Clean(d);}
        }
    }
}
