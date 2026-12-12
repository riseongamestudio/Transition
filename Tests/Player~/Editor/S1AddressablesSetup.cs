using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;

public static class S1AddressablesSetup {
    public static void Add(string path) {
        var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
        var group = settings.FindGroup("S1 Linker");
        if (!group) group = settings.CreateGroup("S1 Linker", false, false, false, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
        group.GetSchema<BundledAssetGroupSchema>().IncludeInBuild = true;
        settings.CreateOrMoveEntry(AssetDatabase.AssetPathToGUID(path), group).address = "S1Addressable";
        AssetDatabase.SaveAssets();
    }
}