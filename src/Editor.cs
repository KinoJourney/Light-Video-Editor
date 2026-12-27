using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using System.Threading;
using System.Threading.Tasks;

namespace Light {
    internal partial class Editor {
        public Window Window=(Window)Ui.Resource("Main");
        readonly Timeline timeline=new Timeline();
        readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(30)};
        readonly CancellationTokenSource lifetime=new CancellationTokenSource();
        readonly Dictionary<Source,Strip> strips=new Dictionary<Source,Strip>();
        readonly SemaphoreSlim stripQueue=new SemaphoreSlim(2);
        readonly List<Clip> clips=new List<Clip>();
        readonly Stack<Action<Editor>> undo=new Stack<Action<Editor>>();
        readonly Preferences prefs=Ui.Settings;
        Player video;
        Clip current;
        Source first;
        bool playing,review,busy,fullscreen;
        WindowState saved;
        double fps,restoreVolume=65;
        int width,height;
        DateTime waitUntil;
        public bool SkipSave {get;set;}
        T Find<T>(string name) where T:class {return (T)Window.FindName(name);}
        Button B(string name){return Find<Button>(name);}
        string T(string ru,string en){return Ui.T(ru,en);}
        void On(string name,Action action){B(name).Click+=(a,b)=>action();}
        void Hide(string name,bool hide){Find<FrameworkElement>(name).Visibility=hide?Visibility.Collapsed:Visibility.Visible;}
        void VisibleData(){
            bool enabled=current!=null && !busy;
            foreach(string k in new[]{"Transport","Editing","Footer","Fragments"})Find<FrameworkElement>(k).IsEnabled=enabled;
            B("Open").IsEnabled=B("FileMenu").IsEnabled=B("Pick").IsEnabled=B("CreateBlack").IsEnabled=B("Modules").IsEnabled=B("Language").IsEnabled=!busy;
            Find<TextBlock>("OpenText").Text=current==null?T("Открыть","Open"):T("Добавить","Add");
            B("Open").ToolTip=(current==null?T("Открыть видео","Open video"):T("Добавить файлы в конец монтажа","Add files to the end of this edit"))+"   ·   Ctrl + O";
            Hide("Empty",current!=null);
            LayoutPanels();
            B("Undo").IsEnabled=undo.Count>0;
        }
        void LayoutPanels() {
            bool multi=clips.Count>1;
            Hide("Fragments",!multi || fullscreen);
            Hide("AssemblyPanel",!multi || fullscreen);
            Hide("Preview",multi);
            Hide("SourceTitle",!multi);
            Find<Grid>("Axis").Height=multi && Window.ActualHeight<755 ? 99 : 131;
            bool compact=multi && !fullscreen && Window.ActualHeight<665;
            var rows=((Grid)Find<Border>("Frame").Child).RowDefinitions;
            rows[0].Height=new GridLength(fullscreen?0:compact?37:46);
            rows[3].Height=new GridLength(compact?37:49);
            rows[5].Height=new GridLength(fullscreen?0:compact?47:59);
            Find<DockPanel>("Fragments").Height=compact?38:45;
            Find<StackPanel>("Tabs").Margin=new Thickness(12,compact?3:6,12,compact?3:6);
            Find<Border>("Editing").Padding=compact?new Thickness(6,2,6,3):new Thickness(6,7,6,11);
            Find<Grid>("AssemblyAxis").Height=compact?57:65;
            Find<Grid>("AssemblyPanel").Margin=new Thickness(0,0,0,compact?0:5);
        }
        public Editor(){
            Ui.Chrome(Window);
            Window.Width=Math.Min(Window.Width,SystemParameters.WorkArea.Width-24);
            Window.Height=Math.Min(Window.Height,SystemParameters.WorkArea.Height-20);
            Window.StateChanged+=(o,e)=>{
                var max=Window.WindowState==WindowState.Maximized;
                B("Max").Content=max?"\uE923":"\uE922";
                Find<Border>("Frame").Padding=new Thickness(max?7:0);
            };
            Find<Grid>("Header").MouseLeftButtonDown+=(o,e)=>{if(e.ClickCount==2)Maximize();else Window.DragMove();};
            On("Max",Maximize);On("Exit",()=>Window.Close());On("Min",()=>Window.WindowState=WindowState.Minimized);
            On("Open",()=>Pick());On("Pick",()=>Pick());
            On("Replace",()=>Pick(true));On("DismissRange",()=>Hide("OutsideRange",true));
            On("FileMenu",()=>{
                var options=new List<string>{T("Новое окно   ·   Ctrl + N","New window   ·   Ctrl + N")};
                if(current!=null)options.Add(T("Заменить фрагмент…   ·   Ctrl + R","Replace clip…   ·   Ctrl + R"));
                Menu("FileMenu",options.ToArray(),i=>{if(i==0)NewWindow();else Pick(true);});
            });
            Window.PreviewDragOver+=(o,e)=>{e.Effects=!busy && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            Window.Drop+=(o,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null)Import(files);};
            Find<Grid>("Axis").Children.Add(timeline);
            timeline.Remember=Remember;timeline.Seek=Seek;
            InitAssembly();
            On("PlayAssembly",PlayAssembly);On("PreviewCut",PreviewCut);
            Window.SizeChanged+=(o,e)=>LayoutPanels();
            timer.Tick+=(o,e)=>Tick();
            On("Play",()=>Play(false));On("Review",()=>Play(true));On("Previous",()=>Seek(current.Cursor-1));On("Next",()=>Seek(current.Cursor+1));
            On("Full",Full);On("Pin",Pin);On("Undo",Undo);
            var volume=Find<Slider>("Volume");
            volume.Value=prefs.Volume;
            volume.ValueChanged+=(o,e)=>{prefs.Volume=volume.Value;if(video!=null)video.Volume(prefs.Volume);Speaker();};
            Speaker();
            On("Mute",()=>{if(volume.Value>0){restoreVolume=volume.Value;volume.Value=0;}else volume.Value=restoreVolume;});
            B("Language").Content=prefs.English?"EN  ⌄":"RU  ⌄";
            On("Language",()=>Menu("Language",new[]{"Русский","English"},i=>Language(i==1)));
            On("Help",Help);
            ConnectPlugins();
            On("CreateBlack",AddBlack);
            On("Add",()=>Menu("Add",new[]{T("Из другого файла…","From another file…"),T("Чёрный экран","Black screen"),T("Из текущего видео","From this video")}.Take(current.Media.IsBlank?2:3).ToArray(),i=>{
                if(i==0)Pick();
                else if(i==1)AddBlack();
                else{Remember();var c=new Clip(current.Media);clips.Add(c);Select(c);}
            }));
            On("Remove",()=>{if(clips.Count>1){Remember();var i=clips.IndexOf(current);clips.Remove(current);Select(clips[Math.Min(i,clips.Count-1)]);}});
            On("Earlier",()=>Move(-1));On("Later",()=>Move(1));
            var tabScroll=Find<ScrollViewer>("TabsScroll");
            tabScroll.PreviewMouseWheel+=(o,e)=>{
                if(tabScroll.ScrollableWidth<=0)return;
                tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset-(e.Delta>0?180:-180));
                e.Handled=true;
            };
            On("Size",Resolution);
            On("Rate",()=>Menu("Rate",new[]{T("Авто","Auto"),"24","25","30","50","59.94","60","120"},i=>{
                fps=new double[]{0,24,25,30,50,60000.0/1001,60,120}[i];Update();
            }));
            On("Export",Save);
            On("Preview",Preview);
            foreach(string key in new[]{"Start","End","Length"}){
                var box=Find<TextBox>(key);
                box.GotKeyboardFocus+=(o,e)=>box.SelectAll();
                box.LostKeyboardFocus+=(o,e)=>{if(current!=null) Edit(box);};
            }
            Window.PreviewMouseDown+=(o,e)=>{
                var field=Keyboard.FocusedElement as TextBox;
                if(field!=null && !field.IsMouseOver)Keyboard.ClearFocus();
            };
            Window.PreviewKeyDown+=KeyDown;
            Window.Closing+=(o,e)=>{timer.Stop();lifetime.Cancel();CloseAssembly();if(!SkipSave)prefs.Save();if(video!=null)video.Dispose();};
            VisibleData();
        }
        void Speaker(){B("Mute").Content=prefs.Volume==0?"\uE74F":"\uE767";}
        void Maximize(){Window.WindowState=Window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
        void Full(){
            if(!fullscreen)saved=Window.WindowState;
            fullscreen=!fullscreen;
            foreach(string name in new[]{"Header","Editing","Footer"})Hide(name,fullscreen);
            LayoutPanels();
            Window.WindowState=fullscreen?WindowState.Maximized:saved;
            B("Full").Content=fullscreen?"\uE73F":"\uE740";
        }
        void Menu(string name,string[] items,Action<int> action,int selected=-1,Action<int> preview=null){
            var panel=new StackPanel();
            var scroll=new ScrollViewer{Content=panel,MaxHeight=Math.Min(440,SystemParameters.WorkArea.Height*0.65),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var pop=new Popup{PlacementTarget=B(name),Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true,
                Child=new Border{Child=scroll,Padding=new Thickness(4),CornerRadius=new CornerRadius(6),Background=new SolidColorBrush(Color.FromRgb(40,44,50)),BorderBrush=Brushes.DimGray,BorderThickness=new Thickness(1)}};
            for(int i=0;i<items.Length;i++){
                var j=i;
                var b=new Button{Content=items[i],MinWidth=134};
                if(i==selected){b.Foreground=(Brush)Application.Current.Resources["Sky"];b.Background=new SolidColorBrush(Color.FromRgb(46,62,75));}
                b.Click+=(o,e)=>{pop.IsOpen=false;action(j);};
                if(preview==null)panel.Children.Add(b);
                else {
                    var row=new DockPanel();
                    var play=new Button{
                        Name="PreviewPreset"+i,Style=(Style)Window.FindResource("Icon"),Content="\uE768",
                        Foreground=(Brush)Window.FindResource("Sky"),ToolTip=T("Предпросмотр  ·  ","Preview  ·  ")+items[i]
                    };
                    System.Windows.Automation.AutomationProperties.SetName(play,T("Предпросмотр ","Preview ")+items[i]);
                    play.Click+=(o,e)=>{pop.IsOpen=false;preview(j);};
                    DockPanel.SetDock(play,Dock.Right);row.Children.Add(play);
                    b.MinWidth=176;row.Children.Add(b);
                    panel.Children.Add(row);
                }
            }
            pop.IsOpen=true;
        }
        void Help(){
            MessageBox.Show(Window,T("Ctrl + N    Новое окно\nCtrl + O    Добавить видео\nCtrl + R    Заменить выбранный фрагмент\nCtrl + пробел    Просмотр монтажа\nCtrl + Shift + пробел    Повтор стыка\n","Ctrl + N    New window\nCtrl + O    Add video\nCtrl + R    Replace selected clip\nCtrl + Space    Preview edit\nCtrl + Shift + Space    Loop selected cut\n")+T(
                "Пробел    Воспроизведение / пауза\nShift + пробел    Просмотр фрагмента\n←  →    По одному кадру\nI  /  O    Начало / конец (включая кадр)\nEnter    Отметить кадр пином\nЛКМ / ПКМ по пину    Перейти / удалить\nShift    Временно отключить прилипание\nCtrl + перетаскивание    Новое выделение\nКолесо    Масштаб под курсором\nДвойной щелчок по линейке    Сброс масштаба\nCtrl + Z    Отменить\nCtrl + E    Экспорт\nF11 / Esc    Развернуть / вернуться",
                "Space    Play / pause\nShift + Space    Play selection\n←  →    Step one frame\nI  /  O    Set start / end (inclusive)\nEnter    Pin frame\nLeft / right click a pin    Jump / remove\nShift    Temporarily disable snapping\nCtrl + drag    New selection\nMouse wheel    Zoom around pointer\nDouble-click ruler    Reset zoom\nCtrl + Z    Undo\nCtrl + E    Export\nF11 / Esc    Expand / restore"),T("Горячие клавиши","Shortcuts"));
        }
        void Language(bool en){
            if(en==prefs.English)return;
            prefs.English=en;if(!SkipSave)prefs.Save();Pause();
            var next=new Editor{first=first,width=width,height=height,fps=fps,SkipSave=SkipSave};
            next.clips.AddRange(clips);
            foreach(var change in undo.Reverse())next.undo.Push(change);
            foreach(var pair in strips)if(pair.Value!=null)next.strips[pair.Key]=pair.Value;
            next.Window.WindowStartupLocation=WindowStartupLocation.Manual;
            next.Window.Left=Window.Left;next.Window.Top=Window.Top;next.Window.Width=Window.Width;next.Window.Height=Window.Height;
            next.Window.WindowState=Window.WindowState;
            Application.Current.MainWindow=next.Window;next.Window.Show();
            if(current!=null)next.Select(current);
            Window.Close();
        }
        async void GetStrip(Source m){
            var token=lifetime.Token;
            try{
                await stripQueue.WaitAsync(token);
                try {
                    if(!clips.Any(c=>c.Media==m)){strips.Remove(m);return;}
                    var s=await Task.Run(()=>Strip.Generate(m,token),token);
                    if(token.IsCancellationRequested)return;
                    if(!clips.Any(c=>c.Media==m)){strips.Remove(m);return;}
                    strips[m]=s;
                    if(current.Media==m)timeline.Images(s);
                    UpdateAssembly();
                } finally {stripQueue.Release();}
            }catch(OperationCanceledException){}catch(Exception){/* Preview strips are optional. */}
        }
        string Label(Source m) {return m.IsBlank?T("Чёрный экран","Black screen"):Path.GetFileName(m.File);}
        void AddBlack() {
            Remember();
            if(first==null){width=1920;height=1080;}
            double rate=fps>0?fps:first==null?30:first.Fps;
            var blank=new Clip(Source.Black(3,width,height,rate));
            if(first==null)first=blank.Media;
            clips.Insert(current==null?0:clips.IndexOf(current)+1,blank);
            Select(blank);
        }
        void ResizeBlack(double seconds){
            var m=current.Media;
            var replacement=Source.Black(seconds,width,height,fps>0?fps:first.Fps);
            foreach(int pin in m.Pins) {
                double t=m.Times[pin]-current.Start;
                if(t>=0 && t<replacement.Duration)replacement.Pins.Add(Math.Min(replacement.Count-1,replacement.Nearest(t)));
            }
            int cursor=replacement.Nearest(Math.Max(0,current.Position-current.Start));
            current.Media=replacement;current.Set(0,replacement.Count);current.Cursor=Math.Min(cursor,current.Out-1);
            Select(current);
        }
        void Select(Clip c) {
            Pause();
            var previous=current;current=c;
            Hide("OutsideRange",true);
            VisibleData();
            var blank=c.Media.IsBlank;
            Hide("Video",blank);Hide("BlackStage",!blank);
            Find<TextBox>("Length").ToolTip=blank?T("Длина чёрного экрана в секундах, до 600","Black screen length in seconds, up to 600"):null;
            B("Mute").IsEnabled=Find<Slider>("Volume").IsEnabled=c.Media.Audio;
            if(!blank && video==null){
                video=new Player();Find<Grid>("Video").Children.Add(video);
                video.LoadedFile=()=>{if(!current.Media.IsBlank){video.Volume(prefs.Volume);ApplyToPlayer();}};
                Window.UpdateLayout();
            }
            timer.Start();
            Strip strip=null;
            if(!blank) {
                if(video.Error!=null)Ui.Error(Window,new Exception(video.Error));
                if(previous==null || previous.Media!=c.Media) video.Open(c.Media);
                else ApplyToPlayer();
                strips.TryGetValue(c.Media,out strip);
            }
            foreach(var m in new[]{c.Media}.Concat(clips.Select(item=>item.Media))){
                if(m.IsBlank || strips.ContainsKey(m))continue;
                strips[m]=null;
                GetStrip(m);
            }
            timeline.Bind(c,strip);
            Find<TextBlock>("TitleText").Text=Label(c.Media);
            var tabs=Find<StackPanel>("Tabs");tabs.Children.Clear();
            for(int i=0;i<clips.Count;i++){
                var item=clips[i];
                var b=new Button {Content=new TextBlock{Text=(i+1)+"   "+Label(item.Media),MaxWidth=200,TextTrimming=TextTrimming.CharacterEllipsis},Tag=item,
                    ToolTip=Label(item.Media),Margin=new Thickness(0,0,6,0),Padding=new Thickness(12,2,12,2)};
                if(item==current){b.Foreground=(Brush)Application.Current.Resources["Sky"];b.Background=new SolidColorBrush(Color.FromRgb(46,62,75));}
                b.Click+=(o,e)=>Select(item);tabs.Children.Add(b);
            }
            Window.Dispatcher.BeginInvoke(new Action(()=>{int i=clips.IndexOf(current);if(i>=0 && i<tabs.Children.Count)((Button)tabs.Children[i]).BringIntoView();}));
            B("Earlier").IsEnabled=clips.IndexOf(c)>0;B("Later").IsEnabled=clips.IndexOf(c)<clips.Count-1;
            Update();
        }
        void Move(int dir) {
            int i=clips.IndexOf(current),j=i+dir;
            if(j<0 || j>=clips.Count)return;
            Remember();clips.RemoveAt(i);clips.Insert(j,current);Select(current);
        }
        void Remember() {
            if(current==null)return;
            int index=clips.IndexOf(current);
            var savedClips=clips.Select(c=>c.Copy()).ToList();
            var m=current.Media;var pins=m.Pins.ToArray();
            var oldFirst=first;int oldWidth=width,oldHeight=height;double oldFps=fps;
            undo.Push(editor=>{
                if(editor.first!=oldFirst){editor.first=oldFirst;editor.width=oldWidth;editor.height=oldHeight;editor.fps=oldFps;}
                m.Pins.Clear();m.Pins.UnionWith(pins);
                editor.clips.Clear();editor.clips.AddRange(savedClips);editor.Select(editor.clips[index]);
            });
            B("Undo").IsEnabled=true;
        }
        void Undo(){if(undo.Count>0)undo.Pop()(this);}
        void Pin(){if(current.Media.Pins.Contains(current.Cursor))return;Remember();current.Media.Pins.Add(current.Cursor);timeline.InvalidateVisual();}
        void Resolution() {
            var choices=new List<Tuple<int,int>>{Tuple.Create(first.Width,first.Height)};
            foreach(int side in new[]{2160,1440,1080,720,480,360}){
                bool portrait=first.Width<first.Height;
                double ratio=(double)Math.Max(first.Width,first.Height)/Math.Min(first.Width,first.Height);
                int other=(int)Math.Round(side*ratio/2)*2;
                var pair=portrait?Tuple.Create(side,other):Tuple.Create(other,side);
                if(!choices.Contains(pair))choices.Add(pair);
            }
            Menu("Size",choices.Select((p,i)=>p.Item1+" × "+p.Item2+(i==0?T("  ·  Исходное","  ·  Source"):"")).ToArray(),i=>{width=choices[i].Item1;height=choices[i].Item2;Update();});
        }
    }
}
