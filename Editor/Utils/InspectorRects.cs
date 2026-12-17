using RiseOn.Core.Editor;
using UnityEngine;

namespace RiseOn.Transition.Editor {
    internal static class InspectorRects {
        // Round shared edges together in logical points, then put those edges on the window's pixel grid.
        internal static Rect Draw(Rect rect) => PixelUtility.Snap(Whole(rect));

        internal static Rect Whole(Rect rect) => Rect.MinMaxRect(Mathf.Round(rect.xMin), Mathf.Round(rect.yMin),
            Mathf.Max(Mathf.Round(rect.xMin), Mathf.Round(rect.xMax)), Mathf.Max(Mathf.Round(rect.yMin), Mathf.Round(rect.yMax)));
    }
}