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

namespace RiseOn.Transition.Tests {
    public sealed class ResidualHost : ScriptableObject {
        public TransitionPriority priority = new();
        public TransitionPriority other = new();
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public ITransitionSource<object,float> block = new ConstantSource<float>(1);
        [Sirenix.OdinInspector.ShowInInspector, SerializeReference] public object drop = new ConstantSource<float>(1);
    }
    [EditorResources]
    public sealed class TransitionResidualLifetimeTests {
        const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const BindingFlags S=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        static readonly string[] routes={"PriorityType","BlockPick","PriorityChange","BlockAssign"};
        static IEnumerable<TestCaseData> Routes()=>routes.Select(r=>new TestCaseData(r).SetCategory(r.StartsWith("Block")?"TRBlock":"TRPriority").SetName("{m}_"+r));
        static IEnumerable<TestCaseData> Pickers()=>routes.Take(2).Select(r=>new TestCaseData(r).SetCategory(r.StartsWith("Block")?"TRBlock":"TRPriority").SetName("{m}_"+r));
        static IEnumerable<TestCaseData> RevokePickers()=>routes.Take(2).SelectMany(r=>Enumerable.Range(0,3).Select(m=>new TestCaseData(r,m).SetCategory(r.StartsWith("Block")?"TRBlock":"TRPriority").SetName("{m}_"+r+m)));
        static IEnumerable<TestCaseData> RevokeRoutes()=>routes.SelectMany(r=>Enumerable.Range(0,3).Select(m=>new TestCaseData(r,m).SetCategory(r.StartsWith("Block")?"TRBlock":"TRPriority").SetName("{m}_"+r+m)));
        ResidualHost host;
        PropertyTree tree;
        InspectorProperty property;
        object drawer;
        TransitionInput input;
        string route,before;
        bool enabled;
        readonly List<IDisposable> captures=new();
        [SetUp]public void Setup(){
            EditorResourcesAttribute.current??=new ResourceScope();enabled=GUI.enabled;GUI.enabled=true;
            host=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<ResidualHost>());
            host.priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>()));
            tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));tree.UpdateTree();
        }
        [TearDown]public void Teardown(){try{foreach(var capture in captures)capture.Dispose();if(drawer is IDisposable d)d.Dispose();}finally{GUI.enabled=enabled;captures.Clear();}}
        object Make(Type type,InspectorProperty prop){if(type==typeof(TransitionBlockAttributeDrawer)){var actual=prop.GetActiveDrawerChain().BakedDrawerArray.OfType<TransitionBlockAttributeDrawer>().Single();Input(actual)?.Update(prop);return actual;}var value=Activator.CreateInstance(type);type.GetMethod("Initialize",I,null,new[]{typeof(InspectorProperty)},null).Invoke(value,new object[]{prop});Input(value)?.Update(prop);return value;}
        static TransitionInput Input(object d)=>(TransitionInput)d.GetType().GetField("input",I)?.GetValue(d);
        void Bind(string r){route=r;property=tree.GetPropertyAtPath(r.StartsWith("Priority")?nameof(host.priority):nameof(host.block));drawer=Make(r.StartsWith("Priority")?typeof(TransitionPriorityDrawer):typeof(TransitionBlockAttributeDrawer),property);input=Input(drawer);before=State();}
        string State()=>route.StartsWith("Priority")?string.Join(",",host.priority.Items.Select(v=>v.Source+":"+v.TargetType?.FullName)):host.block.TryEvaluate(0,null,out var value)?value.ToString():"invalid";
        static object Call(object owner,string name,params object[] args){var type=owner as Type??owner.GetType();var method=type.GetMethods(S).Single(m=>(m.Name==name||m.Name.Contains("g__"+name+"|"))&&m.GetParameters().Length==args.Length);return method.Invoke(null,args);}
        IList Queue(){for(var t=tree.GetType();t!=null;t=t.BaseType){var f=t.GetField("delayedRepaintActions",I|BindingFlags.DeclaredOnly);if(f!=null)return(IList)f.GetValue(tree);}throw new Exception("Actual Odin repaint queue changed.");}
        void Drain(){var queue=Queue();var work=queue.Cast<Action>().ToArray();queue.Clear();foreach(var action in work)action();}
        void Revoke(int mode){if(mode==2){if(drawer is IDisposable d)d.Dispose();return;}GUI.enabled=false;input?.Update(property);if(mode==1){GUI.enabled=true;input?.Update(property);}}
        Action Open(){
            if(route=="PriorityChange")return()=>Call(drawer,"Change",drawer,"Residual owner edit",(Action<TransitionPriority>)(p=>p.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<GameObject>()))));
            if(route=="BlockAssign")return()=>Call(drawer,"Assign",drawer,typeof(ConstantSource<float>));
            if(route=="PriorityType"){
                var picker=new CapturedPicker<Type>();captures.Add(picker);TransitionPriorityDrawer.OpenInlineType((TransitionPriorityDrawer)drawer,0,new Rect(0,0,200,20),typeof(AssetTarget));Assert.That(picker.Opens,Is.EqualTo(1));return()=>picker.Select(typeof(GameObject));
            }
            Action<Type> select=null;int opened=0;
            captures.Add(GenericTypeCapture.Own((rect,type,rule,picked,title)=>{opened++;Assert.That(type,Is.EqualTo(typeof(ITransitionSource<object,float>)));select=picked;}));
            Call(drawer,"Pick",drawer,new Rect(0,0,200,20));Assert.That(opened,Is.EqualTo(1));Assert.That(select,Is.Not.Null);return()=>select(typeof(ConstantSource<float>));
        }
        [TestCaseSource(nameof(RevokePickers))]public void RevokedPickerDoesNotEnqueue(string r,int mode){Bind(r);var select=Open();var count=Queue().Count;Revoke(mode);select();Assert.That(Queue().Count,Is.EqualTo(count));Drain();Assert.That(State(),Is.EqualTo(before));}
        [TestCaseSource(nameof(RevokeRoutes))]public void RevokedQueuedEditDoesNotMutate(string r,int mode){Bind(r);var select=Open();select();Assert.That(State(),Is.EqualTo(before));Assert.That(Queue().Count,Is.GreaterThan(0));Revoke(mode);Drain();Assert.That(State(),Is.EqualTo(before));}
        [TestCaseSource(nameof(Routes))]public void ActualTreeDisposeRejectsCompletion(string r){Bind(r);var select=Open();var queue=Queue();if(drawer is IDisposable d)d.Dispose();tree.Dispose();Exception error=null;try{select();var work=queue.Cast<Action>().ToArray();queue.Clear();foreach(var a in work)a();}catch(Exception e){error=e;}Assert.That(error,Is.Null,"Late callback accessed disposed owner: "+error);Assert.That(State(),Is.EqualTo(before));}
        [TestCaseSource(nameof(Routes))]public void ValidEditRunsOnce(string r){Bind(r);Open()();Drain();Assert.That(State(),Is.Not.EqualTo(before));var after=State();Drain();Assert.That(State(),Is.EqualTo(after));}
        [TestCaseSource(nameof(Routes))]public void RevokingAnotherOwnerKeepsThisEdit(string r){Bind(r);var select=Open();var other=Make(typeof(TransitionPriorityDrawer),tree.GetPropertyAtPath(nameof(host.other)));try{GUI.enabled=false;Input(other)?.Update(tree.GetPropertyAtPath(nameof(host.other)));GUI.enabled=true;select();Drain();Assert.That(State(),Is.Not.EqualTo(before));}finally{if(other is IDisposable d)d.Dispose();}}
        [TestCaseSource(nameof(Pickers))]public void FreshPickerAfterReenableWorks(string r){Bind(r);var stale=Open();Revoke(1);stale();Drain();Assert.That(State(),Is.EqualTo(before));foreach(var c in captures)c.Dispose();captures.Clear();Open()();Drain();Assert.That(State(),Is.Not.EqualTo(before));}
        [TestCase("PriorityChange",Category="TRPriority")][TestCase("BlockAssign",Category="TRBlock")]public void DisabledDirectEditDoesNotQueue(string r){Bind(r);var select=Open();Revoke(0);var count=Queue().Count;select();Assert.That(Queue().Count,Is.EqualTo(count));Drain();Assert.That(State(),Is.EqualTo(before));}

        InspectorProperty DropProperty()=>tree.GetPropertyAtPath(nameof(host.drop));
        [Test]public void PendingDropRejectsActualDisposedTree(){var p=DropProperty();var old=host.drop;var pending=new ReferenceFieldUtils.PendingDrop(p,new ConstantSource<float>(9));tree.Dispose();bool applied=false;Assert.DoesNotThrow(()=>applied=pending.Apply(p));Assert.That(applied,Is.False);Assert.That(host.drop,Is.SameAs(old));}
        [Test]public void PendingDropRejectsActualDisposedProperty(){var p=DropProperty();var old=host.drop;var pending=new ReferenceFieldUtils.PendingDrop(p,new ConstantSource<float>(9));p.Dispose();bool applied=false;Assert.DoesNotThrow(()=>applied=pending.Apply(p));Assert.That(applied,Is.False);Assert.That(host.drop,Is.SameAs(old));}
        [Test]public void PendingDropRejectsDestroyedOwner(){var p=DropProperty();var pending=new ReferenceFieldUtils.PendingDrop(p,new ConstantSource<float>(9));UnityEngine.Object.DestroyImmediate(host);bool applied=false;Assert.DoesNotThrow(()=>applied=pending.Apply(p));Assert.That(applied,Is.False);}
        [Test]public void PendingDropRejectsDisposeDuringConfirmation(){var p=DropProperty();var old=host.drop;var pending=new ReferenceFieldUtils.PendingDrop(p,null);bool applied=false;Assert.DoesNotThrow(()=>applied=pending.Apply(p,(_,_)=>{tree.Dispose();return true;}));Assert.That(applied,Is.False);Assert.That(host.drop,Is.SameAs(old));}
        [Test]public void PendingDropRejectsInterveningConfirmationEdit(){var p=DropProperty();var replacement=new ConstantSource<float>(23);var pending=new ReferenceFieldUtils.PendingDrop(p,null);Assert.That(pending.Apply(p,(_,_)=>{host.drop=replacement;tree.UpdateTree();return true;}),Is.False);Assert.That(host.drop,Is.SameAs(replacement));}
        [Test]public void PendingDropActiveOwnerStillAppliesOnce(){var p=DropProperty();var pending=new ReferenceFieldUtils.PendingDrop(p,new ConstantSource<float>(9));Assert.That(pending.Apply(p),Is.True);Assert.That(pending.Apply(p),Is.False);Assert.That(((ConstantSource<float>)host.drop).TryEvaluate(0,null,out var value),Is.True);Assert.That(value,Is.EqualTo(9));}
        [TestCase(false)][TestCase(true)][Category("TRResidualIdentity")]
        public void PriorityTypeDoesNotRetargetAnInterveningItem(bool queued){
            Bind("PriorityType");host.priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<Transform>()));tree.UpdateTree();
            var select=Open();if(queued)select();
            var first=host.priority.Items[0];host.priority.Items[0]=host.priority.Items[1];host.priority.Items[1]=first;tree.UpdateTree();var state=State();
            if(!queued)select();Drain();Assert.That(State(),Is.EqualTo(state),"An old picker index must not retarget a different priority item.");
        }
        [TestCase(false)][TestCase(true)][Category("TRResidualIdentity")]
        [Category("TRBlock")]public void BlockPickerDoesNotOverwriteAnInterveningValue(bool queued){
            Bind("BlockPick");var select=Open();if(queued)select();host.block=new ConstantSource<float>(7);tree.UpdateTree();
            if(!queued)select();Drain();Assert.That(State(),Is.EqualTo("7"),"Old block completion must retain a newer field value.");
        }
    }
}