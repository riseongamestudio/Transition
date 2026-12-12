using System;
using System.Reflection;
using System.Linq;
using System.Linq.Expressions;
using LitMotion;
using RiseOn.Transitions;
using UnityEngine;

internal interface IPlayerContract {
    [TransitionMember] internal float Value { get; set; }
}

internal interface IPlayerPathContract {
    PlayerPathLeaf Child { get; }
}

internal sealed class PlayerPathLeaf {
    [TransitionMember] public float Value { get; set; } = 10;
}

internal sealed class PlayerPathStep {
    public PlayerPathLeaf Child { get; } = new();
}

internal sealed class PlayerPathCollision : IPlayerPathContract {
    public PlayerPathStep IPlayerPathContract { get; } = new();
    [TransitionMember] PlayerPathLeaf IPlayerPathContract.Child { get; } = new();
}

internal static class MemberPlayerProbe {
    private sealed class Holder : IPlayerContract {
        [TransitionMember] private float field;
        [TransitionMember] private float Property { get; set; }
        float IPlayerContract.Value { get; set; }
    }

    private sealed class AssetHolder : ScriptableObject {
        [TransitionMember] private float field;
        [TransitionMember] private float Property { get; set; }
    }

    public static int Run() {
        try {
            var holder = new Holder();
            Check(holder, "field", 10f);
            Check(holder, "Property", 20f);
            Check<IPlayerContract>(holder, nameof(IPlayerContract.Value), 30f);
            var asset = ScriptableObject.CreateInstance<AssetHolder>();
            try {
                Check(asset, "field", 40f);
                Check(asset, "Property", 50f);
            } finally {
                UnityEngine.Object.Destroy(asset);
            }

            CheckBranch(true);
            CheckBranch(false);
            Debug.Log("PART_A_PLAYER_PASS private field/property and explicit internal interface; reference and Unity holders; rest restored");
            return 7;
        } catch (Exception exception) {
            Debug.LogException(exception);
            throw;
        }

        static void CheckBranch(bool explicitMember) {
            var target = new PlayerPathCollision();
            var transition = new TransitionUnboundTarget<PlayerPathCollision>();
            TransitionBranch<PlayerPathCollision, PlayerPathLeaf> branch;
            if (explicitMember) {
                var member = RiseOn.Transitions.TestFixtures.LinkerProbe.ResolveMember<PlayerPathCollision>(nameof(IPlayerPathContract) + "%2E" + nameof(IPlayerPathContract.Child), true);
                var parameter = Expression.Parameter(typeof(PlayerPathCollision), "target");
                branch = transition.Branch(Expression.Lambda<Func<PlayerPathCollision, PlayerPathLeaf>>(Expression.MakeMemberAccess(parameter, member), parameter));
            } else {
                branch = transition.Branch(holder => holder.IPlayerPathContract.Child);
                if (branch.Path is not "IPlayerPathContract.Child") throw new InvalidOperationException($"Changed plain path: {branch.Path}");
            }

            branch.Nodes.Add(new TransitionProperty<PlayerPathLeaf, float>("Value", new AdditionModifier<object, float>(new ConstantSource<float>(4), Ease.Linear)));
            var selected = explicitMember ? ((IPlayerPathContract)target).Child : target.IPlayerPathContract.Child;
            var untouched = explicitMember ? target.IPlayerPathContract.Child : ((IPlayerPathContract)target).Child;
            if (ReferenceEquals(selected, untouched)) throw new InvalidOperationException("The collision fixture needs independent objects.");

            foreach (var t in new[] { 0f, .5f, 1f }) {
                transition.Apply(target, t);
                var expected = 10 + 4 * (1 - t);
                if (selected.Value != expected || untouched.Value is not 10) throw new InvalidOperationException($"Branch {branch.Path} at {t}: selected={selected.Value}, untouched={untouched.Value}");
                Debug.Log($"PART_A_BRANCH_STEP {branch.Path} t={t}: selected={selected.Value}, untouched={untouched.Value}");
            }

            if (explicitMember && !branch.Path.Contains("%2E")) throw new InvalidOperationException($"Unencoded explicit step: {branch.Path}");
            Debug.Log($"PART_A_BRANCH_PASS {branch.Path}: 10 -> 14 -> 12 -> 10; untouched=10");
        }

        static void Check<T>(T target, string name, float rest) where T : class {
            var found = RiseOn.Transitions.TestFixtures.LinkerProbe.ResolveMember<T>(name);
            var members = found is null ? Array.Empty<MemberInfo>() : new[] { found };
            if (members.Length is not 1) throw new InvalidOperationException($"Missing member {typeof(T)}.{name}");

            var member = members[0];
            Write(member, target, rest);
            var transition = new TransitionUnboundTarget<T>();
            transition.Nodes.Add(new TransitionProperty<T, float>(name, new AdditionModifier<object, float>(new ConstantSource<float>(4f), Ease.Linear)));
            transition.Apply(target, 0f);
            Expect(Read(member, target), rest + 4f);
            transition.Apply(target, .5f);
            Expect(Read(member, target), rest + 2f);
            transition.Apply(target, 1f);
            Expect(Read(member, target), rest);
            Debug.Log($"PART_A_MEMBER_PASS {typeof(T).Name}.{name}: {rest} -> {rest + 4f} -> {rest + 2f} -> {rest}");

            static float Read(MemberInfo member, T target) {
                return (float)(member is FieldInfo field ? field.GetValue(target) : ((PropertyInfo)member).GetValue(target));
            }

            static void Write(MemberInfo member, T target, float value) {
                if (member is FieldInfo field) field.SetValue(target, value);
                else ((PropertyInfo)member).SetValue(target, value);
            }

            static void Expect(float actual, float expected) {
                if (actual != expected) throw new InvalidOperationException($"Expected {expected}, got {actual}");
            }
        }
    }
}