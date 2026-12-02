namespace MonkeMessaging.Patches;

public static class HarmonyPatches
{
    private static HarmonyLib.Harmony? _patcher;

    public static void Patch() {
        if (_patcher == null) _patcher = new HarmonyLib.Harmony(Constants.Guid);
        _patcher.PatchAll();
    }

    public static void Unpatch() {
        _patcher?.UnpatchSelf();
    }
}
