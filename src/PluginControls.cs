using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Collections.Generic;
using Light.PluginApi;

namespace Light {
    internal partial class Editor {
        readonly PluginCatalog plugins=new PluginCatalog(Path.Combine(Tools.Folder,"Plugins"),Ui.Settings.DisabledPlugins);
        int CutIndex {get{return Math.Min(clips.IndexOf(current),clips.Count-2);}}
        string PresetName(Preset preset){return T(preset.Russian,preset.English);}
        string Seconds(double value){return Math.Round(value,3).ToString("0.###",Tools.Inv)+T(" с"," s");}
        static string Factor(double value){return Tools.N(value)+"×";}

        void ConnectPlugins(){
            On("Modules",ManagePlugins);
            On("Speed",()=>{
                var rates=plugins.Speeds.ToArray();
                Menu("Speed",rates.Select(Factor).ToArray(),i=>SetSpeed(rates[i]),Array.IndexOf(rates,current.Speed));
            });
            On("Effect",()=>{
                var options=plugins.Effects.ToArray();
                var names=new[]{T("Без эффекта","No effect")}.Concat(options.Select(PresetName)).ToArray();
                int selected=current.Effect==null?0:Array.FindIndex(options,p=>p.Value==current.Effect)+1;
                Menu("Effect",names,i=>SetEffect(i==0?null:options[i-1].Value),selected==0 && current.Effect!=null?-1:selected);
            });
            On("Transition",()=>{
                int cut=CutIndex;
                if(cut<0)return;
                var options=plugins.Transitions.ToArray();
                var names=new[]{T("Без перехода","Cut")}.Concat(options.Select(PresetName)).ToArray();
                int selected=Array.FindIndex(options,p=>p.Value==clips[cut].Transition)+1;
                Menu("Transition",names,i=>SetTransition(cut,i==0?null:options[i-1].Value),
                    selected==0 && clips[cut].Transition!=null?-1:selected,
                    i=>PreviewCut(i==0?null:options[i-1].Value,clips[cut].TransitionSeconds));
            });
            On("Overlap",()=>{
                int cut=CutIndex;
                var values=new[]{0.1,0.25,0.5,0.75,1,1.5,2,3};
                Menu("Overlap",values.Select(Seconds).ToArray(),i=>{
                    if(clips[cut].TransitionSeconds==values[i])return;
                    Remember();clips[cut].TransitionSeconds=values[i];Update();
                },Array.IndexOf(values,clips[cut].TransitionSeconds));
            });
        }
        void ApplyToPlayer(){
            if(current.Media.IsBlank || video==null || !video.Ready)return;
            video.SetEdit(current.Speed,current.Effect);
            video.Seek(current.Position+current.Media.VideoOffset);
        }
        void SetSpeed(double speed){
            if(current.Speed==speed)return;
            Remember();Pause();current.Speed=speed;ApplyToPlayer();Update();
        }
        void SetEffect(string effect){
            if(current.Effect==effect)return;
            Remember();Pause();current.Effect=effect;ApplyToPlayer();Update();
        }
        void SetTransition(int cut,string transition){
            if(clips[cut].Transition==transition)return;
            Remember();clips[cut].Transition=transition;Update();
        }

        void ControlLabel(string name,string label,bool active){
            var b=B(name);
            b.Content=label+"  ⌄";
            b.Foreground=active?(Brush)Window.FindResource("Sky"):Brushes.WhiteSmoke;
        }
        void RefreshPluginControls(){
            bool black=current.Media.IsBlank;
            int cut=CutIndex;
            var after=cut<0?null:clips[cut];
            string value=after==null?null:after.Transition;
            bool speed=!black && (current.Speed!=1 || plugins.Speeds.Skip(1).Any());
            bool effect=!black && (current.Effect!=null || plugins.Effects.Any());
            bool transition=cut>=0 && (value!=null || plugins.Transitions.Any());
            Hide("ClipTools",clips.Count==1 && !black && !speed && !effect);
            Find<TextBlock>("SourceTitle").Text=T("Фрагмент ","Clip ")+(clips.IndexOf(current)+1);
            Hide("Speed",!speed);Hide("Effect",!effect);Hide("Transition",!transition);
            Hide("Overlap",value==null);Hide("BlankHint",!black);
            ControlLabel("Speed",T("Скорость  ","Speed  ")+Factor(current.Speed),current.Speed!=1);
            var activeEffect=plugins.Installed.SelectMany(p=>p.Effects).FirstOrDefault(p=>p.Value==current.Effect);
            ControlLabel("Effect",activeEffect==null?T("Эффекты","Effects"):PresetName(activeEffect),activeEffect!=null);
            var activeTransition=plugins.Installed.SelectMany(p=>p.Transitions).FirstOrDefault(p=>p.Value==value);
            string cutName=cut<0?"":(cut+1)+" → "+(cut+2)+"   ";
            ControlLabel("Transition",cutName+(activeTransition==null?T("Переход","Transition"):PresetName(activeTransition)),value!=null);
            B("Transition").IsEnabled=cut>=0;
            B("Transition").ToolTip=T("Кнопка ▶ покажет переход до применения","Use ▶ to preview a transition before applying it");
            B("PreviewCut").Content=T("Смотреть стык  ","Preview cut  ")+cutName.TrimEnd();
            if(value!=null){
                double overlap=Project().Overlap(cut);
                ControlLabel("Overlap",overlap>0?Seconds(overlap):T("Слишком коротко","Too short"),true);
                B("Overlap").ToolTip=T("Задано ","Requested ")+Seconds(after.TransitionSeconds)+
                    T(". Не более половины каждого из двух фрагментов.",". Limited to half of each adjacent clip.");
            }
        }

        void ManagePlugins(){
            Pause();
            var dialog=(Window)Ui.Resource("Plugins");
            dialog.Owner=Window;
            var panel=(StackPanel)dialog.FindName("List");
            var boxes=new Dictionary<Module,CheckBox>();
            var notes=new Dictionary<Module,TextBlock>();
            var before=plugins.Disabled.ToArray();
            Action refresh=()=>{
                foreach(var m in boxes.Keys){
                    var parent=plugins.Installed.Find(p=>p.Id==m.Requires);
                    bool available=m.Requires==null || (parent!=null && plugins.Enabled(parent));
                    boxes[m].IsEnabled=available;
                    notes[m].Text=!available?T("Требуется плагин «Переходы»","Requires Transitions"):
                        m.Speeds.Any()?string.Join("    ",m.Speeds.Select(Factor)):
                        m.Effects.Any()?T("Эффекты","Effects")+"  ·  "+m.Effects.Count:
                        T("Переходы","Transitions")+"  ·  "+m.Transitions.Count;
                }
            };
            foreach(var m in plugins.Installed) {
                var check=new CheckBox{Content=T(m.Russian,m.English),IsChecked=!plugins.Disabled.Contains(m.Id),FontSize=15};
                var note=new TextBlock{Foreground=(Brush)dialog.FindResource("Muted"),FontSize=12,Margin=new Thickness(20,3,0,0)};
                var row=new StackPanel{Margin=new Thickness(m.Requires==null?2:24,9,0,9)};
                row.Children.Add(check);row.Children.Add(note);panel.Children.Add(row);
                boxes.Add(m,check);notes.Add(m,note);
                check.Click+=(o,e)=>{
                    if(check.IsChecked==true)plugins.Disabled.Remove(m.Id);else plugins.Disabled.Add(m.Id);
                    refresh();
                };
            }
            refresh();
            if(boxes.Count==0)panel.Children.Add(new TextBlock{Text=T("Плагины не найдены.","No plugins found.")});
            foreach(var error in plugins.Errors)panel.Children.Add(new TextBlock{Text=error,TextWrapping=TextWrapping.Wrap});
            ((Grid)dialog.FindName("Heading")).MouseLeftButtonDown+=(o,e)=>dialog.DragMove();
            ((Button)dialog.FindName("Apply")).Click+=(o,e)=>dialog.DialogResult=true;
            ((Button)dialog.FindName("Cancel")).Click+=(o,e)=>dialog.DialogResult=false;
            dialog.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape)dialog.Close();};
            if(dialog.ShowDialog()==true){
                prefs.DisabledPlugins=plugins.Disabled.ToArray();
                if(!SkipSave)prefs.Save();
                if(current!=null)RefreshPluginControls();
            }else{plugins.Disabled.Clear();plugins.Disabled.UnionWith(before);}
        }
    }
}
