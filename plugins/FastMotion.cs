using Light.PluginApi;

namespace Light.Extensions {
    public sealed class FastMotion : IEditorPlugin {
        public Module Register() {
            var module=new Module("fast-motion","Ускорение","Fast motion");
            module.Speeds.AddRange(new[]{1.25,1.5,2.0,3.0,4.0});
            return module;
        }
    }
}
