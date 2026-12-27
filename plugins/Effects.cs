using Light.PluginApi;

namespace Light.Extensions {
    public sealed class Effects : IEditorPlugin {
        public Module Register() {
            var module=new Module("effects","Эффекты","Effects");
            module.Effects.Add(new Preset("hue=s=0","Чёрно-белый","Monochrome"));
            module.Effects.Add(new Preset("eq=saturation=1.38:contrast=1.08","Насыщенность","Vivid"));
            module.Effects.Add(new Preset("colorbalance=rs=.13:bs=-.10:rm=.07:bm=-.07","Тёплые тона","Warm"));
            module.Effects.Add(new Preset("colorbalance=rs=-.09:bs=.12:rm=-.06:bm=.06","Холодные тона","Cool"));
            module.Effects.Add(new Preset("vignette=angle=PI/4","Виньетка","Vignette"));
            module.Effects.Add(new Preset("gblur=sigma=6","Размытие","Soft blur"));
            module.Effects.Add(new Preset("unsharp=5:5:1.0:5:5:0","Резкость","Sharpen"));
            module.Effects.Add(new Preset("hflip","Отражение","Mirror"));
            return module;
        }
    }
}
