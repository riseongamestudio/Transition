using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Editor {
    /// <summary>
    /// The object an unbound target is previewed on, picked in its Inspector row.<br/>
    /// Kept for the Editor session only, by the object inspected and the field's path, as entity IDs, which last through script reloads, Prefab Mode's objects included; it is never saved: it is the Inspector's own state, not the asset's, and another project would hold a reference to nothing.
    /// </summary>
    internal static class UnboundPreview {
        private const string KeyPrefix = "RiseOn.Transition.UnboundPreview/";

        public static Object Get(InspectorProperty property) {
            var key = GetKey(property);
            if (key == null) return null;

#if UNITY_6000_7_OR_NEWER
            var raw = SessionState.GetString(key, "");
            return ulong.TryParse(raw, out var id) && id != 0UL ? EditorUtility.EntityIdToObject(EntityId.FromULong(id)) : null;
#else
            var id = SessionState.GetInt(key, 0);
            return id == 0 ? null : EditorUtility.EntityIdToObject(id);
#endif
        }

        public static void Set(InspectorProperty property, Object value) {
            var key = GetKey(property);
            if (key == null) return;

#if UNITY_6000_7_OR_NEWER
            if (value == null) SessionState.EraseString(key);
            else SessionState.SetString(key, EntityId.ToULong(value.GetEntityId()).ToString(System.Globalization.CultureInfo.InvariantCulture));
#else
            if (value == null) SessionState.EraseInt(key);
            else SessionState.SetInt(key, value.GetEntityId());
#endif
        }

        // Null for a field drawn on nothing that lasts, such as a plain C# object shown by a window.
        private static string GetKey(InspectorProperty property) {
            if (property.Tree.WeakTargets.Count == 0 || property.Tree.WeakTargets[0] is not Object owner || owner == null) return null;

#if UNITY_6000_7_OR_NEWER
            return $"{KeyPrefix}{EntityId.ToULong(owner.GetEntityId())}/{property.Path}";
#else
            return $"{KeyPrefix}{(int)owner.GetEntityId()}/{property.Path}";
#endif
        }
    }
}