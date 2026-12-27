using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Light {
    internal partial class Editor {
        readonly System.Diagnostics.Stopwatch blankClock=new System.Diagnostics.Stopwatch();
        double blankStart;
        void Pause() {
            if(video!=null)video.Pause(true);
            playing=false;review=false;B("Play").Content="\uE768";
        }
        void Play(bool selected) {
            if(!current.Media.IsBlank && !video.Ready)return;
            if(playing){Pause();return;}
            if(selected)Seek(current.In);
            else if(current.Cursor>=current.Media.Count-1)Seek(0);
            waitUntil=DateTime.UtcNow.AddMilliseconds(120);
            playing=true;review=selected;
            B("Play").Content="\uE769";
            if(current.Media.IsBlank){blankStart=current.Position;blankClock.Restart();waitUntil=DateTime.MinValue;}
            else video.Pause(false);
        }
        void Tick(){
            var m=current.Media;
            double t=m.IsBlank?blankStart+blankClock.Elapsed.TotalSeconds*current.Speed:video.Tick();
            if(t==-2){Pause();Ui.Error(Window,new Exception(T("Не удалось воспроизвести файл.","Cannot play this file.")));return;}
            if(!playing || t<0 || DateTime.UtcNow<waitUntil)return;
            t-=m.VideoOffset;
            if(review && t>=current.End-0.001){Seek(current.Out-1);return;}
            current.Cursor=Math.Min(m.Count-1,m.Floor(t+0.00005));
            if(current.Cursor==m.Count-1)Pause();
            Position();
        }
        void Position() {
            Find<TextBlock>("Position").Text=Timeline.Clock(current.Position);
            timeline.Follow();
            UpdateAssembly();
        }
        void Seek(int frame) {
            if(playing)Pause();
            current.Cursor=Math.Max(0,Math.Min(frame,current.Media.Count-1));
            if(!current.Media.IsBlank && video.Ready)video.Seek(current.Position+current.Media.VideoOffset);
            Update();
        }
        void Update(){
            if(current==null)return;
            Position();
            RefreshPluginControls();
            Find<TextBlock>("Total").Text=" / "+Timeline.Clock(current.Media.Duration);
            SetField("Start",current.Start);SetField("End",current.End);SetField("Length",current.Length);
            B("Size").Content=width+" × "+height+"   ⌄";
            B("Rate").Content="FPS   "+(fps==0?T("Авто","Auto"):Math.Round(fps,2).ToString(Tools.Inv))+"   ⌄";
            B("Rate").ToolTip=first.Fps.ToString("0.##",Tools.Inv)+" FPS "+T("в среднем","average");
            if(current.Media.IsBlank){
                Find<FrameworkElement>("BlackFrame").Width=width;
                Find<FrameworkElement>("BlackFrame").Height=height;
            }
            Find<TextBlock>("Info").Text=clips.Count>1 || current.Speed!=1?T("Итого  ","Total  ")+Timeline.Clock(Project().Length):
                current.Media.IsBlank?T("Без звука","Silent"):"";
            B("Undo").IsEnabled=undo.Count>0;
        }
        void SetField(string name,double value){
            var b=Find<TextBox>(name);
            if(!b.IsKeyboardFocused)b.Text=Timeline.Clock(value);
        }
        void Edit(TextBox box){
            var value=box.Text.Trim().Replace(',','.');
            var old=box.Name=="Start"?current.Start:box.Name=="End"?current.End:current.Length;
            if(value==Timeline.Clock(old))return;
            double n=0;
            foreach(string part in value.Split(':')){
                double x;
                if(!double.TryParse(part,System.Globalization.NumberStyles.AllowDecimalPoint,Tools.Inv,out x) || x<0 || double.IsNaN(x) || double.IsInfinity(x)) {Update();return;}
                n=n*60+x;
            }
            var m=current.Media;
            if(box.Name=="Length" && (n<=0 || (m.IsBlank && n>600))){
                Update();
                if(n>600)MessageBox.Show(Window,T("Длительность чёрного фрагмента — до 600 секунд.","Black clips can be up to 600 seconds long."),"Light Video Editor");
                return;
            }
            Remember();
            if(m.IsBlank && box.Name=="Length"){ResizeBlack(n);return;}
            int k=m.Nearest(n);
            if(box.Name=="Length")current.Slide(current.Start,Math.Min(m.Duration,n));
            if(box.Name=="Start")current.Set(Math.Min(k,current.Out-1),current.Out);
            if(box.Name=="End")current.Set(current.In,k);
            Seek(box.Name=="Start"?current.In:current.Out-1);
        }
        void KeyDown(object sender,KeyEventArgs e){
            if(busy){
                if(e.Key==Key.Escape && import!=null){e.Handled=true;import.Cancel();}
                return;
            }
            if(Keyboard.Modifiers==ModifierKeys.Control && (e.Key==Key.O || e.Key==Key.R || e.Key==Key.N)){
                e.Handled=true;
                if(e.IsRepeat)return;
                Keyboard.ClearFocus();
                if(e.Key==Key.N)NewWindow();else Pick(e.Key==Key.R);
                return;
            }
            var box=Keyboard.FocusedElement as TextBox;
            if(box!=null) {
                if(e.Key==Key.Escape || e.Key==Key.Enter){
                    if(e.Key==Key.Escape)box.Text=Timeline.Clock(box.Name=="Start"?current.Start:box.Name=="End"?current.End:current.Length);
                    Keyboard.ClearFocus();e.Handled=true;
                }
                return;
            }
            if(current==null)return;
            e.Handled=true;
            switch(e.Key) {
                case Key.Left:Seek(current.Cursor-1);break;
                case Key.Right:Seek(current.Cursor+1);break;
                case Key.Enter:if(!e.IsRepeat)Pin();break;
                case Key.Space:
                    if(e.IsRepeat)break;
                    if(Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){
                        if(clips.Count>1)PreviewCut();
                    }
                    else if(Keyboard.Modifiers==ModifierKeys.Control)Preview();
                    else Play(Keyboard.Modifiers==ModifierKeys.Shift);
                    break;
                case Key.I:Remember();current.Set(current.Cursor,current.Out);Update();break;
                case Key.O:Remember();current.Set(Math.Min(current.In,current.Cursor),current.Cursor+1);Update();break;
                case Key.F11:Full();break;
                case Key.Escape:if(fullscreen)Full();break;
                case Key.Z:if(Keyboard.Modifiers==ModifierKeys.Control)Undo();break;
                case Key.E:if(Keyboard.Modifiers==ModifierKeys.Control)Save();break;
                default:e.Handled=false;break;
            }
        }
        Export Project(){
            return new Export{Clips=clips.Select(c=>c.Copy()).ToArray(),Width=width,Height=height,Fps=fps,ProjectFps=first.Fps,Audio=prefs.Audio,Megabytes=prefs.Limit};
        }
        void Preview(){
            PlayAssembly();
        }
        void Save(){
            Pause();
            new ExportDialog(Window,Project()).Show();
        }
    }
}
