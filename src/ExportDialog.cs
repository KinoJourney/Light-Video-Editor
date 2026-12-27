using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows.Input;

namespace Light {
    internal class ExportDialog {
        readonly Window view=(Window)Ui.Resource("Export");
        readonly Export job;
        readonly Preferences prefs=Ui.Settings;
        CancellationTokenSource task;
        string finished;
        T F<T>(string id) where T:class{return (T)view.FindName(id);}
        TextBox Input(string id){return F<TextBox>(id);}
        RadioButton Radio(string id){return F<RadioButton>(id);}
        Button Btn(string id){return F<Button>(id);}
        string T(string ru,string en){return Ui.T(ru,en);}
        string Status {set{F<TextBlock>("Status").Text=value;}}
        public ExportDialog(Window owner,Export model) {
            view.Owner=owner;job=model;
            F<Grid>("Heading").MouseLeftButtonDown+=(o,e)=>view.DragMove();
            Input("Location").Text=Directory.Exists(prefs.Folder)?prefs.Folder:Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            var source=job.Clips.Select(c=>c.Media).FirstOrDefault(m=>!m.IsBlank);
            if(!Directory.Exists(Input("Location").Text))Input("Location").Text=source==null?
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments):Path.GetDirectoryName(source.File);
            string baseName=source==null?T("Чёрный экран","Black screen"):Path.GetFileNameWithoutExtension(source.File)+" - clip";
            string file=baseName+".mp4";int number=2;
            while(File.Exists(Path.Combine(Input("Location").Text,file)))file=baseName+" "+number++ +".mp4";
            Input("FileName").Text=file;Input("Maximum").Text=Tools.N(prefs.Limit);
            Input("Maximum").GotKeyboardFocus+=(o,e)=>{Radio("Limit").IsChecked=true;Input("Maximum").SelectAll();};
            var audio=F<CheckBox>("Audio");
            audio.IsChecked=job.Audio;
            audio.IsEnabled=job.Clips.Any(c=>c.Media.Audio);
            if(!audio.IsEnabled)audio.IsChecked=false;
            audio.Click+=(o,e)=>{job.Audio=audio.IsChecked==true;Options();};
            foreach(string k in new[]{"Copy","Exact","Limit"})Radio(k).Checked+=(o,e)=>Hint();
            Options();
            Radio(job.CanCopy?"Copy":"Exact").IsChecked=true;
            Btn("Folder").Click+=(o,e)=>{
                using(var dialog=new System.Windows.Forms.FolderBrowserDialog{SelectedPath=Input("Location").Text,Description=T("Папка экспорта","Export folder")})
                    if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK)Input("Location").Text=dialog.SelectedPath;
            };
            Btn("Cancel").Click+=(o,e)=>view.Close();Btn("Close").Click+=(o,e)=>view.Close();
            view.Closing+=(o,e)=>{if(task!=null){e.Cancel=true;task.Cancel();Status=T("Отмена…","Cancelling…");}};
            Btn("Save").Click+=(o,e)=>{if(finished!=null)Open(true);else Start();};
            Btn("ShowFile").Click+=(o,e)=>Open(false);
            view.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape)view.Close();};
        }
        public void Show(){view.ShowDialog();}
        void Open(bool folder){
            try{
                if(folder)Process.Start("explorer.exe","/select,"+Tools.Quote(finished));
                else Process.Start(new ProcessStartInfo(finished){UseShellExecute=true});
            }catch(Exception e){Ui.Error(view,e);}
        }
        void Options(){
            bool enabled=job.CanCopy;
            Radio("Copy").IsEnabled=enabled;
            if(!enabled && Radio("Copy").IsChecked==true)Radio("Exact").IsChecked=true;
            F<TextBlock>("CopyInfo").Text=enabled?
                T("Без перекодирования. Границы зависят от ключевых кадров.","No re-encoding. Cuts depend on keyframes."):
                T("Для этого монтажа требуется перекодирование.","This edit requires re-encoding.");
            var c=job.Clips[0];
            double estimate=c.Estimate+(c.Media.Bytes[c.In]-c.Media.Bytes[c.Media.Floor(job.PreviousKey)])/1E6;
            F<TextBlock>("Estimate").Text=enabled?"≈ "+estimate.ToString("0.0")+T(" МБ"," MB"):"";
            Hint();
        }
        void Hint(){
            var copy=Radio("Copy").IsChecked==true;
            double extra=copy?job.Clips[0].Start-job.PreviousKey:0;
            F<TextBlock>("Summary").Text="MP4    ·    "+job.Width+" × "+job.Height+"    ·    "+(job.Fps>0?Math.Round(job.Fps,2).ToString():T("Авто","Auto"))+" FPS    ·    "+Timeline.Clock(job.Length+extra);
            Status=extra>0?T("Начало с ближайшего ключевого кадра в ","Starts at the earlier keyframe at ")+Timeline.Clock(job.PreviousKey)+
                T(". Для точных границ выбери другой режим.",". Choose another mode for an exact cut."):
                Radio("Limit").IsChecked==true?T("Размер будет проверен перед сохранением.","File size will be checked before saving."):"";
        }
        async void Start(){
            if(task!=null)return;
            string dest;
            try{
                string name=Input("FileName").Text.Trim();
                if(string.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)
                    throw new IOException(T("Укажи корректное имя файла.","Enter a valid file name."));
                if(!name.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))name+=".mp4";
                string folder=Input("Location").Text.Trim();
                if(!Directory.Exists(folder)) throw new IOException(T("Выбери существующую папку.","Choose an existing folder."));
                dest=Path.GetFullPath(Path.Combine(folder,name));
                if(File.Exists(dest)) throw new IOException(T("Файл уже существует. Выбери другое имя.","File already exists. Choose a different name."));
                job.Mode=Radio("Copy").IsChecked==true?Mode.Original:Radio("Limit").IsChecked==true?Mode.Limited:Mode.Exact;
                double n=Tools.Num(Input("Maximum").Text.Replace(',','.'));
                if(n>0 && n<=100000) prefs.Limit=job.Megabytes=n;
                else if(job.Mode==Mode.Limited)throw new IOException(T("Проверь ограничение размера в МБ.","Check the limit in MB."));
                if(job.Mode==Mode.Original && !job.Aligned && MessageBox.Show(view,
                    T("Включить видео с ","Include video from ")+Timeline.Clock(job.PreviousKey)+T(" вместо "," instead of ")+Timeline.Clock(job.Clips[0].Start)+"?",
                    T("Оригинал","Original"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                prefs.Folder=folder;prefs.Audio=job.Audio;prefs.Save();
            }catch(Exception ex){Status=ex.Message;return;}
            task=new CancellationTokenSource();
            F<StackPanel>("Form").Visibility=Visibility.Collapsed;
            F<StackPanel>("Running").Visibility=Visibility.Visible;
            Btn("Save").IsEnabled=false;Status=T("Экспорт…","Exporting…");
            F<ProgressBar>("Progress").Value=0;
            try{
                var cancel=task.Token;
                await Task.Run(()=>job.Save(dest,cancel,x=>view.Dispatcher.BeginInvoke(new Action(()=>{
                    if(task==null)return;
                    F<ProgressBar>("Progress").Value=x;
                    Status=T("Экспорт   ","Exporting   ")+Math.Floor(x*100)+"%";
                }))));
                finished=dest;
                Status=T("Сохранено   ·   ","Saved   ·   ")+(new FileInfo(dest).Length/1E6).ToString("0.00")+T(" МБ"," MB")+"\n"+Path.GetFileName(dest);
                Btn("Save").Content=T("Открыть папку","Open folder");
                Btn("ShowFile").Visibility=Visibility.Visible;Btn("Cancel").Content=T("Готово","Done");
            }catch(OperationCanceledException){Status=T("Экспорт отменён.","Export cancelled.");}
            catch(Exception e){
                if(e.Message=="Size limit too low")Status=T("Увеличь лимит или сократи фрагмент.","Increase the limit or shorten the clip.");
                else {Status=T("Не удалось сохранить видео.","Could not save video.");Ui.Error(view,e);}
            }finally{
                task.Dispose();task=null;Btn("Save").IsEnabled=true;
                F<StackPanel>("Running").Visibility=Visibility.Collapsed;
                if(finished==null)F<StackPanel>("Form").Visibility=Visibility.Visible;
            }
        }
    }
}
