using System;
using System.Reflection;
using LitMotion;
using UnityEngine;

namespace RiseOn.Transitions.TestFixtures {
    public sealed class LinkerTarget {
        public float Closed { get; set; }
        public float BuildOnly { get; set; }
        public float Embedded { get; set; }
        public float NestedAsset { get; set; }
        public float ReferencedAsset { get; set; }
        public float SameOrder { get; set; }
        public float Instance { get; set; }
        public float Variant { get; set; }
        public float Asset { get; set; }
        public float Controller { get; set; }
        public float Playable { get; set; }
        public float Addressable { get; set; }
        public float Resource { get; set; }
        public LinkerLeaf Child { get; } = new();
        [TransitionMember] private float field;
        [TransitionMember] private float Property { get; set; }
        public float Unused { get; set; }
    }

    public sealed class LinkerLeaf {
        public float Value { get; set; }
    }

    public sealed class LinkerOuter<T> {
        public sealed class Inner<U> {
            public float ĐộMờ { get; set; }
        }
    }

    public static class LinkerProbe {
        public static int Count;

        public static void Apply<T>(object node, string name) where T : class, new() {
            var member = MemberAccess.Find(typeof(T), name) as PropertyInfo;
            if (member is null || !member.CanRead || !member.CanWrite) throw new InvalidOperationException("Missing accessors: " + typeof(T) + "." + name);
            var target = new T();
            var transition = new TransitionUnboundTarget<T>();
            transition.Nodes.Add((ITransitionNode<T>)node);
            transition.Apply(target, 0);
            if ((float)member.GetValue(target) is not 4) throw new InvalidOperationException("Transition did not apply: " + name);
            transition.Apply(target, 1);
            if ((float)member.GetValue(target) is not 0) throw new InvalidOperationException("Transition did not restore: " + name);
            Count++;
        }

        public static MemberInfo ResolveMember<T>(string name, bool readable = false) => readable ? MemberAccess.FindReadable(typeof(T), name) : MemberAccess.Find(typeof(T), name);

        public static object Node<T>(string name) where T : class {
            return new TransitionProperty<T, float>(name, new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear));
        }
    }
}