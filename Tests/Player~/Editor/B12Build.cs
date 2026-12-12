using System;
using System.Linq;
using LitMotion;
using RiseOn.Transitions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class B12Build {
    public static void Prepare() {
        const string Folder = "Assets/B12";
        var scene = EditorSceneManager.OpenScene("Assets/S1LinkerFixtures/Closed.unity");
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var group = settings.FindGroup("B12 content");
        if (!group) group = settings.CreateGroup("B12 content", false, false, false, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
        foreach (var entry in group.entries.ToArray()) settings.RemoveAssetEntry(entry.guid);
        var schema = group.GetSchema<BundledAssetGroupSchema>();
        schema.IncludeInBuild = true;
        schema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
        schema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
        AssetDatabase.DeleteAsset(Folder); AssetDatabase.CreateFolder("Assets", "B12");
        var host = new GameObject("B12 scene").AddComponent<B12Host>();
        Fill(host, "Scene");
        var prefabHost = new GameObject("B12 prefab").AddComponent<B12Host>(); Fill(prefabHost, "Prefab");
        host.prefab = PrefabUtility.SaveAsPrefabAsset(prefabHost.gameObject, Folder + "/Host.prefab");
        UnityEngine.Object.DestroyImmediate(prefabHost.gameObject);
        var single = Single("AddressableSingle", 4); var assetItem = Single("AddressableItem", 8);
        var list = List("AddressableList", assetItem);
        foreach (var pair in new[] { (Asset: (TransitionAsset)single, Key: "b12-single"), (Asset: (TransitionAsset)list, Key: "b12-priority") }) {
            var entry = settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(pair.Asset)), group);
            entry.address = pair.Key;
        }
        EditorUtility.SetDirty(settings); AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("B12 scene could not be saved.");

        static TransitionSingle Single(string name, float amount) {
            var single = ScriptableObject.CreateInstance<TransitionSingle>(); single.name = name;
            single.Set(new TransitionUnboundTarget<B12Target>().Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(amount), Ease.Linear)));
            AssetDatabase.CreateAsset(single, "Assets/B12/" + name + ".asset"); return single;
        }
        static TransitionPriorityList List(string name, TransitionSingle single) {
            var list = ScriptableObject.CreateInstance<TransitionPriorityList>(); list.name = name; list.SetTargetType<IB12Target>();
            list.Priority.Items.Add(TransitionPriorityItem.FromAsset(single));
            list.Priority.Items.Add(TransitionPriorityItem.Inline(new TransitionUnboundTarget<IB12Target>().Add(target => target.Value, new AdditionModifier<object, float>(new ConstantSource<float>(6), Ease.Linear))));
            AssetDatabase.CreateAsset(list, "Assets/B12/" + name + ".asset"); return list;
        }
        static void Fill(B12Host host, string prefix) {
            var target = host.gameObject.AddComponent<B12Target>();
            host.single = Single(prefix + "Single", 4); host.priority = List(prefix + "List", Single(prefix + "Item", 8));
            host.assigned.Asset = host.single; host.assigned.Target = target; host.supplied.Asset = host.priority;
        }
    }
}