using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Light {
    internal sealed class MontagePreview {
        readonly Window view=(Window)Ui.Resource("MontagePreview");
        readonly CancellationTokenSource stop=new CancellationTokenSource();
        readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(30)};
        readonly Slider scrub;
        readonly Export preview;
        Player player;
        Source media;
        Task<Source> rendering;
        string folder;
        int frame;
        bool updating, playing, looping, muted;
        DateTime waitUntil;

        T Find<T>(string name) where T:class {return (T)view.FindName(name);}
        Button Button(string name) {return Find<Button>(name);}

        // Keep the project cadence and aspect ratio. Only reduce the pixel count for playback.
        internal static Export ForPreview(Export job) {
            double scale=Math.Min(1,Math.Min(960.0/job.Width,540.0/job.Height));
            return new Export {
                Clips=job.Clips,Audio=job.Audio,Fps=job.Fps,ProjectFps=job.ProjectFps,Mode=Mode.Exact,
                Width=Math.Max(2,2*(int)Math.Round(job.Width*scale/2)),
                Height=Math.Max(2,2*(int)Math.Round(job.Height*scale/2))
            };
        }

        public static void Show(Window owner,Export job) {
            var dialog=new MontagePreview(owner,job);
            try {dialog.view.ShowDialog();}
            finally {dialog.Cleanup();}
        }

        MontagePreview(Window owner,Export job) {
            preview=ForPreview(job);
            view.Owner=owner;
            Ui.Chrome(view);
            view.Width=Math.Min(view.Width,SystemParameters.WorkArea.Width-24);
            view.Height=Math.Min(view.Height,SystemParameters.WorkArea.Height-24);
            scrub=Find<Slider>("Scrub");
            scrub.ValueChanged+=(o,e)=>{
                if(!updating && Ready)Seek(media.Nearest(e.NewValue));
            };
            Find<TextBlock>("Dimensions").Text=preview.Width+" × "+preview.Height;
            Find<Grid>("Heading").MouseLeftButtonDown+=(o,e)=>view.DragMove();
            Button("Close").Click+=(o,e)=>view.Close();
            Button("Cancel").Click+=(o,e)=>view.Close();
            Button("Play").Click+=(o,e)=>Toggle();
            Button("Previous").Click+=(o,e)=>Seek(frame-1);
            Button("Next").Click+=(o,e)=>Seek(frame+1);
            Button("Mute").Click+=(o,e)=>Sound(!muted);
            Button("Loop").Click+=(o,e)=>Repeat();
            timer.Tick+=(o,e)=>Tick();
            view.PreviewKeyDown+=KeyDown;
            view.Loaded+=(o,e)=>Prepare();
            view.Closing+=(o,e)=>{
                if(rendering==null || rendering.IsCompleted)return;
                e.Cancel=true;
                stop.Cancel();
                Button("Cancel").IsEnabled=false;
                Find<TextBlock>("Status").Text=Ui.T("Отмена…","Cancelling…");
            };
        }

        async void Prepare() {
            try {
                folder=Tools.Temp();
                var token=stop.Token;
                string path=Path.Combine(folder,"preview.mp4");
                var progress=new Progress<double>(p=>{
                    if(stop.IsCancellationRequested || rendering==null || rendering.IsCompleted)return;
                    var bar=Find<ProgressBar>("Progress");
                    bar.IsIndeterminate=false;
                    bar.Value=p;
                    Find<TextBlock>("Status").Text=Ui.T("Подготовка видео   ","Preparing preview   ")+Math.Floor(100*p)+"%";
                });
                rendering=Task.Run(()=>{
                    preview.Save(path,token,((IProgress<double>)progress).Report);
                    return Source.Open(path,token);
                });
                media=await rendering;
                if(stop.IsCancellationRequested)return;
                scrub.Maximum=media.Duration;
                Find<TextBlock>("Duration").Text=" / "+Timeline.Clock(media.Duration);
                player=new Player();
                Find<Grid>("Stage").Children.Add(player);
                view.UpdateLayout();
                if(player.Error!=null)throw new InvalidOperationException(player.Error);
                Find<StackPanel>("Loading").Visibility=Visibility.Collapsed;
                player.LoadedFile=StartPlayback;
                player.Open(media);
                waitUntil=DateTime.UtcNow.AddSeconds(12);
                timer.Start();
            } catch(OperationCanceledException) {
                if(!stop.IsCancellationRequested)Fail(null);
            } catch(Exception e) {
                if(!stop.IsCancellationRequested)Fail(e.Message);
            } finally {
                if(stop.IsCancellationRequested && view.IsVisible)view.Close();
            }
        }

        void Fail(string message) {
            ReleasePlayer();
            Find<StackPanel>("Loading").Visibility=Visibility.Visible;
            Find<StackPanel>("Controls").Visibility=Visibility.Hidden;
            Find<TextBlock>("Status").Text=Ui.T("Не удалось открыть просмотр","Preview unavailable");
            Find<ProgressBar>("Progress").Visibility=Visibility.Collapsed;
            Button("Cancel").Content=Ui.T("Закрыть","Close");
            if(string.IsNullOrEmpty(message))return;
            var error=Find<TextBlock>("Details");
            error.Text=message.Substring(0,Math.Min(190,message.Length));
            error.Visibility=Visibility.Visible;
        }

        void ReleasePlayer() {
            timer.Stop();
            if(player==null)return;
            player.Pause(true);
            player.Dispose();
            Find<Grid>("Stage").Children.Remove(player);
            player=null;
        }

        void Cleanup() {
            stop.Cancel();
            ReleasePlayer();
            // Closing the owner can bypass the modal window's Closing event.
            if(rendering!=null && !rendering.IsCompleted) {
                rendering.ContinueWith(t=>CleanFiles(),TaskScheduler.Default);
            } else CleanFiles();
        }

        void CleanFiles() {
            if(folder!=null)Tools.Clean(folder);
            stop.Dispose();
        }

        bool Ready {get {return player!=null && player.Ready;}}
        void StartPlayback() {
            Find<StackPanel>("Controls").Visibility=Visibility.Visible;
            Button("Mute").IsEnabled=media.Audio;
            Sound(!media.Audio || Ui.Settings.Volume==0);
            SetPlaying(true);
        }

        void Sound(bool silence) {
            muted=silence;
            double volume=Ui.Settings.Volume;
            player.Volume(silence?0:volume>0?volume:65);
            Button("Mute").Content=muted?"\uE74F":"\uE767";
        }

        void Repeat() {
            looping=!looping;
            Button("Loop").Foreground=looping?(Brush)view.FindResource("Sky"):Brushes.White;
            Button("Loop").Content=(looping?"✓  ":"")+Ui.T("Повтор","Loop");
        }

        void SetPlaying(bool play) {
            playing=play;
            player.Pause(!play);
            Button("Play").Content=play?"\uE769":"\uE768";
            if(play)waitUntil=DateTime.UtcNow.AddMilliseconds(90);
        }

        void Toggle() {
            if(!playing && frame>=media.Count-1)Seek(0);
            SetPlaying(!playing);
        }

        void Position(int index) {
            frame=Math.Max(0,Math.Min(media.Count-1,index));
            updating=true;
            scrub.Value=media.Times[frame];
            updating=false;
            Find<TextBlock>("Position").Text=Timeline.Clock(media.Times[frame]);
        }

        void Seek(int index) {
            if(playing)SetPlaying(false);
            Position(index);
            player.Seek(media.Times[frame]);
        }

        void Tick() {
            double t=player.Tick();
            if(t==-2 || (!Ready && DateTime.UtcNow>=waitUntil)){Fail(null);return;}
            if(!playing || t<0 || DateTime.UtcNow<waitUntil)return;
            Position(media.Floor(t+0.00005));
            if(frame<media.Count-1)return;
            if(looping) {Seek(0);SetPlaying(true);}
            else SetPlaying(false);
        }

        void KeyDown(object sender,KeyEventArgs e) {
            if(e.Key==Key.Escape){e.Handled=true;view.Close();return;}
            if(!Ready)return;
            e.Handled=true;
            switch(e.Key) {
                case Key.Space:if(!e.IsRepeat)Toggle();break;
                case Key.Left:Seek(frame-1);break;
                case Key.Right:Seek(frame+1);break;
                case Key.Home:Seek(0);break;
                case Key.End:Seek(media.Count-1);break;
                case Key.L:if(!e.IsRepeat)Repeat();break;
                case Key.M:if(media.Audio && !e.IsRepeat)Sound(!muted);break;
                default:e.Handled=false;break;
            }
        }
    }
}
