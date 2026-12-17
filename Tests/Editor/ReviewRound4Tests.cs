using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transition;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace RiseOn.Transition.Tests {
 [EditorResources]
 public sealed class ReviewRound4Tests {
  [TearDown] public void CloseTestWindows() {
   // EditorResources owns only resources allocated by this leaf.
  }

  // These retained regressions exercise the shared picker/preset preflight.
  // Standard Odin clipboard writes use Odin/Unity Undo; ReviewRound6Tests covers broken uses.
  private static void Copy(InspectorProperty property) => Sirenix.Utilities.Editor.Clipboard.Copy(PresetUtils.Copy(property.ValueEntry.WeakSmartValue), Sirenix.Utilities.Editor.CopyModes.CopyReference);
  private static bool Paste(InspectorProperty property) {
   var values=TransitionAssignment.PreflightValues(property, Sirenix.Utilities.Editor.Clipboard.Paste());
   if(values is null)return false;
   TransitionAssetEditing.AssignValues(property,"Apply Transition Value",index=>values[index]);
   return true;
  }

  // Synthetic drag tests borrow global Editor drag state, including failure/iterator cleanup.
  private sealed class DragState : IDisposable {
   private readonly Object[] references=DragAndDrop.objectReferences;
   private readonly string[] paths=DragAndDrop.paths;
   private readonly DragAndDropVisualMode mode=DragAndDrop.visualMode;
   private readonly int control=DragAndDrop.activeControlID;
   private bool disposed;
   internal DragState() { EditorResourcesAttribute.current?.Own(this); }
   public void Dispose() {
    if(disposed)return;
    disposed=true;
    DragAndDrop.objectReferences=references;
    DragAndDrop.paths=paths;
    DragAndDrop.visualMode=mode;
    DragAndDrop.activeControlID=control;
   }
  }
  [UnityTest] public IEnumerator TypedTargetDropWithTwoComponents() {
   using var dragState=new DragState();
   var go=EditorResourcesAttribute.Keep(new GameObject("Ambiguous"));var first=go.AddComponent<AssetTarget>();var second=go.AddComponent<AssetTarget>();
   var window=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<AssetTestWindow>());AssetTarget picked=null;bool changed=false;
   window.ExtraDraw=()=>{if(TargetFieldUtils.Draw<AssetTarget>(new Rect(8,8,300,22),null,out var value,onPicked: values=>{changed=true;picked=values[0] as AssetTarget;})){changed=true;picked=value[0] as AssetTarget;}};
   window.position=new Rect(50,50,340,150);window.ShowUtility();
   try {
    for(int i=0;i<12;i++)yield return null;
    DragAndDrop.paths=Array.Empty<string>();DragAndDrop.objectReferences=new Object[]{go};
    window.SendEvent(new Event{type=EventType.DragUpdated,mousePosition=new Vector2(40,16)});
    var mode=DragAndDrop.visualMode;
    LogAssert.Expect(LogType.Warning, "Cannot assign transition target: multiple matching components. Choose a component explicitly. Selection was not changed.");
    window.SendEvent(new Event{type=EventType.DragPerform,mousePosition=new Vector2(40,16)});
    Debug.Log($"R4_TYPED_DROP matches={go.GetComponents<AssetTarget>().Length} mode={mode} changed={changed} pickedFirst={picked==first} pickedSecond={picked==second}");
    Assert.That(changed,Is.False, "Ambiguous GameObject must be refused before Odin converts it.");Assert.That(picked,Is.Null);
   }finally{window.ExtraDraw=null;window.Close();Object.DestroyImmediate(go);}
  }
  [UnityTest] public IEnumerator CustomDragCallbackComparedWithDirectTransition() {
   using var dragState=new DragState();
   var go=EditorResourcesAttribute.Keep(new GameObject("Owner"));var host=go.AddComponent<DrawerAuditHost>();var component=go.AddComponent<AssetTarget>();host.assigned.Source=TransitionSource.Custom;
   using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(host));
   var window=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<Round4TreeWindow>());window.Tree=tree;window.Path=nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.transition);window.position=new Rect(50,50,340,300);window.ShowUtility();
   try{
    foreach(var p in tree.EnumerateTree(true))p.State.Expanded=true;
    for(int i=0;i<16;i++){window.Repaint();yield return null;}
    DragAndDrop.paths=Array.Empty<string>();DragAndDrop.objectReferences=new Object[]{component};DragAndDrop.visualMode=DragAndDropVisualMode.None;
    window.SendEvent(new Event{type=EventType.DragUpdated,mousePosition=window.Last.center});var direct=DragAndDrop.visualMode;
    window.Path=nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.assigned);
    for(int i=0;i<16;i++){window.Repaint();yield return null;}
    DragAndDrop.visualMode=DragAndDropVisualMode.None;
    window.SendEvent(new Event{type=EventType.DragUpdated,mousePosition=window.Last.center});var custom=DragAndDrop.visualMode;
    Debug.Log($"R4_CUSTOM_DRAG direct={direct} custom={custom} rect={window.Last}");
    Assert.That(direct,Is.EqualTo(DragAndDropVisualMode.Copy));Assert.That(custom,Is.EqualTo(DragAndDropVisualMode.Copy));
    Undo.IncrementCurrentGroup();
    using var opening = new CapturedPicker<(Object Holder, Type Type)>();
    window.SendEvent(new Event{type=EventType.DragPerform,mousePosition=window.Last.center});
    Assert.That(opening.Opens, Is.EqualTo(1));
    Assert.That(opening.Under.width, Is.GreaterThan(0), "The actual drag route supplies a field-width anchor.");
    var choice = opening.Choices.Single(value => value.Value.Holder == component && value.Value.Type == typeof(AssetTarget));
    Assert.That(host.assigned.Custom.Targets.Count, Is.Zero);
    opening.Select(choice.Value);
    Assert.That(host.assigned.Custom.Targets.Count, Is.Zero, "The production callback schedules mutation for repaint.");
    for(var i=0;i<12;i++){window.Repaint();yield return null;}
    Assert.That(host.assigned.Custom.Targets.Count,Is.EqualTo(1));
    Assert.That(((IUntypedTarget)host.assigned.Custom.Targets[0]).Object,Is.SameAs(component));
    Undo.FlushUndoRecordObjects();Undo.PerformUndo();
    for(var i=0;i<8;i++)yield return null;
    Assert.That(host.assigned.Custom.Targets.Count,Is.Zero);
   }finally{window.Tree=null;window.Close();Object.DestroyImmediate(go);}
  }
  [UnityTest] public IEnumerator RealTypedDrawerCountsEveryOwnerBeforeAnyConversion() {
   using var dragState=new DragState();
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();first.AddComponent<AssetTarget>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();second.AddComponent<AssetTarget>();second.AddComponent<AssetTarget>();
   a.noneTarget=new TransitionTarget<AssetTarget>(null);b.noneTarget=new TransitionTarget<AssetTarget>(null);
   using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));
   var window=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<Round4TreeWindow>());window.Tree=tree;window.Path=nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget);window.position=new Rect(50,50,420,180);window.ShowUtility();
   try {
    for(var i=0;i<16;i++){window.Repaint();yield return null;}
    tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget)).State.Expanded=false;
    for(var i=0;i<8;i++){window.Repaint();yield return null;}
    DragAndDrop.paths=Array.Empty<string>();DragAndDrop.objectReferences=new Object[]{first};DragAndDrop.visualMode=DragAndDropVisualMode.None;
    var point=new Vector2(280,window.Last.y+9);
    window.SendEvent(new Event{type=EventType.DragUpdated,mousePosition=point});
    Assert.That(DragAndDrop.visualMode,Is.EqualTo(DragAndDropVisualMode.Rejected));
    LogAssert.Expect(LogType.Warning,"Cannot assign transition target: multiple matching components. Choose a component explicitly. Selection was not changed.");
    window.SendEvent(new Event{type=EventType.DragPerform,mousePosition=point});
    for(var i=0;i<8;i++)yield return null;
    Assert.That(((IUntypedTarget)a.noneTarget).Object,Is.Null);Assert.That(((IUntypedTarget)b.noneTarget).Object,Is.Null);
   }finally{window.Tree=null;window.Close();Object.DestroyImmediate(first);Object.DestroyImmediate(second);}
  }
  [Test] public void PerOwnerConversionRefusesAmbiguityAtomically() {
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();first.AddComponent<AssetTarget>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();second.AddComponent<AssetTarget>();second.AddComponent<AssetTarget>();
   using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));
   try {
    LogAssert.Expect(LogType.Warning,"Cannot assign transition target: multiple matching components. Choose a component explicitly. Selection was not changed.");
    Assert.That(TransitionFieldDrawing.MapSelection(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget)),first,typeof(AssetTarget)),Is.Null);
   }finally{Object.DestroyImmediate(first);Object.DestroyImmediate(second);}
  }
  [Test] public void PreflightOfNonePreservesNullForEveryOwner() {
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();
   try {
    using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));
    var property=tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget));
    var values=TransitionAssignment.PreflightValues(property,null);
    Assert.That(values,Is.Not.Null);
    TransitionAssetEditing.AssignValues(property,"Assign None",index=>values[index]);
    Assert.That(a.noneTarget,Is.Null);Assert.That(b.noneTarget,Is.Null);
    Undo.FlushUndoRecordObjects();Undo.PerformUndo();tree.UpdateTree();
    Assert.That(a.noneTarget,Is.Null);Assert.That(b.noneTarget,Is.Null);
   }finally{Sirenix.Utilities.Editor.Clipboard.Clear();Object.DestroyImmediate(first);Object.DestroyImmediate(second);}
  }
  [Test] public void WholeTargetPasteMapsEveryOwnerAndIsOneUndo() {
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();var at=first.AddComponent<AssetTarget>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();var bt=second.AddComponent<AssetTarget>();
   a.noneTarget=new TransitionTarget<AssetTarget>(at);
   try {
    using(var source=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(a)))Copy(source.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget)));
    a.noneTarget=null;
    using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));
    Undo.IncrementCurrentGroup();Assert.That(Paste(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget))),Is.True);
    Assert.That(((IUntypedTarget)a.noneTarget).Object,Is.SameAs(at));Assert.That(((IUntypedTarget)b.noneTarget).Object,Is.SameAs(bt));
    Undo.FlushUndoRecordObjects();Undo.PerformUndo();tree.UpdateTree();Assert.That(a.noneTarget,Is.Null);Assert.That(b.noneTarget,Is.Null);
   }finally{Sirenix.Utilities.Editor.Clipboard.Clear();Object.DestroyImmediate(first);Object.DestroyImmediate(second);}
  }
  [Test] public void WholeTargetPasteRefusesMissingCounterpartsBeforeWriting() {
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();var at=first.AddComponent<AssetTarget>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();a.noneTarget=new TransitionTarget<AssetTarget>(at);
   try {
    using(var source=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(a)))Copy(source.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget)));
    var old=a.noneTarget;using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));var undo=Undo.GetCurrentGroup();
    LogAssert.Expect(LogType.Warning,"Cannot assign transition target: no exact hierarchy and component counterpart under every selected owner. Selection was not changed.");
    Assert.That(Paste(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget))),Is.False);
    Assert.That(a.noneTarget,Is.SameAs(old));Assert.That(b.noneTarget,Is.Null);Assert.That(Undo.GetCurrentGroup(),Is.EqualTo(undo));
   }finally{Sirenix.Utilities.Editor.Clipboard.Clear();Object.DestroyImmediate(first);Object.DestroyImmediate(second);}
  }
  [Test] public void WholeFieldPasteMapsInactiveDefinitionsToo() {
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();var at=first.AddComponent<AssetTarget>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();var bt=second.AddComponent<AssetTarget>();
   var ca=EditorResourcesAttribute.Keep(new GameObject("Child"));ca.transform.SetParent(first.transform);var cat=ca.AddComponent<AssetTarget>();
   var cb=EditorResourcesAttribute.Keep(new GameObject("Child"));cb.transform.SetParent(second.transform);var cbt=cb.AddComponent<AssetTarget>();
   var asset=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());asset.Set(new TransitionUnboundTarget<AssetTarget>());
   a.assigned.Asset=asset;a.assigned.Target=at;a.assigned.Custom.Targets.Add(new TransitionTarget<AssetTarget>(cat));
   try {
    using(var source=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(a)))Copy(source.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.assigned)));
    using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));
    Assert.That(Paste(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.assigned))),Is.True);
    Assert.That(b.assigned.Target,Is.SameAs(bt));Assert.That(((IUntypedTarget)b.assigned.Custom.Targets[0]).Object,Is.SameAs(cbt));
    Assert.That(((IUntypedTarget)a.assigned.Custom.Targets[0]).Object,Is.SameAs(cat));
   }finally{Sirenix.Utilities.Editor.Clipboard.Clear();Object.DestroyImmediate(first);Object.DestroyImmediate(second);Object.DestroyImmediate(asset);}
  }
  private sealed class OwnerlessHost { [SerializeReference, Sirenix.OdinInspector.ShowInInspector] public ITransitionTarget target = null; }
  [Test] public void OwnerlessPropertyTreeRefusesTargetValuesBeforeUndo() {
   var go=EditorResourcesAttribute.Keep(new GameObject("Candidate"));go.AddComponent<AssetTarget>();var host=new OwnerlessHost();
   using var tree=EditorResourcesAttribute.Tree(host);
   try {
    var group=Undo.GetCurrentGroup();
    LogAssert.Expect(LogType.Warning,"Cannot assign transition target: every selected value needs a Unity serialization owner for mapping and Undo. Selection was not changed.");
    var property=tree.GetPropertyAtPath(nameof(OwnerlessHost.target)); Assert.That(property,Is.Not.Null); Assert.That(TransitionFieldDrawing.MapSelection(property,go,typeof(AssetTarget)),Is.Null);
    Assert.That(host.target,Is.Null);Assert.That(Undo.GetCurrentGroup(),Is.EqualTo(group));
   }finally{Object.DestroyImmediate(go);}
  }
  [Test] public void ASerializedGameObjectIsCountedBeforeItsTypedViewHidesIt() {
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();var at=first.AddComponent<AssetTarget>();first.AddComponent<AssetTarget>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();second.AddComponent<AssetTarget>();
   a.noneTarget=Malformed(at,first);Assert.That(((TransitionTarget<AssetTarget>)a.noneTarget).Target,Is.Null);
   try {
    using(var source=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(a)))Copy(source.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget)));
    a.noneTarget=null;using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));var group=Undo.GetCurrentGroup();
    LogAssert.Expect(LogType.Warning,"Cannot assign transition target: multiple matching components. Choose a component explicitly. Selection was not changed.");
    Assert.That(Paste(tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget))),Is.False);
    Assert.That(a.noneTarget,Is.Null);Assert.That(b.noneTarget,Is.Null);Assert.That(Undo.GetCurrentGroup(),Is.EqualTo(group));
   }finally{Sirenix.Utilities.Editor.Clipboard.Clear();Object.DestroyImmediate(first);Object.DestroyImmediate(second);}
  }
  [Test] public void ClearingATypedNullAlsoClearsItsInvalidSerializedHolder() {
   var go=EditorResourcesAttribute.Keep(new GameObject("Invalid holder"));var component=go.AddComponent<AssetTarget>();
   try {
    var target=Malformed(component,go);Assert.That(target.Target,Is.Null);target.Target=null;
    Assert.That(JsonUtility.ToJson(target),Does.Not.Contain(ReferenceJson(go)));
    var role=PresetUtils.CopyRole(Malformed(component,go));
    Assert.That(JsonUtility.ToJson(role),Does.Not.Contain(ReferenceJson(go)));
   }finally{Object.DestroyImmediate(go);}
  }
  // Ask Unity for its object-reference representation rather than assuming its ID field or width.
  [Serializable] private sealed class ObjectReferenceJson { public Object value; }
  private static string ReferenceJson(Object value) {
   var json=JsonUtility.ToJson(new ObjectReferenceJson { value=value });
   return json.Substring("{\"value\":".Length,json.Length-"{\"value\":".Length-1);
  }
  private static TransitionTarget<AssetTarget> Malformed(AssetTarget component,GameObject raw) {
   var target=new TransitionTarget<AssetTarget>(component);
   var json=JsonUtility.ToJson(target).Replace(ReferenceJson(component),ReferenceJson(raw));
   JsonUtility.FromJsonOverwrite(json,target);
   Assert.That(JsonUtility.ToJson(target),Does.Contain(ReferenceJson(raw)));return target;
  }
  [UnityTest] public IEnumerator TypedDrawerWritesTheFullPreflightSelectionWithoutRemappingItsFirstResult() {
   using var dragState=new DragState();
   var first=EditorResourcesAttribute.Keep(new GameObject("First"));var a=first.AddComponent<DrawerAuditHost>();var at=first.AddComponent<MeshRenderer>();
   var second=EditorResourcesAttribute.Keep(new GameObject("Second"));var b=second.AddComponent<DrawerAuditHost>();var bt=second.AddComponent<SkinnedMeshRenderer>();
   a.noneTarget=new TransitionTarget<Renderer>(null);b.noneTarget=new TransitionTarget<Renderer>(null);
   using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[]{a,b}));
   var window=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<Round4TreeWindow>());window.Tree=tree;window.Path=nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget);window.ShowUtility();
   try {
    for(var i=0;i<16;i++){window.Repaint();yield return null;}
    tree.GetPropertyAtPath(nameof(RiseOn.Transition.TestFixtures.DrawerAuditHost.noneTarget)).State.Expanded=false;
    for(var i=0;i<8;i++){window.Repaint();yield return null;}
    DragAndDrop.paths=Array.Empty<string>();DragAndDrop.objectReferences=new Object[]{first};DragAndDrop.visualMode=DragAndDropVisualMode.None;
    var point=new Vector2(280,window.Last.y+9);Undo.IncrementCurrentGroup();
    window.SendEvent(new Event{type=EventType.DragUpdated,mousePosition=point});Assert.That(DragAndDrop.visualMode,Is.EqualTo(DragAndDropVisualMode.Copy));
    window.SendEvent(new Event{type=EventType.DragPerform,mousePosition=point});
    for(var i=0;i<8;i++)yield return null;
    Assert.That(((IUntypedTarget)a.noneTarget).Object,Is.SameAs(at));Assert.That(((IUntypedTarget)b.noneTarget).Object,Is.SameAs(bt));
    Undo.FlushUndoRecordObjects();Undo.PerformUndo();tree.UpdateTree();
    Assert.That(((IUntypedTarget)a.noneTarget).Object,Is.Null);Assert.That(((IUntypedTarget)b.noneTarget).Object,Is.Null);
   }finally{window.Tree=null;window.Close();Object.DestroyImmediate(first);Object.DestroyImmediate(second);}
  }
  [Test] public void NestedRetargetLossIsCounted() {
   var single=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
   try{
    var p=new TransitionUnboundTarget<AssetTarget>();
    var b=new TransitionBranch<AssetTarget,Transform>("Transform");
    // A missing branch is enough to exercise the loss accounting entry point.
    p.Nodes.Add(b);single.Set(p);
    TransitionAssetEditing.Retarget(single.transition,typeof(GameObject),out var lost);
    Debug.Log("R4_RETARGET_LOST "+lost);Assert.That(lost,Is.EqualTo(1));
   }finally{Object.DestroyImmediate(single);}
  }
  [Test] public void TwoLoadedAssembliesWithOneSimpleNameMatch301Binder() {
   var name="R4Duplicate"+Guid.NewGuid().ToString("N");
   var loaded=new System.Reflection.Assembly[2];
   for(int i=0;i<2;i++){
    using var a=Mono.Cecil.AssemblyDefinition.CreateAssembly(new Mono.Cecil.AssemblyNameDefinition(name,new Version(i+1,0,0,0)),name,Mono.Cecil.ModuleKind.Dll);
    a.MainModule.Types.Add(new Mono.Cecil.TypeDefinition("Duplicate","Common",Mono.Cecil.TypeAttributes.Public|Mono.Cecil.TypeAttributes.Class,a.MainModule.TypeSystem.Object));
    a.MainModule.Types.Add(new Mono.Cecil.TypeDefinition("Duplicate","Only"+i,Mono.Cecil.TypeAttributes.Public|Mono.Cecil.TypeAttributes.Class,a.MainModule.TypeSystem.Object));
    using var bytes=new System.IO.MemoryStream();a.Write(bytes);loaded[i]=System.Reflection.Assembly.Load(bytes.ToArray());
   }
   Assert.That(AppDomain.CurrentDomain.GetAssemblies().Count(a=>a.GetName().Name==name),Is.EqualTo(2));
   foreach(var local in new[]{"Common","Only0","Only1"}){
    var json="{\"localName\":\""+local+"\",\"namespaceName\":\"Duplicate\",\"assemblyName\":\""+name+"\"}";
    var value=JsonUtility.FromJson<RiseOn.Serialization.SerType>(json);
    var old=Type.GetType(value.ToString(),false,false);if(old!=null&&new RiseOn.Serialization.SerType(old)!=value)old=null;
    var current=value.Type;
    Debug.Log($"R4_DUPLICATE_ASSEMBLY type={local} old={old?.Assembly.FullName} current={current?.Assembly.FullName}");
    Assert.That(current,Is.SameAs(old));
   }
  }
 }
 public sealed class Round4TreeWindow:EditorWindow {
  internal PropertyTree Tree { get; set; }internal string Path { get; set; }internal Rect Last { get; set; }
  void OnGUI(){if(Tree is null)return;Tree.BeginDraw(true);try{Tree.GetPropertyAtPath(Path).Draw();if(Event.current.type==EventType.Repaint)Last=GUILayoutUtility.GetLastRect();}finally{Tree.EndDraw();}}
 }
}