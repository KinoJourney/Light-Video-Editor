using Light.PluginApi;

namespace Light.Extensions {
    public sealed class SlowMotion : IEditorPlugin {
        public Module Register() {
            var module=new Module("slow-motion","Замедление","Slow motion");
            module.Speeds.AddRange(new[]{0.25,0.5,0.75});
            return module;
        }
    }
}
