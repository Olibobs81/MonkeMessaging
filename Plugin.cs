using System.Collections;
using BepInEx;
using BepInEx.Configuration;
using GorillaNetworking;
using MonkeMessaging.Classes;
using MonkeMessaging.Patches;
using MonkeMessaging.Utilities;
using UnityEngine;

namespace MonkeMessaging;

[BepInPlugin(Constants.Guid, Constants.Name, Constants.Version)]
public class Plugin : BaseUnityPlugin
{
    public static Plugin Instance { get; private set; } = null!;

    public GorillaLog Log = new();
    public ServerStuff Client { get; private set; } = null!;
    public MenuStuff UI { get; private set; } = null!;
    public string PlayerId { get; private set; } = "";

    private ConfigEntry<string> _backendUrlEntry = null!;
    private float _snowTimer;

    private void Awake()
    {
        Instance = this;
        SaveFile.Init(Application.persistentDataPath);
        _backendUrlEntry = Config.Bind("Server", "Url", Constants.DefaultServerUrl, "MonkeMessaging backend URL");

        Client = new ServerStuff(_backendUrlEntry.Value);
        UI = new MenuStuff(Client);
        HarmonyPatches.Patch();
    }
    private void Start() {
        GorillaTagger.OnPlayerSpawned(() => MethodUtilities.Attempt(OnPlayerSpawned));
    }

    private void OnPlayerSpawned() {
        Client.HookRoomEvents();
        StartCoroutine(WaitForPlayerId());
    }


    private IEnumerator WaitForPlayerId()
    {
        while (PlayFabAuthenticator.instance == null || string.IsNullOrEmpty(PlayFabAuthenticator.instance.GetPlayFabPlayerId())) {
            yield return new WaitForSeconds(0.5f);
        }

        string pid = PlayFabAuthenticator.instance.GetPlayFabPlayerId().Trim().ToUpperInvariant();
        PlayerId = pid;
        _ = Client.StartSessionAsync(PlayerId);
    }

    private void Update() {
        Client?.DrainMainThread();

        if (Client != null && UI != null && Client.XmasEnabled && !UI.InOfficialMail && !UI.Busy) {
            var pc = GorillaComputer.instance;
            if (pc != null && pc.currentState == GorillaComputer.ComputerState.Messages) {
                _snowTimer += Time.deltaTime;
                if (_snowTimer >= 0.8f) {
                    _snowTimer = 0f;
                    UI.TickSnow();
                    UI.RefreshComputer();
                }
            }
        }
    }

    private void OnDestroy() {
        HarmonyPatches.Unpatch();
        Client?.Dispose();
        Log.Dispose();
    }
}
