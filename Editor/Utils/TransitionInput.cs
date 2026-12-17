using System;
using Sirenix.OdinInspector.Editor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    // Permission belongs to one drawer, never to an unrelated inspector or tree.
    internal sealed class TransitionInput {
        private bool permitted;
        private int previewControl;
        private float preview = 1f;

        internal bool Previewing => previewControl != 0;
        internal int Revision { get; private set; }

        internal bool Update(InspectorProperty property) {
            var next = GUI.enabled && Editable(property);
            if (next != permitted) Revision++;
            return permitted = next;
        }
        internal bool CanEdit(InspectorProperty property) => permitted && Editable(property);
        internal bool CanEdit(InspectorProperty property, int revision) => revision == Revision && CanEdit(property);
        private static bool Editable(InspectorProperty property) => property.ValueEntry.IsEditable && !TransitionAssetEditing.IsReadOnly(property);

        internal void Invalidate() {
            Revision++;
            permitted = false;
        }

        internal Action<Action> Capture(InspectorProperty property) {
            var revision = Revision;
            return action => {
                if (!CanEdit(property, revision)) return;
                property.Tree.DelayActionUntilRepaint(() => {
                    if (CanEdit(property, revision)) action();
                });
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            };
        }

        internal void Run(InspectorProperty property, Action action) => Capture(property)(action);

        internal void End() {
            var owned = previewControl;
            previewControl = 0;
            preview = 1f;
            // Disposal or permission loss must not release another control's capture.
            if (owned != 0 && GUIUtility.hotControl == owned) GUIUtility.hotControl = 0;
        }

        internal void DrawPreview(InspectorProperty property, Rect rect, bool visible, GUIContent tooltip, Action begin, Action<float> apply, Action end) {
            // Always allocate this ID, even when the slider is absent or disabled.
            var id = GUIUtility.GetControlID(FocusType.Passive, rect);
            var current = Event.current;
            var allowed = GUI.enabled && CanEdit(property);
            if (Previewing && (!visible || !allowed || previewControl != id || GUIUtility.hotControl != previewControl)) end();
            if (!visible) return;

            if (allowed) {
                switch (current.GetTypeForControl(id)) {
                    case EventType.MouseDown when current.button is 0 && rect.Contains(current.mousePosition):
                        GUIUtility.hotControl = id;
                        previewControl = id;
                        try {
                            begin();
                            Apply(current.mousePosition.x);
                        } catch {
                            end();
                            throw;
                        }
                        current.Use();
                        break;
                    case EventType.MouseDrag when Previewing && GUIUtility.hotControl == id:
                        Apply(current.mousePosition.x);
                        current.Use();
                        break;
                    case EventType.MouseUp when Previewing && GUIUtility.hotControl == id:
                        end();
                        current.Use();
                        break;
                }
            }

            // Keep the native slider in every visible event, including disabled input.
            var enabled = GUI.enabled;
            try {
                GUI.enabled = allowed;
                GUI.HorizontalSlider(rect, Previewing ? preview : 1f, 0f, 1f);
                if (current.type is EventType.Repaint) GUI.Label(rect, tooltip);
            } finally { GUI.enabled = enabled; }

            void Apply(float x) {
                preview = Mathf.Clamp01((x - rect.x) / rect.width);
                apply(preview);
            }
        }
    }
}