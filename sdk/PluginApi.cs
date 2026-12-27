using System;
using System.Collections.Generic;
using System.Reflection;

[assembly: AssemblyVersion("1.0.0.0")]
namespace Light.PluginApi {
    // A module describes operations. The editor owns UI, clip state and media processes.
    public interface IEditorPlugin {
        Module Register();
    }

    public sealed class Module {
        public readonly string Id, Russian, English, Requires;
        public readonly List<double> Speeds = new List<double>();
        public readonly List<Preset> Effects = new List<Preset>();
        public readonly List<Preset> Transitions = new List<Preset>();
        public Module(string id,string russian,string english,string requires=null) {
            Id=id;Russian=russian;English=english;Requires=requires;
        }
    }

    public sealed class Preset {
        public readonly string Value, Russian, English;
        public Preset(string value,string russian,string english) {
            Value=value;Russian=russian;English=english;
        }
    }
}
