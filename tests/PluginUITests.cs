using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Light {
    internal partial class Player {
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern IntPtr mpv_get_property_osd_string(IntPtr p,string name);
        [DllImport(Dll, CallingConvention=CallingConvention.Cdecl)] static extern void mpv_free(IntPtr p);
        public string ReadState(string name) {
            var ptr=mpv_get_property_osd_string(ctx,name);
            if(ptr==IntPtr.Zero)return "";
            try{return Marshal.PtrToStringAnsi(ptr);}
            finally{mpv_free(ptr);}
        }
    }

    internal partial class Editor {
        async Task VerifyPluginUI() {
            SkipSave=true;
            var inspect=Window.Dispatcher.BeginInvoke(new Action(()=>{
                var manager=Window.OwnedWindows[0];
                Capture(manager,"plugins");
                manager.Close();
            }),DispatcherPriority.ApplicationIdle);
            ManagePlugins();
            await inspect;
            foreach(var effect in plugins.Effects) {
                SetEffect(effect.Value);
                var name=effect.Value.Split('=')[0];
                await WaitFor(()=>video.ReadState("vf").Contains(name),"player filter "+name);
            }
            SetEffect(null);SetSpeed(0.5);
            await WaitFor(()=>video.ReadState("speed").Contains("0.5"),"player speed");
            SetEffect("hue=s=0");
            AddBlack();
            ResizeBlack(1.5);
            if(!current.Media.IsBlank || current.Length!=1.5)throw new Exception("Resize black");
            Play(false);
            await WaitFor(()=>current.Cursor>=4,"play black clip");
            Pause();SetTransition(0,"fade");
            if(Project().Length!=5)throw new Exception("Montage duration");
            Capture(Window,"blank");
            Select(clips[0]);
            await WaitFor(()=>video.Ready && video.ReadState("vf").Contains("hue"),"reopen source with edit");
            Capture(Window,"montage");
            var watch=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
            int ticks=0;
            bool ready=false;
            watch.Tick+=(o,e)=>{
                if(Window.OwnedWindows.Count==0)return;
                var w=Window.OwnedWindows[0];
                var controls=(StackPanel)w.FindName("Controls");
                ready=controls.Visibility==Visibility.Visible && ((TextBlock)w.FindName("Position")).Text!="00:00.000";
                if(ready || ++ticks>180) {
                    watch.Stop();
                    Capture(w,"review");
                    w.Close();
                }
            };
            watch.Start();
            try{Preview();}finally{watch.Stop();}
            if(!ready)throw new Exception("Preview did not play");
            Console.WriteLine("OK mixed preview rendered, played and closed");
            Undo();Undo();Undo();
            if(clips.Count!=1 || !current.Media.Audio || current.Speed!=0.5)throw new Exception("Undo montage");
            var fresh=new Editor{SkipSave=true};
            fresh.Window.ShowActivated=false;fresh.Window.ShowInTaskbar=false;
            fresh.Window.Show();
            try {
                fresh.AddBlack();
                fresh.ResizeBlack(5);
                if(fresh.Project().Length!=5 || fresh.Project().CanCopy)throw new Exception("Black only");
                fresh.Play(false);
                await WaitFor(()=>fresh.current.Cursor>=3,"standalone black playback");
                fresh.Pause();
                var dialog=new ExportDialog(fresh.Window,fresh.Project());
                var close=fresh.Window.Dispatcher.BeginInvoke(new Action(()=>{
                    var export=fresh.Window.OwnedWindows[0];
                    if(((CheckBox)export.FindName("Audio")).IsEnabled)throw new Exception("Black audio");
                    export.Close();
                }),DispatcherPriority.ApplicationIdle);
                dialog.Show();
                await close;
            }finally{fresh.Window.Close();}
        }
    }
}
