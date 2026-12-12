using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RiseOn.Transitions;
using RiseOn.Transitions.Editor;
using RiseOn.Transitions.TestFixtures;
using Sirenix.OdinInspector.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
public sealed class R7PasteWindow:EditorWindow { public Action Draw;void OnGUI()=>Draw?.Invoke(); }
namespace RiseOn.Transitions.Tests {
[EditorResources]
public sealed class ReviewRound7Tests {
    [UnityTest] public IEnumerator SingleSelectionOdinClipboardPaste()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.DeepCopy);
    [UnityTest] public IEnumerator MultiSelectionOdinClipboardPaste()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.DeepCopy);
    [UnityTest] public IEnumerator MultiSelectionReferencePaste()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.CopyReference);
    [UnityTest] public IEnumerator SingleSelectionReferencePaste()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.CopyReference);
    [UnityTest] public IEnumerator MultiSelectionShallowPaste()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.ShallowCopy);
    [UnityTest] public IEnumerator ContainerCopyReferenceSingle()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.CopyReference,1);
    [UnityTest] public IEnumerator ContainerCopyReferenceMulti()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.CopyReference,1);
    [UnityTest] public IEnumerator ContainerShallowCopySingle()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.ShallowCopy,1);
    [UnityTest] public IEnumerator ContainerShallowCopyMulti()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.ShallowCopy,1);
    [UnityTest] public IEnumerator ContainerDeepCopySingle()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.DeepCopy,1);
    [UnityTest] public IEnumerator ContainerDeepCopyMulti()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.DeepCopy,1);
    [UnityTest] public IEnumerator NodeCopyReferenceSingle()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.CopyReference,2);
    [UnityTest] public IEnumerator NodeCopyReferenceMulti()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.CopyReference,2);
    [UnityTest] public IEnumerator NodeShallowCopySingle()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.ShallowCopy,2);
    [UnityTest] public IEnumerator NodeShallowCopyMulti()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.ShallowCopy,2);
    [UnityTest] public IEnumerator NodeDeepCopySingle()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.DeepCopy,2);
    [UnityTest] public IEnumerator NodeDeepCopyMulti()=>Paste(true,Sirenix.Utilities.Editor.CopyModes.DeepCopy,2);
    [UnityTest] public IEnumerator SingleSelectionShallowPaste()=>Paste(false,Sirenix.Utilities.Editor.CopyModes.ShallowCopy);
    static IEnumerator Paste(bool multi,Sirenix.Utilities.Editor.CopyModes mode,int depth=0){
        var a=EditorResourcesAttribute.Keep(new GameObject("Source")).AddComponent<DrawerAuditHost>();var b=EditorResourcesAttribute.Keep(new GameObject("B")).AddComponent<DrawerAuditHost>();var c=EditorResourcesAttribute.Keep(new GameObject("C")).AddComponent<DrawerAuditHost>();
        foreach(var h in new[]{a,b,c})h.assigned.Source=TransitionSource.Custom;a.assigned.Custom.Add(a.transform);
        if(depth==2){b.assigned.Custom.Targets.Add(null);c.assigned.Custom.Targets.Add(null);}
        var sourceBefore=EditorJsonUtility.ToJson(a);
        var owners=multi?new Object[]{b,c}:new Object[]{b};using var tree=EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(owners));var window=EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<R7PasteWindow>());var written=false;Exception failure=null;
        try{
            Sirenix.Utilities.Editor.Clipboard.Copy(depth==0?(object)a.assigned:depth==1?a.assigned.Custom:a.assigned.Custom.Targets[0],mode);
            window.Draw=()=>{
                tree.BeginDraw(true);
                try{var field=tree.GetPropertyAtPath(nameof(DrawerAuditHost.assigned));field.Draw();var property=depth==0?field:depth==1?field.Children[nameof(AssignedTransition.custom)]:field.Children[nameof(AssignedTransition.custom)].Children[nameof(Transition.targets)].Children[nameof(RiseOn.Serializables.ListSerRef<ITransitionTarget>.items)].Children[0].Children[0];if(!written&&Event.current.type==EventType.Repaint){Assert.That(property.ValueEntry.IsEditable&&Sirenix.Utilities.Editor.Clipboard.CanPaste(property.ValueEntry.BaseValueType),Is.True,"The actual Odin Paste menu enabling conditions hold.");Undo.IncrementCurrentGroup();for(var i=0;i<property.ValueEntry.ValueCount;i++)property.ValueEntry.WeakValues[i]=Sirenix.Utilities.Editor.Clipboard.Paste();property.ValueEntry.WeakValues.ForceMarkDirty();written=true;}}
                catch(Exception e){failure=e;}finally{tree.EndDraw();}
            };
            window.ShowUtility();var deadline=EditorApplication.timeSinceStartup+120;
            while(!written&&failure==null&&EditorApplication.timeSinceStartup<deadline){window.Repaint();yield return null;}
            if(failure!=null)throw failure;Assert.That(written,Is.True);yield return null;window.Draw=null;
            foreach(var owner in owners.Cast<DrawerAuditHost>())Assert.That(((TransitionTarget<Transform>)owner.assigned.Custom.Targets[0]).Target,Is.SameAs(a.transform),"Odin clipboard keeps the foreign target until explicit repair.");
            foreach(var owner in owners)Assert.That(TransitionUses.Inspect(owner,owners).Count(issue=>issue.FieldPath==nameof(DrawerAuditHost.assigned)),Is.EqualTo(1));
            TestContext.WriteLine("BEFORE mode="+mode+" multi="+multi+" sourceShared="+ReferenceEquals(a.assigned,b.assigned)+" assignedShared="+ReferenceEquals(b.assigned,c.assigned)+" targetShared="+(multi&&ReferenceEquals(b.assigned.Custom.Targets[0],c.assigned.Custom.Targets[0])));
            TransitionUseRepair.Repair(owners,nameof(DrawerAuditHost.assigned));
            foreach(var owner in owners.Cast<DrawerAuditHost>()){var value=((TransitionTarget<Transform>)owner.assigned.Custom.Targets[0]).Target;TestContext.WriteLine("AFTER owner="+owner.name+" expected="+owner.transform.GetInstanceID()+" actual="+value.GetInstanceID()+" actualName="+value.name+" JSON="+EditorJsonUtility.ToJson(owner));}
            TestContext.WriteLine("SOURCE after="+((TransitionTarget<Transform>)a.assigned.Custom.Targets[0]).Target.name);
            var mapped=owners.Cast<DrawerAuditHost>().All(owner=>((TransitionTarget<Transform>)owner.assigned.Custom.Targets[0]).Target==owner.transform);
            var sourceUnchanged=((TransitionTarget<Transform>)a.assigned.Custom.Targets[0]).Target==a.transform;
            Undo.FlushUndoRecordObjects();Undo.PerformUndo();
            var undoSelected=owners.Cast<DrawerAuditHost>().All(owner=>((TransitionTarget<Transform>)owner.assigned.Custom.Targets[0]).Target==a.transform);
            var undoSource=((TransitionTarget<Transform>)a.assigned.Custom.Targets[0]).Target==a.transform;
            TestContext.WriteLine("UNDO selectedRestored="+undoSelected+" sourceRestored="+undoSource+" sourceTarget="+((TransitionTarget<Transform>)a.assigned.Custom.Targets[0]).Target?.name);
            Undo.PerformRedo();TestContext.WriteLine("REDO "+string.Join(",",new[]{a,b,c}.Where(h=>h.assigned.Custom.Targets.Count>0 && h.assigned.Custom.Targets[0] is not null).Select(h=>h.name+"->"+((TransitionTarget<Transform>)h.assigned.Custom.Targets[0]).Target?.name)));
            Assert.That(EditorJsonUtility.ToJson(a),Is.EqualTo(sourceBefore),"Unselected source bytes remain identical through repair, Undo and Redo.");
            Assert.That(owners.Cast<DrawerAuditHost>().All(owner=>((TransitionTarget<Transform>)owner.assigned.Custom.Targets[0]).Target==owner.transform),Is.True,"Redo reapplies each exact counterpart.");
            Assert.That(mapped&&sourceUnchanged,Is.True,"Repair must map every selected owner and preserve the non-selected copy source.");
            Assert.That(undoSelected&&undoSource,Is.True,"Undo must preserve the source and restore pasted targets.");
        }finally{window.Draw=null;window.Close();Sirenix.Utilities.Editor.Clipboard.Clear();Object.DestroyImmediate(a.gameObject);Object.DestroyImmediate(b.gameObject);Object.DestroyImmediate(c.gameObject);}
    }
}

}