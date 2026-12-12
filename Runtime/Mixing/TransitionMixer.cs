using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Runtime.ExceptionServices;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transitions {
    /// <summary>
    /// The rest value and simultaneous contributions of each member, grouped by object.<br/>
    /// A member has one rest value, the value captured when a transition first touches it, including Apply(1), however many transitions write it, kept while its object lives; the access is kept with it, so one transition written on many objects binds each once.<br/>
    /// Slots are grouped by object, and a sweep on the main thread checks one object a frame, in turn, dropping those gone: a Unity object once destroyed; any other object once collected, as the mixer holds it weakly, the access included, so it never keeps one alive.
    /// </summary>
    internal static class TransitionMixer {
        private static readonly List<Row> rows = new();
        internal static int RowCount => rows.Count;
        private static readonly Dictionary<Key, int> indices = new();
        private static ConditionalWeakTable<object, OwnerSlots> owners = new();


        private static readonly ConcurrentQueue<Action> pending = new();
        private static PreviewState activePreview;
        private static readonly Queue<Action> reentered = new();
        private static bool isRunning;
        private static long generation;

        // The row the sweep checks next.
        private static int next;
        private static bool isSweepReported;

        /// <summary>
        /// The access to <paramref name="member"/> on <paramref name="owner"/> and its rest value, read now when nothing wrote it yet.
        /// </summary>
        public static PropertySlot<V> GetProperty<T, V>(T owner, MemberInfo member) where T : class {
            var slots = GetRow(owner).Slots;
            for (var i = 0; i < slots.Count; i++) {
                var slot = slots[i] as PropertySlot<V>;
                if (slot is not null && slot.IsFor(member)) {
                    activePreview?.Touch(slot, owner);
                    return slot;
                }
            }

            // First asked of this object: another property may already write the same member, such as what an interface's property runs.
            var writer = MemberAccess.FindWriter(owner.GetType(), member);
            for (var i = 0; i < slots.Count; i++) {
                var slot = slots[i] as PropertySlot<V>;
                if (slot is null || slot.Writer != writer) continue;

                activePreview?.Touch(slot, owner);
                slot.Add(member);
                return slot;
            }

            var created = new PropertySlot<V>(owner, member, writer, MemberAccess.Bind<T, V>(owner, member));
            slots.Add(created);
            activePreview?.Touch(created, owner, true);
            return created;
        }

        /// <summary>
        /// Reads <paramref name="member"/>, one a branch follows, on <paramref name="owner"/>.
        /// </summary>
        public static object Follow(object owner, MemberInfo member) {
            var slots = GetRow(owner).Slots;
            for (var i = 0; i < slots.Count; i++) {
                var slot = slots[i] as HopSlot;
                if (slot is not null && slot.Member == member) {
                    activePreview?.Touch(slot, owner);
                    return slot.Get(owner);
                }
            }

            var created = new HopSlot(owner, member);
            slots.Add(created);
            activePreview?.Touch(created, owner, true);
            return created.Get(owner);
        }

        /// <summary>
        /// The rest value of <paramref name="member"/> on <paramref name="owner"/>, when a transition has written it.
        /// </summary>
        public static bool TryGetRest<V>(object owner, MemberInfo member, out V rest, bool requireContribution = false) {
            if (owner is not null && indices.TryGetValue(Key.Of(owner), out var index)) {
                var writer = MemberAccess.FindWriter(owner.GetType(), member);
                foreach (var slot in rows[index].Slots) {
                    var property = slot as PropertySlot<V>;
                    if (property is null || property.Writer != writer || requireContribution && !property.HasContribution) continue;

                    rest = property.Rest;
                    return true;
                }
            }

            rest = default;
            return false;
        }

        /// <summary>
        /// Forgets every slot when a new runtime session starts.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Clear() {
            while (pending.TryDequeue(out _)) { }
            rows.Clear();
            indices.Clear();
            owners = new ConditionalWeakTable<object, OwnerSlots>();
            next = 0;
            reentered.Clear();
            activePreview = null;
            isRunning = false;
            generation = 0;
            isSweepReported = false;
        }

        // Only deferred calls capture state; the ordinary path invokes a cached delegate with value-type state.
        internal static void Run<T>(T state, Action<T> action) {
            if (isRunning) {
                Enqueue(state, action, activePreview);
                return;
            }

            isRunning = true;
            ExceptionDispatchInfo failure = null;
            try {
                try {
                    action(state);
                } catch (Exception exception) {
                    failure = ExceptionDispatchInfo.Capture(exception);
                }

                while (reentered.Count is not 0) {
                    try {
                        reentered.Dequeue()();
                    } catch (Exception exception) {
                        Debug.LogException(exception);
                    }
                }
            } finally {
                isRunning = false;
            }

            failure?.Throw();

            static void Enqueue(T state, Action<T> action, PreviewState preview) {
                reentered.Enqueue(() => {
                    var previous = activePreview;
                    activePreview = preview;
                    try {
                        action(state);
                    } finally {
                        activePreview = previous;
                    }
                });
            }
        }

        internal static TransitionContext BeginApply(object owner, object scope = null) {
            return new TransitionContext(owner, scope, ++generation);
        }

        internal static void EndApply(TransitionContext context) {
            if (!owners.TryGetValue(context.Owner, out var owned)) return;

            var bucket = owned.all;
            if (context.Scope is not null && !owned.scopes.TryGetValue(context.Scope, out bucket)) return;

            // Cleanup removes entries by moving the last slot into their place.
            for (var i = bucket.slots.Count - 1; i is >= 0; i--) {
                var (slot, key) = bucket.slots[i];
                if (activePreview is not null && !activePreview.Applied(slot)) continue;

                var target = key.IsGone ? null : key.Target;
                activePreview?.Touch(slot, target);
                slot.CleanApply(target, context);
            }
        }

        public static void Release(object owner, Func<bool> isCurrent = null) {
            Run((owner, isCurrent), static state => {
                var (owner, isCurrent) = state;
                if (isCurrent is not null && !isCurrent()) return;

                if (!owners.TryGetValue(owner, out var owned)) return;

                owned.releaseVersion++;
                for (var i = owned.all.slots.Count - 1; i is >= 0; i--) {
                    var (slot, key) = owned.all.slots[i];
                    slot.Clean(key.IsGone ? null : key.Target, owner, null, false);
                }
            });
        }

        public static void Release(object owner, object node, object target) {
            TransitionMixer.Run((owner, node, target), static state => {
                var (owner, node, target) = state;
                if (target is null || !indices.TryGetValue(Key.Of(target), out var index)) return;

                var alive = rows[index].Key.IsGone ? null : target;
                foreach (var slot in rows[index].Slots) slot.Clean(alive, owner, node, false);
            });
        }

        public static void ReleaseNode(object owner, object node) {
            TransitionMixer.Run((owner, node), static state => {
                var (owner, node) = state;
                foreach (var row in rows) {
                    var target = row.Key.IsGone ? null : row.Key.Target;
                    foreach (var slot in row.Slots) slot.Clean(target, owner, node, false);
                }
            });
        }

        private static Row GetRow(object owner) {
            if (indices.TryGetValue(Key.Of(owner), out var index)) return rows[index];

            var row = new Row(Key.Held(owner));
            indices.Add(row.Key, rows.Count);
            rows.Add(row);
            return row;
        }

        // Rows only come in between two steps, so the sweep never misses one, nor checks one twice in a step.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        internal static void StartSweep() {
            SweepAsync(Application.exitCancellationToken).Forget();

            static async UniTaskVoid SweepAsync(CancellationToken ct) {
                while (!await UniTask.Yield(PlayerLoopTiming.Update, ct).SuppressCancellationThrow()) {
                    try {
                        Sweep();
                    } catch (Exception exception) {
                        if (!isSweepReported) TransitionLog.Once(ref isSweepReported, $"Mixer sweep failed: {exception.GetBaseException().Message}");
                    }
                }
            }
        }

        internal static void OnMainThread(Action action) {
            if (PlayerLoopHelper.IsMainThread) action();
            else pending.Enqueue(action);
        }

        // Every cleanup failure is isolated, including queued cancellations.
        internal static void Sweep() {
            TransitionMixer.Run(0, static _ => {
                while (pending.TryDequeue(out var action)) action();
                if (rows.Count is 0) return;
                if (next >= rows.Count) next = 0;

                if (rows[next].Key.IsGone) RemoveAt(next);
                else {
                    var row = rows[next++];
                    var target = row.Key.Target;
                    if (target is not null) foreach (var slot in row.Slots) slot.Clean(target, null, null, true);
                }
            });
        }

        // The last row takes the removed row's place, which the sweep checks next.
        private static void RemoveAt(int index) {
            foreach (var slot in rows[index].Slots) slot.Forget();
            indices.Remove(rows[index].Key);

            var last = rows.Count - 1;
            if (index != last) {
                rows[index] = rows[last];
                indices[rows[index].Key] = index;
            }

            rows.RemoveAt(last);
        }

        internal static PreviewState SnapshotPreview(IEnumerable<(object Instance, MemberInfo Member)> writes, IEnumerable<object> owners) {
            return new PreviewState(writes, owners);
        }

        internal sealed class PreviewState {
            private readonly HashSet<Slot> createdSlots = new();
            private readonly HashSet<Slot> applied = new();
            private readonly HashSet<Row> originalRows = new();
            private readonly Dictionary<Slot, Action> restore = new();

            internal PreviewState(IEnumerable<(object Instance, MemberInfo Member)> writes, IEnumerable<object> owners) {
                var members = new List<(object Instance, MemberInfo Member)>(writes);
                foreach (var row in rows) {
                    originalRows.Add(row);
                    var target = row.Key.Target;
                    foreach (var slot in row.Slots) {
                        var affected = false;
                        foreach (var (instance, member) in members) {
                            if (ReferenceEquals(instance, target) && slot.IsFor(member)) affected = true;
                        }

                        if (affected) Touch(slot, target);
                    }
                }
            }

            internal void Touch(Slot slot, object target, bool isCreated = false) {
                if (activePreview == this) {
                    applied.Add(slot);
                    if (isCreated) createdSlots.Add(slot);
                }
                if (restore.ContainsKey(slot)) return;

                restore.Add(slot, slot.Capture(target));
            }

            internal bool Applied(Slot slot) { return applied.Contains(slot); }

            internal void Apply(Action<float> apply, float t) {
                var previous = activePreview;
                activePreview = this;
                try {
                    apply(t);
                } finally {
                    activePreview = previous;
                }
            }

            internal void Restore(Action beforeRestore = null) {
                Run((preview: this, beforeRestore), static state => {
                    var (preview, beforeRestore) = state;
                    beforeRestore?.Invoke();
                    foreach (var entry in preview.restore) {
                        if (entry.Value is null) continue;

                        entry.Key.Restore(entry.Value);
                    }

                    for (var i = rows.Count - 1; i is >= 0; i--) {
                        var row = rows[i];
                        row.Slots.RemoveAll(preview.createdSlots.Contains);
                        if (row.Slots.Count is 0 && !preview.originalRows.Contains(row)) RemoveAt(i);
                    }
                });
            }
        }

        // Neither the owner index nor its scope buckets keep their keys alive.
        internal sealed class OwnerSlots {
            internal readonly WeakReference<object> owner;
            internal long releaseVersion;
            internal readonly SlotIndex all = new();
            internal readonly ConditionalWeakTable<object, SlotIndex> scopes = new();

            public OwnerSlots(object owner) {
                this.owner = new WeakReference<object>(owner);
            }

            public SlotIndex Add(Slot slot, Key target, object scope) {
                all.Add(slot, target);
                if (scope is null) return null;

                var bucket = scopes.GetValue(scope, static _ => new SlotIndex());
                bucket.Add(slot, target);
                return bucket;
            }

            public void Remove(Slot slot, SlotIndex bucket) {
                all.Remove(slot);
                bucket?.Remove(slot);
            }
        }

        internal sealed class SlotIndex {
            internal readonly List<(Slot Slot, Key Target)> slots = new();
            private readonly Dictionary<Slot, (int Index, int Count)> indices = new();

            public void Add(Slot slot, Key target) {
                if (indices.TryGetValue(slot, out var entry)) {
                    indices[slot] = (entry.Index, entry.Count + 1);
                    return;
                }

                indices.Add(slot, (slots.Count, 1));
                slots.Add((slot, target));
            }

            public void Remove(Slot slot) {
                var entry = indices[slot];
                if (entry.Count is > 1) {
                    indices[slot] = (entry.Index, entry.Count - 1);
                    return;
                }

                var last = slots.Count - 1;
                if (entry.Index != last) {
                    var moved = slots[last];
                    slots[entry.Index] = moved;
                    indices[moved.Slot] = (entry.Index, indices[moved.Slot].Count);
                }

                slots.RemoveAt(last);
                indices.Remove(slot);
            }
        }

        private sealed class Row {
            public readonly Key Key;
            public readonly List<Slot> Slots = new();

            public Row(Key key) {
                Key = key;
            }
        }

        // An object as the mixer knows it, by reference, as a Unity object equals any other destroyed one, which would mix their rows up.
        // A row holds a Unity object as it is, and any other object weakly; a lookup holds the object it looks for.
        // Two keys are the same object when they hold it, or are the same weak hold of one collected since.
        internal readonly struct Key : IEquatable<Key> {
            private readonly object held;
            private readonly WeakReference<object> weak;
            private readonly int hash;

            private Key(object held, WeakReference<object> weak, int hash) {
                this.held = held;
                this.weak = weak;
                this.hash = hash;
            }

            public static Key Of(object owner) {
                return new Key(owner, null, RuntimeHelpers.GetHashCode(owner));
            }

            public static Key Held(object owner) {
                return !ReferenceEquals(owner as Object, null) ? Of(owner) : new Key(null, new WeakReference<object>(owner), RuntimeHelpers.GetHashCode(owner));
            }

            public bool IsGone {
                get {
                    if (weak is not null) return !weak.TryGetTarget(out _);

                    var unity = held as Object;
                    return !ReferenceEquals(unity, null) && !unity;
                }
            }

            public bool Equals(Key other) {
                if (weak is not null && ReferenceEquals(weak, other.weak)) return true;

                var target = Target;
                return target is not null && ReferenceEquals(target, other.Target);
            }

            public override bool Equals(object obj) {
                return obj is not null && obj.GetType() == typeof(Key) && Equals((Key)obj);
            }

            public override int GetHashCode() {
                return hash;
            }

            public object Target => weak is null ? held : weak.TryGetTarget(out var target) ? target : null;
        }

        public abstract class Slot {
            private bool isCleanupReported;

            public void Clean(object target, object owner, object node, bool sweep) {
                try {
                    if (sweep) Sweep(target);
                    else Release(target, owner, node);
                } catch (Exception exception) {
                    if (!isCleanupReported) TransitionLog.Once(ref isCleanupReported, $"Mixer cleanup could not write a slot: {exception.GetBaseException().Message}");
                }
            }

            public void Restore(Action restore) {
                try {
                    restore();
                } catch (Exception exception) {
                    if (!isCleanupReported) TransitionLog.Once(ref isCleanupReported, $"Mixer cleanup could not restore a slot: {exception.GetBaseException().Message}");
                }
            }

            public void CleanApply(object target, TransitionContext context) {
                try {
                    SweepApply(target, context);
                } catch (Exception exception) {
                    if (!isCleanupReported) TransitionLog.Once(ref isCleanupReported, $"Mixer cleanup could not write a slot: {exception.GetBaseException().Message}");
                }
            }

            public virtual void SweepApply(object target, TransitionContext context) { }
            public virtual Action Capture(object target) { return null; }
            public virtual bool HasOwner(HashSet<object> owners) { return false; }
            public virtual void Submit(object target, object node, object owner, TransitionVelocity velocity, object scope = null, long generation = 0) { }
            public virtual void Release(object target, object owner, object node) { }
            public virtual void Sweep(object target) { }
            public virtual void Forget() { }
            public virtual bool IsFor(MemberInfo member) { return false; }
        }

        // One written member of an object, whichever property writes it: the method it runs tells them apart, not their name,
        // as a property hidden with new and two interfaces sharing a name write different members.
        public sealed class PropertySlot<V> : Slot {
            public readonly MemberInfo Writer;
            public readonly IMemberAccess<V> Access;
            public V Rest { get; private set; }

            private readonly List<MemberInfo> members;
            private static readonly Func<V, V, bool> areEqual;
            private static readonly IAffine<V> affine;
            private static readonly IRotation<V> rotation;
            internal readonly List<Contribution> contributions = new();
            private V lastWritten;
            private bool hasWritten;
            private bool isExternalReported;

            static PropertySlot() {
                if (typeof(IEquatable<V>).IsAssignableFrom(typeof(V))) {
                    areEqual = EqualityComparer<V>.Default.Equals;
                } else if ((affine = Operation<IAffine<V>>.Instance) is not null) {
                    areEqual = static (first, second) => CompareAffine(first, second, affine);
                } else if ((rotation = Operation<IRotation<V>>.Instance) is not null) {
                    areEqual = static (first, second) => rotation.Log(first).Equals(rotation.Log(second));
                } else {
                    areEqual = EqualityComparer<V>.Default.Equals;
                }

                static bool CompareAffine(V first, V second, IAffine<V> operation) {
                    for (var channel = 0; channel < operation.Channels; channel++) {
                        if (!operation.Read(first, channel).Equals(operation.Read(second, channel))) return false;
                    }

                    return true;
                }
            }

            public PropertySlot(object owner, MemberInfo member, MemberInfo writer, IMemberAccess<V> access) {
                members = new List<MemberInfo>(1) { member };
                Writer = writer;
                Access = access;
                Rest = access.Get(owner);
            }

            internal bool HasContribution {
                get {
                    foreach (var contribution in contributions) {
                        if (contribution.IsActive) return true;
                    }

                    return false;
                }
            }

            public override bool HasOwner(HashSet<object> owners) {
                foreach (var contribution in contributions) {
                    if (contribution.owner.TryGetTarget(out var owner) && owners.Contains(owner)) return true;
                }

                return false;
            }

            public override Action Capture(object target) {
                var rest = Rest;
                var written = lastWritten;
                var didWrite = hasWritten;
                var reported = isExternalReported;
                var savedMembers = members.ToArray();
                var saved = new List<Contribution>();
                foreach (var contribution in contributions) {
                    object scope = null;
                    contribution.scope?.TryGetTarget(out scope);
                    saved.Add(new Contribution(contribution.node, contribution.owned, contribution.velocity, scope is null ? null : new WeakReference<object>(scope), contribution.generation));
                }

                var value = Access.Get(target);
                return () => {
                    Rest = rest;
                    lastWritten = written;
                    hasWritten = didWrite;
                    isExternalReported = reported;
                    members.Clear();
                    members.AddRange(savedMembers);
                    Forget();
                    var unity = target as Object;
                    if (!ReferenceEquals(unity, null) && !unity) return;

                    var released = false;
                    foreach (var contribution in saved) {
                        if (contribution.releaseVersion != contribution.owned.releaseVersion || contribution.IsGone) {
                            released |= contribution.IsActive;
                            continue;
                        }

                        contributions.Add(contribution);
                    }

                    var key = GetRow(target).Key;
                    foreach (var contribution in contributions) {
                        object scope = null;
                        contribution.scope?.TryGetTarget(out scope);
                        contribution.bucket = contribution.owned.Add(this, key, scope);
                    }

                    if (released) {
                        hasWritten = false;
                        Recompute(target);
                    } else {
                        Access.Set(target, value);
                    }
                };
            }

            public override bool IsFor(MemberInfo member) {
                for (var i = 0; i < members.Count; i++) {
                    if (members[i] == member) return true;
                }

                return false;
            }

            public void SetRest(object target, V value) {
                Rest = value;
                // An intentional rest update acknowledges the member's current value.
                hasWritten = false;
                Recompute(target);
            }

            public override void Submit(object target, object node, object owner, TransitionVelocity velocity, object scope = null, long generation = 0) {
                for (var i = 0; i < contributions.Count; i++) {
                    var contribution = contributions[i];
                    if (!contribution.MatchesNode(node) || !contribution.owner.TryGetTarget(out var root) || !ReferenceEquals(root, owner)) continue;

                    object previous = null;
                    contribution.scope?.TryGetTarget(out previous);
                    if (!ReferenceEquals(previous, scope) || scope is null && contribution.scope is not null) {
                        contribution.owned.Remove(this, contribution.bucket);
                        contribution.bucket = contribution.owned.Add(this, GetRow(target).Key, scope);
                        if (scope is null) contribution.scope = null;
                        else if (contribution.scope is null) contribution.scope = new WeakReference<object>(scope);
                        else contribution.scope.SetTarget(scope);
                    }
                    contribution.generation = generation;
                    var changed = contribution.IsActive || !velocity.IsZero;
                    contribution.velocity = velocity;
                    if (changed) Recompute(target);
                    return;
                }

                if (!owners.TryGetValue(owner, out var owned)) {
                    owned = new OwnerSlots(owner);
                    owners.Add(owner, owned);
                }

                var created = new Contribution(new WeakReference<object>(node), owned, velocity, scope is null ? null : new WeakReference<object>(scope), generation);
                created.bucket = owned.Add(this, GetRow(target).Key, scope);
                contributions.Add(created);
                if (!velocity.IsZero) Recompute(target);
            }

            public override void SweepApply(object target, TransitionContext context) {
                var changed = false;
                for (var i = contributions.Count - 1; i is >= 0; i--) {
                    var contribution = contributions[i];
                    if (!contribution.owner.TryGetTarget(out var root) || !ReferenceEquals(root, context.Owner)) continue;
                    if (context.Scope is not null && (contribution.scope is null || !contribution.scope.TryGetTarget(out var scope) || !ReferenceEquals(scope, context.Scope))) continue;
                    if (contribution.generation == context.Generation) continue;

                    changed |= RemoveContribution(i);
                }

                if (changed && target is not null) Recompute(target);
            }

            public override void Release(object target, object owner, object node) {
                var changed = false;
                for (var i = contributions.Count - 1; i is >= 0; i--) {
                    var contribution = contributions[i];
                    if (!contribution.owner.TryGetTarget(out var held) || !ReferenceEquals(held, owner)
                        || node is not null && !contribution.MatchesNode(node)) continue;

                    changed |= RemoveContribution(i);
                }

                if (changed && target is not null) Recompute(target);
            }

            public override void Sweep(object target) {
                var changed = false;
                for (var i = contributions.Count - 1; i is >= 0; i--) {
                    if (!contributions[i].IsGone) continue;

                    changed |= RemoveContribution(i);
                }

                if (changed) Recompute(target);
            }

            public override void Forget() {
                for (var i = contributions.Count - 1; i is >= 0; i--) RemoveContribution(i);
            }

            private bool RemoveContribution(int index) {
                var contribution = contributions[index];
                contributions.RemoveAt(index);
                contribution.owned.Remove(this, contribution.bucket);
                return contribution.IsActive;
            }

            private void Recompute(object target) {
                if (!isExternalReported && hasWritten && !areEqual(Access.Get(target), lastWritten)) {
                    var member = members[0];
                    if (!isExternalReported) TransitionLog.Once(ref isExternalReported, $"{member.DeclaringType?.Name}.{member.Name} on {target} was changed outside RiseOn Transitions after a transition wrote it; the next write of the mix overwrites it. Use TransitionRest.Set to change its rest value.");
                }

                var sum = default(TransitionVelocity);
                for (var i = 0; i < contributions.Count; i++) sum += contributions[i].velocity;
                Access.Set(target, sum.IsZero ? Rest : TransitionMix.Apply(Rest, sum));
                lastWritten = Access.Get(target);
                hasWritten = true;
            }

            public void Add(MemberInfo member) {
                members.Add(member);
            }
        }

        internal sealed class Contribution {
            internal readonly WeakReference<object> node;
            internal readonly WeakReference<object> owner;
            internal readonly OwnerSlots owned;
            internal readonly long releaseVersion;
            internal TransitionVelocity velocity;
            internal WeakReference<object> scope;
            internal SlotIndex bucket;
            internal long generation;

            internal bool IsActive => !velocity.IsZero;

            internal bool IsGone => !owner.TryGetTarget(out _);

            internal bool MatchesNode(object candidate) {
                return node.TryGetTarget(out var target) && ReferenceEquals(target, candidate);
            }

            public Contribution(WeakReference<object> node, OwnerSlots owned, TransitionVelocity velocity, WeakReference<object> scope = null, long generation = 0) {
                this.node = node;
                this.owned = owned;
                releaseVersion = owned.releaseVersion;
                owner = owned.owner;
                this.velocity = velocity;
                this.scope = scope;
                this.generation = generation;
            }
        }

        private sealed class HopSlot : Slot {
            public readonly MemberInfo Member;

            private readonly Func<object, object> getter;

            public HopSlot(object owner, MemberInfo member) {
                Member = member;
                getter = MemberAccess.BindReadable(owner, member);
            }

            public object Get(object owner) {
                return getter(owner);
            }
        }
    }
}