using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class TransitionEquivalentCallbackTests {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] routes = {"BoundMove","BoundRemove","UnboundMove","UnboundRemove","TargetMove","TargetRemove","BranchMove","BranchRemove","TargetAdd","BranchAdd","NoneNode","NoneTarget","TargetPreset","TargetChange","TargetReplace","TargetObject","AssignedAsset","AssignedTarget","SuppliedAsset","AssignedSource","SuppliedSource"};
        static IEnumerable<TestCaseData> Routes() => routes.Select(r => new TestCaseData(r).SetName("{m}_"+r));
        static IEnumerable<TestCaseData> Revocations() => routes.SelectMany(r => Enumerable.Range(0,3).Select(m => new TestCaseData(r,m).SetName("{m}_"+r+new[]{"Disabled","Reenabled","Disposed"}[m])));
        GameObject root;
        StaleCallbackHost host;
        AssetTarget target,other;
        PropertyTree tree;
        object drawer;
        InspectorProperty property;
        TransitionInput input;
        bool oldEnabled;
        readonly List<IDisposable> captures = new();
        readonly List<object> drawers = new();
        string route;
        TransitionSingle asset;
        string before;
        [SetUp] public void Setup() {
            EditorResourcesAttribute.current ??= new ResourceScope();
            oldEnabled=GUI.enabled;GUI.enabled=true;
            root=EditorResourcesAttribute.Keep(new GameObject("Equivalent production callback owner"));
            host=root.AddComponent<StaleCallbackHost>();target=root.AddComponent<AssetTarget>();other=root.AddComponent<AssetTarget>();
            host.target=new TransitionTarget<AssetTarget>(target);
            tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));tree.UpdateTree();
        }
        [TearDown] public void Teardown() {
            try { foreach(var capture in captures)capture.Dispose(); foreach(var value in drawers)if(value is IDisposable owned)owned.Dispose(); }
            finally {captures.Clear();drawers.Clear();GUI.enabled=oldEnabled;}
        }
        static TransitionInput Input(object owner) => DrawerAccess.Input(owner);
        object Make(Type type,InspectorProperty prop) {
            var value=Activator.CreateInstance(type);drawers.Add(value);
            ((OdinDrawer)value).Initialize(prop);
            Input(value).Update(prop);return value;
        }
        void Bind(string selected) {
            route=selected; var name=selected.StartsWith("Bound")?nameof(host.transition): selected.StartsWith("Unbound")?nameof(host.unbound): selected.StartsWith("Target")?nameof(host.target): selected.StartsWith("Branch")?nameof(host.branch): selected=="NoneNode"?nameof(host.noneNode):selected=="NoneTarget"?nameof(host.noneTarget):selected.StartsWith("Assigned")?nameof(host.assigned):nameof(host.supplied);
            if(selected.EndsWith("Move")||selected.EndsWith("Remove")) {
                if(name==nameof(host.transition)) {host.transition.Add(target,"first");host.transition.Add(other,"second");}
                else if(name==nameof(host.unbound)) {host.unbound.Add(v=>v.Value,Modifier(1));host.unbound.Add(v=>v.Value,Modifier(2));}
                else if(name==nameof(host.target)) {host.target.Add(v=>v.Value,Modifier(1));host.target.Add(v=>v.Value,Modifier(2));}
                else {host.branch.Nodes.Add(new TransitionProperty<Transform,Vector3>("localPosition",new AdditionModifier<object,Vector3>(new ConstantSource<Vector3>(Vector3.one),LitMotion.Ease.Linear)));host.branch.Nodes.Add(null);}
            }
            if(selected=="AssignedTarget") {asset=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());asset.Set(new TransitionUnboundTarget<AssetTarget>());host.assigned.Asset=asset;}
            tree.UpdateTree();property=tree.GetPropertyAtPath(name);
            var type=name==nameof(host.transition)?typeof(TransitionDrawer):name==nameof(host.unbound)?typeof(TransitionUnboundTargetDrawer<AssetTarget>):name==nameof(host.target)?typeof(TransitionTargetDrawer<AssetTarget>):name==nameof(host.branch)?typeof(TransitionBranchDrawer<Transform,Transform>):name==nameof(host.noneNode)?typeof(NoneNodeDrawer<AssetTarget>):name==nameof(host.noneTarget)?typeof(NoneTargetDrawer):name==nameof(host.assigned)?typeof(AssignedTransitionDrawer):typeof(SuppliedTransitionDrawer<AssetTarget>);
            drawer=Make(type,property);input=Input(drawer);before=State();
        }
        static AdditionModifier<object,float> Modifier(float value) => new(new ConstantSource<float>(value),LitMotion.Ease.Linear);
        IList Queue() {
            for(var type=tree.GetType();type!=null;type=type.BaseType) {var field=type.GetField("delayedRepaintActions",Instance|BindingFlags.DeclaredOnly);if(field!=null)return (IList)field.GetValue(tree);}
            throw new InvalidOperationException("Odin actual repaint queue contract changed.");
        }
        void Drain() {var queue=Queue();var actions=queue.Cast<Action>().ToArray();queue.Clear();foreach(var action in actions)action();}
        void Revoke(int mode) {
            if(mode==2) {if(drawer is IDisposable owned)owned.Dispose();return;}
            GUI.enabled=false;input?.Update(property);
            if(mode==1) {GUI.enabled=true;input?.Update(property);}
        }
        string State() {
            if(route.StartsWith("Bound"))return string.Join(",",host.transition.Targets.Select(v=>v.Label));
            if(route.StartsWith("Unbound"))return string.Join(",",host.unbound.nodes.Select(v=>v==null?"null":System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v).ToString()));
            if(route.StartsWith("Target"))return host.target.TargetType.FullName+":"+(host.target.Target?(Object)host.target.Target:null)?.GetHashCode()+":"+string.Join(",",host.target.Nodes.Select(v=>v==null?"null":System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v).ToString()));
            if(route.StartsWith("Branch"))return string.Join(",",host.branch.Nodes.Select(v=>v==null?"null":System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(v).ToString()));
            if(route=="NoneNode")return host.noneNode?.GetType().FullName??"null";
            if(route=="NoneTarget")return host.noneTarget?.GetType().FullName??"null";
            if(route=="AssignedAsset")return host.assigned.Asset?host.assigned.Asset.GetHashCode().ToString():"null";
            if(route=="AssignedTarget")return host.assigned.Target?host.assigned.Target.GetHashCode().ToString():"null";
            if(route=="SuppliedAsset")return host.supplied.Asset?host.supplied.Asset.GetHashCode().ToString():"null";
            return (route=="AssignedSource"?host.assigned.Source:host.supplied.Source).ToString();
        }
        T Keep<T>(T capture) where T:IDisposable {captures.Add(capture);return capture;}
        static Rect Under => new(0,0,200,20);
        Action<int,int> MoveRequest() => drawer switch {
            TransitionDrawer value => TransitionDrawer.MoveRequest(value),
            TransitionUnboundTargetDrawer<AssetTarget> value => TransitionUnboundTargetDrawer<AssetTarget>.MoveRequest(value),
            TransitionTargetDrawer<AssetTarget> value => TransitionTargetDrawer<AssetTarget>.MoveRequest(value),
            TransitionBranchDrawer<Transform,Transform> value => TransitionBranchDrawer<Transform,Transform>.MoveRequest(value),
            _ => throw new InvalidOperationException("No list on " + drawer.GetType())
        };
        Action<int> RemoveRequest() => drawer switch {
            TransitionDrawer value => TransitionDrawer.RemoveRequest(value),
            TransitionUnboundTargetDrawer<AssetTarget> value => TransitionUnboundTargetDrawer<AssetTarget>.RemoveRequest(value),
            TransitionTargetDrawer<AssetTarget> value => TransitionTargetDrawer<AssetTarget>.RemoveRequest(value),
            TransitionBranchDrawer<Transform,Transform> value => TransitionBranchDrawer<Transform,Transform>.RemoveRequest(value),
            _ => throw new InvalidOperationException("No list on " + drawer.GetType())
        };
        Action Open() {
            if(route.EndsWith("Move")) {var move=MoveRequest();return ()=>move(0,1);}
            if(route.EndsWith("Remove")) {var remove=RemoveRequest();return ()=>remove(0);}
            if(route=="TargetAdd"||route=="BranchAdd"||route=="NoneNode") {
                var picker=Keep(new CapturedPicker<NodeUtils.Pick>());
                if(route=="NoneNode")NoneNodeDrawer<AssetTarget>.ShowPicker((NoneNodeDrawer<AssetTarget>)drawer,Under);
                else if(route=="TargetAdd")TransitionTargetDrawer<AssetTarget>.ShowAdd((TransitionTargetDrawer<AssetTarget>)drawer,Under);
                else TransitionBranchDrawer<Transform,Transform>.ShowAdd((TransitionBranchDrawer<Transform,Transform>)drawer,Under);
                var name=route=="BranchAdd"?"localPosition":nameof(AssetTarget.Value);
                var choice=picker.Choices.Select(c=>c.Value).Single(v=>v!=null&&!v.IsBranch&&v.Member.Name==name);
                Assert.That(picker.Opens,Is.EqualTo(1));return ()=>picker.Select(choice);
            }
            if(route=="NoneTarget"||route=="TargetChange"||route=="TargetReplace") {
                var picker=Keep(new CapturedPicker<(Object Holder,Type Type)>());
                if(route=="NoneTarget")NoneTargetDrawer.ShowPicker((NoneTargetDrawer)drawer,Under);else TransitionTargetDrawer<AssetTarget>.ShowType((TransitionTargetDrawer<AssetTarget>)drawer,Under,route=="TargetReplace");
                Assert.That(picker.Opens,Is.EqualTo(1));return ()=>picker.Select((other,typeof(AssetTarget)));
            }
            if(route=="TargetPreset") {
                var picker=Keep(new CapturedPicker<TransitionTargetPreset>());TransitionTargetDrawer<AssetTarget>.ShowPresets((TransitionTargetDrawer<AssetTarget>)drawer,Under);
                var preset=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionTargetPreset>());preset.name="Native target preset";
                var role=new TransitionTarget<AssetTarget>(null);role.Add(v=>v.Value,Modifier(4));preset.target=role;
                Assert.That(picker.Opens,Is.EqualTo(1));return ()=>picker.Select(preset);
            }
            if(route=="TargetObject") {var picked=TransitionTargetDrawer<AssetTarget>.ObjectPicked((TransitionTargetDrawer<AssetTarget>)drawer);return ()=>picked(new Object[]{other});}
            if(route=="AssignedTarget") {
                var picker=Keep(new CapturedPicker<Object>());TransitionFieldDrawing.OpenTarget(property,asset,Under,input);Assert.That(picker.Opens,Is.EqualTo(1));return ()=>picker.Select(other);
            }
            if(route.EndsWith("Source")) {
                var pick=TransitionFieldDrawing.SourcePicked(property,input);return ()=>pick(TransitionSource.Custom);
            }
            {
                var picker=Keep(new CapturedPicker<(TransitionAsset Asset,bool Create)>());
                bool assigned=route=="AssignedAsset";TransitionFieldDrawing.OpenAsset(property,assigned?null:typeof(AssetTarget),assigned,Under,input);
                var value=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());if(assigned)value.Set(new TransitionUnboundTarget<GameObject>());else value.Set(new TransitionUnboundTarget<AssetTarget>());
                Assert.That(picker.Opens,Is.EqualTo(1));return ()=>picker.Select((value,false));
            }
        }
        [TestCaseSource(nameof(Revocations))]public void RevokeBeforeCompletion(string selected,int mode) {
            Bind(selected);var pick=Open();int count=Queue().Count;Revoke(mode);pick();
            Assert.That(Queue().Count,Is.EqualTo(count),"Revoked owner must not enqueue.");Drain();Assert.That(State(),Is.EqualTo(before),"Revoked completion mutated the real serialization owner.");
        }
        [TestCaseSource(nameof(Revocations))]public void RevokeQueuedWork(string selected,int mode) {
            Bind(selected);var pick=Open();int count=Queue().Count;pick();
            // Original field picker paths are immediate. They have no deferred
            // interval after selection; only the before-completion cell applies.
            if(Queue().Count==count) {Assert.That(State(),Is.Not.EqualTo(before),"Valid immediate baseline operation must mutate.");return;}
            Assert.That(State(),Is.EqualTo(before));Revoke(mode);Drain();Assert.That(State(),Is.EqualTo(before),"Queued stale edit mutated its owner.");
        }
        [TestCaseSource(nameof(Routes))]public void ValidOperationRunsOnce(string selected) {
            Bind(selected);var pick=Open();pick();Drain();Assert.That(State(),Is.Not.EqualTo(before));var after=State();Drain();Assert.That(State(),Is.EqualTo(after));
        }
        [TestCaseSource(nameof(Routes))]public void FreshRequestAfterReenable(string selected) {
            Bind(selected);var stale=Open();Revoke(1);stale();Drain();Assert.That(State(),Is.EqualTo(before));foreach(var c in captures)c.Dispose();captures.Clear();
            var fresh=Open();fresh();Drain();Assert.That(State(),Is.Not.EqualTo(before));
        }
        [TestCaseSource(nameof(Routes))]public void OtherDrawerRemainsIndependent(string selected) {
            Bind(selected);var pick=Open();var unrelated=Make(typeof(TransitionDrawer),tree.GetPropertyAtPath(nameof(host.transition)));
            GUI.enabled=false;Input(unrelated)?.Update(tree.GetPropertyAtPath(nameof(host.transition)));GUI.enabled=true;
            pick();Drain();Assert.That(State(),Is.Not.EqualTo(before));
        }
        [TestCaseSource(nameof(Routes))]public void ActualTreeDisposeRejectsLateCompletion(string selected) {
            Bind(selected);var pick=Open();var queue=Queue();
            if(drawer is IDisposable owned)owned.Dispose();
            tree.Dispose();
            Exception failure=null;
            try {pick();var work=queue.Cast<Action>().ToArray();queue.Clear();foreach(var action in work)action();}
            catch(Exception error) {failure=error;}
            Assert.That(failure,Is.Null,"A late production callback must not dereference its disposed Odin owner: "+failure);
            Assert.That(State(),Is.EqualTo(before),"Late completion mutated after actual PropertyTree.Dispose.");
        }
        void OpenCreation(bool assigned, out CapturedPicker<(TransitionAsset Asset,bool Create)> picker, out Func<int> calls) {
            Bind(assigned ? "AssignedAsset" : "SuppliedAsset");
            int created=0;
            Keep(AssetCreationCapture.Own(type => {
                created++;
                var value=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
                if(assigned)value.Set(new TransitionUnboundTarget<GameObject>());else value.Set(new TransitionUnboundTarget<AssetTarget>());
                return value;
            }));
            picker=Keep(new CapturedPicker<(TransitionAsset Asset,bool Create)>());
            TransitionFieldDrawing.OpenAsset(property,assigned?null:typeof(AssetTarget),assigned,Under,input);
            Assert.That(picker.Opens,Is.EqualTo(1));calls=()=>created;
        }
        [TestCase(false)] [TestCase(true)] [Category("TRCreation")]
        public void RevokedCreationDispatchDoesNotCallFactory(bool assigned) {
            OpenCreation(assigned,out var picker,out var calls);Revoke(1);picker.Select((null,true));Drain();
            Assert.That(calls(),Is.Zero,"Revoked picker must stop before the create-asset side effect.");Assert.That(State(),Is.EqualTo(before));
        }
        [TestCase(false)] [TestCase(true)] [Category("TRCreation")]
        public void ValidCreationDispatchCallsFactoryAndAssignsOnce(bool assigned) {
            OpenCreation(assigned,out var picker,out var calls);picker.Select((null,true));Drain();
            Assert.That(calls(),Is.EqualTo(1));Assert.That(State(),Is.Not.EqualTo(before));Drain();Assert.That(calls(),Is.EqualTo(1));
        }
    }
}