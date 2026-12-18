using System;
using System.Reflection;
using RiseOn.Core;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// How far a UI element moves away in a direction, for an <c>anchoredPosition</c> offset: <c>Addition ← Tween (Offset → 0)</c> slides it in.<br/>
    /// Distances are measured on the rects of the target and its parent, so the target must sit on a <see cref="RectTransform"/>.
    /// </summary>
    [Serializable, TypeRegistryItem("Offset", "Measure")]
    public sealed class OffsetSource : ITransitionSource<Component, Vector2> {
        private static readonly PropertyInfo anchoredPosition = typeof(RectTransform).GetProperty(nameof(RectTransform.anchoredPosition));
        private static readonly PropertyInfo localRotation = typeof(Transform).GetProperty(nameof(Transform.localRotation));
        private static readonly PropertyInfo localScale = typeof(Transform).GetProperty(nameof(Transform.localScale));
        private static readonly PropertyInfo sizeDelta = typeof(RectTransform).GetProperty(nameof(RectTransform.sizeDelta));

        /// <summary>
        /// <see cref="Self"/>: the target's own size along the direction.<br/>
        /// <see cref="Parent"/>: the parent's size.<br/>
        /// <see cref="OutOfParent"/>: the shortest translation along the direction that separates the parent's rect from the child's projected bounds at rest.<br/>
        /// <see cref="Units"/>: a fixed number of units.
        /// </summary>
        public enum Distance {
            Self
          , Parent
          , OutOfParent
          , Units
        }

        [SerializeField]
        internal DirectionExt from = new(Direction.Right);

        [SerializeField]
        private Distance distance = Distance.OutOfParent;

        [SerializeField, ShowIf(nameof(distance), Distance.Units), Indent]
        private float units = 100f;

        [NonSerialized] private bool isReported;

        public OffsetSource() { }

        public OffsetSource(Direction from, Distance distance = Distance.OutOfParent, float units = 100f) {
            this.from = new DirectionExt(from);
            this.distance = distance;
            this.units = units;
        }

        public bool TryEvaluate(float t, Component target, out Vector2 value) {
            value = default;
            if (target == null || target.transform is not RectTransform) {
                if (!isReported) TransitionLog.Once(ref isReported, $"The Offset source requires a target on a {nameof(RectTransform)}; its consuming modifier contributes identity.");
                return false;
            }

            var rect = (RectTransform)target.transform;

            // Scaled so its longer axis is 1: a size times it reaches the edge of that size at any angle.
            var unit = from.ToVector2();
            var direction = unit / Mathf.Max(Mathf.Abs(unit.x), Mathf.Abs(unit.y));
            var parent = rect.parent as RectTransform;
            var parentSize = parent ? parent.rect.size : Vector2.zero;

            value = distance switch {
                Distance.Self => direction * Stretch(direction, rect.rect.size),
                Distance.Parent => direction * Stretch(direction, parentSize),
                Distance.Units => unit * units,
                _ => parent == null ? Vector2.zero : unit * ExitDistance(rect, parent, unit)
            };
            return true;

            // Transform the child corners into the parent's space, removing the current animated translation.
            static float ExitDistance(RectTransform rect, RectTransform parent, Vector2 direction) {
                var rest = TransitionMixer.TryGetRest<Vector2>(rect, anchoredPosition, out var saved) ? saved : rect.anchoredPosition;
                var correction = rest - rect.anchoredPosition;
                var rotation = TransitionMixer.TryGetRest<Quaternion>(rect, localRotation, out var savedRotation, true) ? savedRotation : rect.localRotation;
                var scale = TransitionMixer.TryGetRest<Vector3>(rect, localScale, out var savedScale, true) ? savedScale : rect.localScale;
                var matrix = Matrix4x4.TRS(rect.localPosition, rotation, scale);
                var bounds = rect.rect;
                if (TransitionMixer.TryGetRest<Vector2>(rect, sizeDelta, out var savedSize, true)) {
                    var size = bounds.size + savedSize - rect.sizeDelta;
                    bounds = new Rect(-Vector2.Scale(rect.pivot, size), size);
                }

                var minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
                var maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                for (var i = 0; i < 4; i++) {
                    var corner = matrix.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? bounds.xMin : bounds.xMax, (i & 2) == 0 ? bounds.yMin : bounds.yMax, 0f));
                    var projected = (Vector2)corner + correction;
                    minimum = Vector2.Min(minimum, projected);
                    maximum = Vector2.Max(maximum, projected);
                }

                var container = parent.rect;
                if (maximum.x <= container.xMin || minimum.x >= container.xMax || maximum.y <= container.yMin || minimum.y >= container.yMax) return 0f;

                var distance = float.PositiveInfinity;
                if (direction.x > 0f) distance = Mathf.Min(distance, (container.xMax - minimum.x) / direction.x);
                else if (direction.x < 0f) distance = Mathf.Min(distance, (container.xMin - maximum.x) / direction.x);
                if (direction.y > 0f) distance = Mathf.Min(distance, (container.yMax - minimum.y) / direction.y);
                else if (direction.y < 0f) distance = Mathf.Min(distance, (container.yMin - maximum.y) / direction.y);
                return float.IsPositiveInfinity(distance) ? 0f : Mathf.Max(0f, distance);
            }

            // The shortest stretch along the direction that covers the span on every axis the direction moves along.
            static float Stretch(Vector2 direction, Vector2 span) {
                var stretch = float.PositiveInfinity;
                if (direction.x != 0f) stretch = Mathf.Min(stretch, span.x / Mathf.Abs(direction.x));
                if (direction.y != 0f) stretch = Mathf.Min(stretch, span.y / Mathf.Abs(direction.y));
                return float.IsPositiveInfinity(stretch) ? 0f : stretch;
            }
        }
    }
}