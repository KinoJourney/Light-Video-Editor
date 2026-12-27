using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Shell;
using System.Windows.Media;

[assembly: AssemblyTitle("Light Video Editor")]
[assembly: AssemblyProduct("Light Video Editor")]
[assembly: AssemblyVersion("0.2.0.0")]
namespace Light {
    internal class Preferences {
        public bool English {get;set;}
        public double Limit {get;set;}
        public double Volume {get;set;}
        public string Folder {get;set;}
        public bool Audio {get;set;}
        public string[] DisabledPlugins {get;set;}
        public Preferences(){ Limit=20; Volume=70; Audio=true; Folder=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos); }
        static readonly string PathName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LightVideoEditor","settings.json");
        public static Preferences Load(){
            try {
                var s=new JavaScriptSerializer().Deserialize<Preferences>(File.ReadAllText(PathName));
                if(s!=null && s.Limit>0 && s.Volume>=0 && s.Volume<=100) return s;
            } catch(Exception){}
            return new Preferences();
        }
        public void Save(){
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(PathName));
                File.WriteAllText(PathName,new JavaScriptSerializer().Serialize(this));
            } catch(IOException){} catch(UnauthorizedAccessException){}
        }
    }

    internal static class Ui {
        public static Preferences Settings = Preferences.Load();
        public static string T(string ru,string en) {return Settings.English?en:ru;}
        public static object Resource(string file) {
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(file+".xaml"),Encoding.UTF8)){
                var markup=Regex.Replace(reader.ReadToEnd(),@"\[\[([^|\]]+)\|([^\]]+)\]\]",m=>T(m.Groups[1].Value,m.Groups[2].Value));
                return XamlReader.Parse(markup);
            }
        }
        public static void Chrome(Window w) {
            WindowChrome.SetWindowChrome(w,new WindowChrome {CaptionHeight=0,ResizeBorderThickness=new Thickness(5),GlassFrameThickness=new Thickness(0),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
        }
        public static void Error(Window owner,Exception e) {
            string msg=e.Message;
            if(msg.Length>800) msg=msg.Substring(0,800);
            MessageBox.Show(owner,msg,"Light Video Editor",MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        public static void Theme() {
            Application.Current.Resources=(ResourceDictionary)Resource("Theme");
            var dark=new SolidColorBrush(Color.FromRgb(37,40,46));
            Application.Current.Resources[SystemColors.MenuBrushKey]=dark;
            Application.Current.Resources[SystemColors.MenuTextBrushKey]=Brushes.White;
            Application.Current.Resources[SystemColors.ControlBrushKey]=dark;
            Application.Current.Resources[SystemColors.ControlTextBrushKey]=Brushes.White;
        }
    }
    class App {
        [STAThread] public static void Main(string[] args) {
            try {
                var app=new Application();
                Ui.Theme();
                var editor=new Editor();
                app.DispatcherUnhandledException+=(o,e)=>{Ui.Error(app.MainWindow,e.Exception);e.Handled=true;};
                if(args.Length>0)editor.Window.Loaded+=(o,e)=>editor.Import(args,false);
                app.Run(editor.Window);
            } catch(Exception e) {MessageBox.Show(e.Message,"Light Video Editor");}
        }
    }
}
