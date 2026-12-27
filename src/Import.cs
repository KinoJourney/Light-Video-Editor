using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Light {
    internal partial class Editor {
        CancellationTokenSource import;

        void NewWindow() {
            Process.Start(new ProcessStartInfo(Path.Combine(Tools.Folder,"LightVideoEditor.exe")) {UseShellExecute=true});
        }

        void Pick(bool replaceCurrent=false) {
            if(busy || (replaceCurrent && current==null))return;
            var dialog=new OpenFileDialog{
                Title=replaceCurrent?T("Заменить фрагмент ","Replace clip ")+(clips.IndexOf(current)+1):
                    current==null?T("Открыть видео","Open video"):T("Добавить в конец монтажа","Add to end of edit"),
                Multiselect=!replaceCurrent,
                Filter=T("Видео","Video")+"|*.mp4;*.mov;*.mkv;*.webm;*.avi;*.m4v;*.wmv;*.ts;*.m2ts;*.flv;*.mts;*.mpg;*.mpeg|"+T("Все файлы","All files")+"|*.*"
            };
            if(dialog.ShowDialog(Window)==true) Import(dialog.FileNames,replaceCurrent);
        }

        public async void Import(string[] files,bool replaceCurrent=false) {
            try {await ImportFiles(files,replaceCurrent);}
            catch(Exception e) {if(!lifetime.IsCancellationRequested)Ui.Error(Window,e);}
        }

        // Probe the entire request before mutating the session or its undo history.
        internal async Task<bool> ImportFiles(string[] files,bool replaceCurrent=false,CancellationToken cancellation=default(CancellationToken)) {
            if(busy || files==null || files.Length==0 || lifetime.IsCancellationRequested)return false;
            if(replaceCurrent && (current==null || files.Length!=1))return false;
            var target=current;
            var title=Find<TextBlock>("TitleText");
            string old=title.Text;
            Pause();
            busy=true;
            import=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,cancellation);
            var token=import.Token;
            VisibleData();
            try {
                var sources=new List<Source>();
                foreach(string file in files){
                    token.ThrowIfCancellationRequested();
                    title.Text=T("Чтение  ","Reading  ")+(sources.Count+1)+" / "+files.Length+"   ·   Esc";
                    var path=Path.GetFullPath(file);
                    if(!File.Exists(path))throw new FileNotFoundException(T("Не найден файл ","File not found ")+Path.GetFileName(path));
                    var source=sources.Concat(clips.Select(c=>c.Media)).FirstOrDefault(m=>
                        !m.IsBlank && string.Equals(m.File,path,StringComparison.OrdinalIgnoreCase));
                    sources.Add(source ?? await Task.Run(()=>ReadVideo(path,token),token));
                }
                token.ThrowIfCancellationRequested();
                if(replaceCurrent && (current!=target || sources[0]==target.Media))return false;
                ApplyImport(sources,replaceCurrent);
                return true;
            } catch(OperationCanceledException) {return false;}
            finally {
                import.Dispose();
                import=null;
                busy=false;
                title.Text=current==null?old:Label(current.Media);
                VisibleData();
            }
        }

        static Source ReadVideo(string path,CancellationToken token) {
            var media=Source.Open(path,token);
            bool decoded=false;
            Tools.Run("ffmpeg","-v error -nostdin -progress pipe:1 -protocol_whitelist file -i "+Tools.Quote(path)+
                " -map 0:V:0 -frames:v 1 -an -f null -",token,line=>{
                    if(line.StartsWith("frame=") && Tools.Num(line.Substring(6))>0)decoded=true;
                });
            if(!decoded)throw new InvalidDataException(Ui.T("Не удалось прочитать видеокадр из ","Could not read a video frame from ")+Path.GetFileName(path));
            return media;
        }

        void ApplyImport(List<Source> sources,bool replaceCurrent) {
            var source=sources[0];
            int index=replaceCurrent?clips.IndexOf(current):clips.Count;
            bool outside=false;
            var slot=replaceCurrent?ReplaceSource(current,source,out outside):null;
            Remember();
            if(first==null || first.IsBlank){
                first=source;width=first.Width;height=first.Height;fps=0;
            }
            if(replaceCurrent)clips[index]=slot;
            else clips.AddRange(sources.Select(m=>new Clip(m)));
            Select(clips[index]);
            Hide("OutsideRange",!outside);
        }

        // A cut belongs to its slot. Pins belong to the source shared by every use of that file.
        static Clip ReplaceSource(Clip original,Source source,out bool outside) {
            var result=new Clip(source){
                Speed=original.Speed,Effect=original.Effect,Transition=original.Transition,
                TransitionSeconds=original.TransitionSeconds
            };
            bool trimmed=!original.Media.IsBlank && (original.In!=0 || original.Out!=original.Media.Count);
            outside=trimmed && original.Start>=source.Duration;
            if(trimmed && !outside)result.Set(source.Nearest(original.Start),source.Nearest(original.End));
            if(!outside && !original.Media.IsBlank)
                result.Cursor=Math.Min(source.Count-1,source.Nearest(original.Position));
            return result;
        }
    }
}
