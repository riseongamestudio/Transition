using System;
using System.Linq;
using NUnit.Framework;
using RiseOn.Transition.Editor;
using RiseOn.Transition.TestFixtures;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Transition.Tests {
    [EditorResources]
    public sealed class TypeChangeDialogTests {
        [Test] public void InspectorPickerCallbackNamesBothTypesAndCancelPreservesThePayload() {
            var asset = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionSingle>());
            asset.Set(new TransitionUnboundTarget<AssetTarget>());
            asset.transition.TryAdd(new TransitionProperty<AssetTarget, float>("Value", new AdditionModifier<object, float>(new ConstantSource<float>(4), LitMotion.Ease.Linear)));
            var inspector = EditorResourcesAttribute.Keep((TransitionAssetEditor)UnityEditor.Editor.CreateEditor(asset));
            var before = EditorJsonUtility.ToJson(asset);
            using var picker = new CapturedPicker<Type>();
            var confirmations = 0;
            using var confirming = ConfirmationCapture.Own((title, message) => {
                confirmations++;
                Assert.That(title, Does.Contain("AssetTarget").And.Contain("GameObject"));
                Assert.That(message, Does.Contain("1 nodes"));
                return false;
            });
            TransitionAssetEditor.OpenType(inspector, new Rect(40, 40, 340, 20));
            Assert.That(picker.Opens, Is.EqualTo(1));
            Assert.That(picker.Choices.Any(value => value.Value == typeof(GameObject)), Is.True);
            Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(before));
            picker.Select(typeof(GameObject));
            Assert.That(confirmations, Is.EqualTo(1));
            Assert.That(asset.TargetType, Is.EqualTo(typeof(AssetTarget)));
            Assert.That(asset.transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
            Assert.That(EditorJsonUtility.ToJson(asset), Is.EqualTo(before));
        }

        [Test] public void InlinePickerCallbackNamesEveryOldTypeAndCancelPreservesBothPayloads() {
            var first = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            var second = EditorResourcesAttribute.Keep(ScriptableObject.CreateInstance<TransitionPriorityList>());
            first.SetTargetType<Object>(); second.SetTargetType<Object>();
            first.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<AssetTarget>().Add(value => value.Value, new AdditionModifier<object, float>(new ConstantSource<float>(4), LitMotion.Ease.Linear))));
            second.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<Transform>().Add(value => value.localPosition, new AdditionModifier<object, Vector3>(new ConstantSource<Vector3>(Vector3.one), LitMotion.Ease.Linear))));
            using var tree = EditorResourcesAttribute.Tree(EditorResourcesAttribute.Serialized(new Object[] { first, second }));
            var drawer = new TransitionPriorityDrawer(); drawer.Initialize(tree.GetPropertyAtPath(nameof(TransitionPriorityList.priority)));
            var before = new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) };
            using var picker = new CapturedPicker<Type>();
            var confirmations = 0;
            using var confirming = ConfirmationCapture.Own((title, message) => {
                confirmations++;
                Assert.That(title, Does.Contain("AssetTarget").And.Contain("Transform").And.Contain("→ GameObject"));
                Assert.That(message, Does.Contain("2 nodes"));
                return false;
            });
            drawer.input.Update(drawer.Property); // Picker callbacks need the permission a draw grants.
            TransitionPriorityDrawer.OpenInlineType(drawer, 0, new Rect(40, 40, 340, 20), typeof(AssetTarget));
            Assert.That(picker.Opens, Is.EqualTo(1));
            Assert.That(picker.Choices.Any(value => value.Value == typeof(GameObject)), Is.True);
            picker.Select(typeof(GameObject));
            Assert.That(confirmations, Is.EqualTo(1));
            Assert.That(first.Priority.Items[0].TargetType, Is.EqualTo(typeof(AssetTarget)));
            Assert.That(second.Priority.Items[0].TargetType, Is.EqualTo(typeof(Transform)));
            Assert.That(first.Priority.Items[0].transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
            Assert.That(second.Priority.Items[0].transition.Nodes.Cast<object>().Count(), Is.EqualTo(1));
            Assert.That(new[] { EditorJsonUtility.ToJson(first), EditorJsonUtility.ToJson(second) }, Is.EqualTo(before));
        }
    }
}