using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RiseOn.Transition.TestFixtures {
    [SupportedOnRenderPipeline(typeof(SettingsPipeline))]
    public sealed class SettingsGlobal : RenderPipelineGlobalSettings {
        public SuppliedTransition<AssetTarget> field = new();
        [SerializeReference] private List<IRenderPipelineGraphicsSettings> settings = new();
        protected override List<IRenderPipelineGraphicsSettings> settingsList => settings;
    }
}