using Light.PluginApi;

namespace Light.Extensions {
    public sealed class Transitions : IEditorPlugin {
        public Module Register() {
            var module=new Module("transitions","Переходы","Transitions");
            module.Transitions.Add(new Preset("fade","Наплыв","Crossfade"));
            module.Transitions.Add(new Preset("fadeblack","Через чёрный","Dip to black"));
            module.Transitions.Add(new Preset("wipeleft","Шторка","Wipe left"));
            return module;
        }
    }
}
