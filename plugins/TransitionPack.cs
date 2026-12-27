using Light.PluginApi;

namespace Light.Extensions {
    public sealed class TransitionPack : IEditorPlugin {
        public Module Register() {
            var module=new Module("transition-pack","Дополнительные переходы","More transitions","transitions");
            module.Transitions.Add(new Preset("fadewhite","Вспышка","Dip to white"));
            module.Transitions.Add(new Preset("smoothleft","Сдвиг влево","Slide left"));
            module.Transitions.Add(new Preset("smoothright","Сдвиг вправо","Slide right"));
            module.Transitions.Add(new Preset("circleopen","Круг","Circle open"));
            module.Transitions.Add(new Preset("radial","По часовой стрелке","Clock wipe"));
            module.Transitions.Add(new Preset("diagtl","По диагонали","Diagonal"));
            module.Transitions.Add(new Preset("zoomin","Приближение","Zoom in"));
            module.Transitions.Add(new Preset("pixelize","Пиксели","Pixelate"));
            module.Transitions.Add(new Preset("hblur","Размытие","Motion blur"));
            return module;
        }
    }
}
