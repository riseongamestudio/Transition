using RiseOn.Utils.Editor;
using RiseOn.Utils.LitMotion;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;

namespace RiseOn.Transitions.Editor {
    /// <summary>Warns when an invalid ease makes the modifier contribute identity at every t until the ease is fixed.</summary>
    internal sealed class EndsAtRestAttributeDrawer : OdinAttributeDrawer<EndsAtRestAttribute, EaseExt> {
        protected override void DrawPropertyLayout(GUIContent label) {
            CallNextDrawer(label);
            var hasInvalidEnd = false;
            var invalidEnd = 0f;
            for (var i = 0; i < ValueEntry.ValueCount; i++) {
                var value = ValueEntry.Values[i];
                var end = value.Evaluate(1f);
                if (float.IsNaN(end) || float.IsInfinity(end) || Mathf.Abs(end - 1f) > 1e-4f) {
                    hasInvalidEnd = true;
                    invalidEnd = end;
                }
            }

            if (hasInvalidEnd) HelpBoxUtils.Draw($"A selected curve ends at {invalidEnd:0.###}, not 1: the modifier is ignored and contributes identity at every t until the ease is fixed.", MessageType.Warning);
        }
    }
}