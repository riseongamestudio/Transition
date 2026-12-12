using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class SettingsPipeline : RenderPipelineAsset {
        public TransitionUnboundTarget<AssetTarget> transition = new();
        public override Type pipelineType => typeof(SettingsPipelineRuntime);
        protected override RenderPipeline CreatePipeline() => null;
    }
    public sealed class SettingsPipelineRuntime : RenderPipeline {
        protected override void Render(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras) { }
    }
}