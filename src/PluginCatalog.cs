using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Light.PluginApi;
using Module = Light.PluginApi.Module;

namespace Light {
    internal sealed class PluginCatalog {
        public readonly List<Module> Installed=new List<Module>();
        public readonly List<string> Errors=new List<string>();
        public readonly HashSet<string> Disabled=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public IEnumerable<Module> Active {get{return Installed.Where(Enabled);}}
        public IEnumerable<double> Speeds {get{return Active.SelectMany(p=>p.Speeds).Concat(new[]{1.0}).Distinct().OrderBy(v=>v);}}
        public IEnumerable<Preset> Effects {get{return Active.SelectMany(p=>p.Effects);}}
        public IEnumerable<Preset> Transitions {get{return Active.SelectMany(p=>p.Transitions);}}
        public bool Enabled(Module m) {
            var chain=new HashSet<string>();
            while(m!=null && chain.Add(m.Id) && !Disabled.Contains(m.Id)){
                if(m.Requires==null)return true;
                string dependency=m.Requires;
                m=Installed.Find(p=>p.Id==dependency);
            }
            return false;
        }

        public PluginCatalog(string folder, IEnumerable<string> disabled) {
            if(disabled!=null)Disabled.UnionWith(disabled);
            if(!Directory.Exists(folder))return;
            // Each DLL is trusted application code, never loaded from a media directory.
            foreach(var file in Directory.GetFiles(folder,"*.lve.dll").OrderBy(p=>p,StringComparer.OrdinalIgnoreCase)) {
                try{
                    var type=Assembly.LoadFrom(file).GetExportedTypes().Single(t=>typeof(IEditorPlugin).IsAssignableFrom(t) && !t.IsAbstract);
                    var plugin=(IEditorPlugin)Activator.CreateInstance(type);
                    Module m=plugin.Register();
                    if(m==null || string.IsNullOrWhiteSpace(m.Id) || Installed.Any(p=>p.Id==m.Id) ||
                       m.Speeds.Any(speed=>!(speed>=0.25 && speed<=4)) ||
                       m.Transitions.Concat(m.Effects).Any(p=>p==null || string.IsNullOrWhiteSpace(p.Value) ||
                           p.Value.IndexOfAny(new[]{'"',';','[',']','\r','\n'})!=-1))
                        throw new InvalidDataException("Invalid registration");
                    Installed.Add(m);
                }catch(Exception e){Errors.Add(Path.GetFileName(file)+"  ·  "+e.GetType().Name);}
            }
            Installed.Sort((a,b)=>a.Requires==null && b.Requires!=null?-1:b.Requires==null && a.Requires!=null?1:
                string.CompareOrdinal(a.Id,b.Id));
        }
    }
}
