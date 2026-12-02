using System.Collections.Generic;
using GorillaNetworking;
using HarmonyLib;
using UnityEngine;

namespace MonkeMessaging.Patches;

[HarmonyPatch]
public static class ComputerPatches
{
    private static readonly HashSet<BananaMailDisplay> _mailDisplays = new();

    public static void RefreshBananaBlink()
    {
        if (_mailDisplays.Count == 0) {
            foreach (var foundDisp in Object.FindObjectsByType<BananaMailDisplay>(FindObjectsSortMode.None))
                _mailDisplays.Add(foundDisp);
        }

        foreach (var d in _mailDisplays)
        {
            if (d != null && d.isActiveAndEnabled) UpdateDisplayBlink(d);
        }
    }


    [HarmonyPatch(typeof(GorillaComputer), "ProcessMessagesKey")]
    [HarmonyPrefix]
    private static bool OnMessagesKey(GorillaComputer __instance)
    {
        var ui = Plugin.Instance?.UI;
        if (ui == null || ui.InOfficialMail) return true;

        if (__instance.currentState != GorillaComputer.ComputerState.Messages) ui.Open(__instance);
        else ui.Close(__instance);

        return false;
    }

    [HarmonyPatch(typeof(GorillaComputer), "ProcessMessagesState")]
    [HarmonyPrefix]
    private static bool OnMessagesState(GorillaComputer __instance, GorillaKeyboardBindings buttonPressed)
    {
        var ui = Plugin.Instance?.UI;
        if (ui == null) return true;

        if (ui.InOfficialMail) {
            if (buttonPressed == GorillaKeyboardBindings.delete) {
                ui.ReturnFromOfficialMail();
                return false;
            }
            return true;
        }

        ui.HandleKey(__instance, buttonPressed);
        return false;
    }

    [HarmonyPatch(typeof(GorillaComputer), "MessagesScreen")]
    [HarmonyPrefix]
    private static bool OnMessagesScreen(GorillaComputer __instance)
    {
        var ui = Plugin.Instance?.UI;
        if (ui == null || ui.InOfficialMail) return true;

        __instance.screenText.Set(ui.Render());
        return false;
    }

    [HarmonyPatch(typeof(BananaMailDisplay), "OnEnable")]
    [HarmonyPostfix]
    private static void OnDisplayEnable(BananaMailDisplay __instance) {
        _mailDisplays.Add(__instance);
    }
    [HarmonyPatch(typeof(BananaMailDisplay), "OnDisable")]
    [HarmonyPrefix]
    private static void OnDisplayDisable(BananaMailDisplay __instance) {
        _mailDisplays.Remove(__instance);
    }
    [HarmonyPatch(typeof(BananaMailDisplay), "OnDestroy")]
    [HarmonyPrefix]
    private static void OnDisplayDestroy(BananaMailDisplay __instance) {
        _mailDisplays.Remove(__instance);
    }

    [HarmonyPatch(typeof(BananaMailDisplay), "BananaMail_BananaMailStatusChange")]
    [HarmonyPrefix]
    private static bool OnDisplayStatusChange(BananaMailDisplay __instance) {
        UpdateDisplayBlink(__instance);
        return false;
    }

    private static void UpdateDisplayBlink(BananaMailDisplay mailDisplay)
    {
        mailDisplay.StopAllCoroutines();

        int vanillaCnt = 0;
        if (BananaMail.Status == BananaMail.BananaMailStatus.ready) vanillaCnt = BananaMail.Unread;

        var c = Plugin.Instance?.Client;
        int modCnt = (c != null && c.BlinkEnabled) ? c.UnreadTotal : 0;

        int total = vanillaCnt + modCnt;
        if (total > 0) mailDisplay.StartCoroutine(mailDisplay.cr_Blink(Mathf.Min(total, 5)));
        else mailDisplay.HighlightOff?.Invoke();
    }
}
