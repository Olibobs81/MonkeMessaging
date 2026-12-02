using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace MonkeMessaging.Utilities;

public static class AssetBundleUtilities
{
    private static readonly Dictionary<string, AssetBundle> _loadedBundles = new();

    public static bool LoadToCache(string resourcePath, out AssetBundle? outBundle)
    {
        _loadedBundles.TryGetValue(resourcePath, out var cachedBundle);
        if (cachedBundle == null)
            cachedBundle = AssetBundle.LoadFromStream(Assembly.GetExecutingAssembly().GetManifestResourceStream(resourcePath));

        if (cachedBundle == null)
        {
            Debug.LogError("The asset bundle has failed to load.");
            outBundle = null;
            return false;
        }

        _loadedBundles.TryAdd(resourcePath, cachedBundle);
        outBundle = cachedBundle;
        return true;
    }

    public static AssetBundle? LoadAssetBundle(string resourcePath)
    {
        if (LoadToCache(resourcePath, out var outBundle))
            return outBundle;

        return null;
    }

    public static T Load<T>(string resourcePath, string assetName) where T : Object
    {
        var loadedBundle = LoadAssetBundle(resourcePath);
        var loadedAsset = loadedBundle?.LoadAsset<T>(assetName);

        if (loadedBundle == null || loadedAsset == null)
        {
            Debug.LogError(
                $"Cannot load assetbundle \"{resourcePath}\" object \"{assetName}\" to type \"{typeof(T).FullName}.\nValid streams: \n\t{Assembly.GetExecutingAssembly().GetManifestResourceNames().Join("\n\t")}");
            return null!;
        }

        return (T)loadedAsset;
    }

    public static void FreeCache()
    {
        foreach (var loadedBundle in _loadedBundles.Values)
            loadedBundle.Unload(false);

        _loadedBundles.Clear();
    }

    public static GameObject Load(string resourcePath, string assetName)
    {
        return Load<GameObject>(resourcePath, assetName);
    }

    public static bool LoadToCache(string resourcePath)
    {
        return LoadToCache(resourcePath, out AssetBundle? _);
    }
}
