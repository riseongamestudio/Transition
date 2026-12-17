using System;
using System.Collections.Generic;
using System.Reflection;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Transition {
    /// <summary>
    /// One public property or marked field or property of the target and the modifier contributing to its mix.<br/>
    /// All nodes writing that member share one rest value and mix their current relative changes.
    /// </summary>
    [Serializable]
    public sealed class TransitionProperty<T, V> : ITransitionNode<T>, IUntypedNode where T : class {
        // Picked when the property is added, and named by the Inspector's header.
        [SerializeField, HideInInspector]
        internal string member;

        [Sirenix.OdinInspector.ShowInInspector, SerializeReference, Required]
        internal ITransitionModifier<T, V> modifier;

        [NonSerialized] private string foundMember;
        [NonSerialized] private MemberInfo found;
        [NonSerialized] private bool isFound;
        [NonSerialized] private bool isReported;
        [NonSerialized] private bool isModifierReported;

        public TransitionProperty() { }

        public TransitionProperty(string member, ITransitionModifier<T, V> modifier) {
            this.member = member;
            this.modifier = modifier;
        }

        public string Member => member;

        public ITransitionModifier<T, V> Modifier {
            get => modifier;
            set => modifier = value;
        }

        string IUntypedNode.Name => member;

        // The modifier is kept as it is: one set up for T works on any type deriving from T, its target type being contravariant.
        object IUntypedNode.Retarget(Type target) {
            var property = MemberAccess.Find(target, member);
            if (property is null || property.ValueType() != typeof(V)) return null;

            var modifierType = typeof(ITransitionModifier<,>).MakeGenericType(target, typeof(V));
            if (modifier is not null && !modifierType.IsInstanceOfType(modifier)) return null;

            return Activator.CreateInstance(typeof(TransitionProperty<,>).MakeGenericType(target, typeof(V)), MemberAccess.GetId(target, property), modifier);
        }

        void IUntypedNode.Release(object target, object owner) {
            TransitionMixer.Release(owner, this, target);
        }

        void IUntypedNode.ReleaseAll(object owner) {
            TransitionMixer.ReleaseNode(owner, this);
        }

        void IUntypedNode.ListWrites(object target, ICollection<(object Instance, MemberInfo Member)> writes) {
            var property = MemberAccess.Find(typeof(T), member);
            if (property is not null && property.ValueType() == typeof(V)) writes.Add((target, property));
        }

        public void Apply(T target, float t, TransitionContext context) {
            var property = Find(this);
            if (property is null) return;

            // Even Apply(1) captures rest before the modifier is evaluated; T and V avoid building a type at runtime.
            var slot = TransitionMixer.GetProperty<T, V>(target, property);
            if (modifier is null && !isModifierReported) TransitionLog.Once(ref isModifierReported, $"The {typeof(T).Name}.{member} node has no modifier; its contribution is identity.");
            slot.Submit(target, this, context.Owner, modifier is null || t is >= 1f ? default : modifier.Evaluate(t, target), context.Scope, context.Generation);

            // Resolve on T, as the Inspector and linker do.
            static MemberInfo Find(TransitionProperty<T, V> node) {
                if (node.isFound && node.member == node.foundMember) return node.found;

                node.isFound = true;
                node.foundMember = node.member;
                node.found = MemberAccess.Find(typeof(T), node.member);
                if (node.found is null) {
                    if (!node.isReported) TransitionLog.Once(ref node.isReported, $"{typeof(T).Name} has no single reachable member \"{node.member}\" with readable and writable access; it is skipped.");
                } else if (node.found.ValueType() != typeof(V)) {
                    if (!node.isReported) TransitionLog.Once(ref node.isReported, $"{typeof(T).Name}.{node.member} is {node.found.ValueType().Name}, not {typeof(V).Name}; it is skipped.");
                    node.found = null;
                }

                return node.found;
            }
        }
    }
}