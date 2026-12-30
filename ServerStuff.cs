using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GorillaNetworking;
using GorillaTagScripts;
using Newtonsoft.Json;

namespace MonkeMessaging;

public class ServerStuff : IDisposable
{
    private readonly string _workerBaseUrl;
    private readonly HttpClient _httpClient;
    private readonly ConcurrentQueue<Action> _unityActions = new();
    private readonly SemaphoreSlim _socketWriteLock = new(1, 1);
    private readonly SemaphoreSlim _keySyncLock = new(1, 1);

    private CancellationTokenSource? _socketCancel;
    private ClientWebSocket? _liveSocket;
    private string _playFabId = "";
    private bool _insideRoom;
    private string? _currentLobby;
    private bool _lobbyIsPrivate;
    private bool _lobbyHooksReady;

    public SavedAccount? Account { get; private set; }
    public bool AccountExistsOnServer { get; private set; }
    public bool SessionReady { get; private set; }
    public bool IsOffline { get; private set; }
    public bool IsBanned { get; private set; }
    public string? BanReason { get; private set; }
    public long MutedUntil { get; private set; }
    public string? MuteReason { get; private set; }
    public bool WsConnected { get; private set; }
    public string StatusText { get; private set; } = "CONNECTING...";
    public string? ActiveChatFriendId { get; set; }
    public string? ActiveGroupId { get; set; }

    public List<FriendInfo> Friends { get; } = new();
    public List<FriendRequestInfo> Requests { get; } = new();
    public List<BlockedUserInfo> Blocked { get; } = new();
    public List<GroupInfo> Groups { get; } = new();
    public Dictionary<string, List<ChatMessage>> MessagesByFriend { get; } = new();
    public Dictionary<string, List<GroupMessage>> MessagesByGroup { get; } = new();
    public Dictionary<string, Dictionary<int, string>> GroupKeysById { get; } = new();

    public int UnreadMessages => Friends.Sum(fr => fr.UnreadCount) + Groups.Sum(g => g.UnreadCount);
    public int IncomingRequests => Requests.Count(r => r.Incoming);
    public int UnreadTotal => UnreadMessages + IncomingRequests;
    public bool BlinkEnabled => Account?.BlinkEnabled ?? true;
    public bool FilterEnabled => Account?.FilterEnabled ?? true;
    public bool XmasEnabled => Account?.XmasMode ?? true;

    public event Action? StateChanged;

    public ServerStuff(string serverOrigin) {
        _workerBaseUrl = serverOrigin.TrimEnd('/');
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    }

    public string FilterText(string rawInput)
    {
        if (FilterEnabled) return BadWords.Censor(rawInput);
        return rawInput;
    }

    public void DrainMainThread()
    {
        while (_unityActions.TryDequeue(out var job)) {
            try { job(); }
            catch (Exception ex) { Plugin.Instance?.Log.WriteException(ex); }
        }
    }

    public void HookRoomEvents()
    {
        if (_lobbyHooksReady || NetworkSystem.Instance == null) return;
        NetworkSystem.Instance.OnJoinedRoomEvent += SyncRoomState;
        NetworkSystem.Instance.OnReturnedToSinglePlayer += OnRoomLeft;
        _lobbyHooksReady = true;
        SyncRoomState();
    }

    public void UnhookRoomEvents() {
        if (!_lobbyHooksReady || NetworkSystem.Instance == null) return;
        NetworkSystem.Instance.OnJoinedRoomEvent -= SyncRoomState;
        NetworkSystem.Instance.OnReturnedToSinglePlayer -= OnRoomLeft;
        _lobbyHooksReady = false;
    }


    public async Task StartSessionAsync(string playFabId)
    {
        _playFabId = playFabId;
        SessionReady = false;
        IsOffline = false;
        IsBanned = false;
        BanReason = null;
        StatusText = "CONNECTING...";
        _unityActions.Enqueue(() => StateChanged?.Invoke());

        var cachedAcc = SaveFile.Load(playFabId);
        if (cachedAcc != null)
        {
            Account = cachedAcc;
            bool ok = await RefreshAllAsync();
            if (ok) {
                SessionReady = true;
                StartWebSocket();
                _unityActions.Enqueue(() => StateChanged?.Invoke());
                return;
            }
            if (IsBanned || IsOffline) {
                SessionReady = true;
                if (IsOffline && !IsBanned) StartWebSocket();
                _unityActions.Enqueue(() => StateChanged?.Invoke());
                return;
            }
        }

        await CheckAccountStatusAsync();
        SessionReady = true;
        _unityActions.Enqueue(() => StateChanged?.Invoke());
    }

    private async Task CheckAccountStatusAsync()
    {
        try {
            string url = _workerBaseUrl + "/api/account/status?playerId=" + Uri.EscapeDataString(_playFabId);
            using var resp = await _httpClient.GetAsync(url);
            if (!resp.IsSuccessStatusCode) {
                IsOffline = true;
                StatusText = "SERVER UNAVAILABLE";
                return;
            }

            string rawJson = await resp.Content.ReadAsStringAsync();
            var parsed = JsonConvert.DeserializeObject<AccountStatusResponse>(rawJson);
            AccountExistsOnServer = parsed?.Exists ?? false;
            IsOffline = false;
            StatusText = "";
        } catch (HttpRequestException ex) {
            IsOffline = true;
            StatusText = "CANNOT REACH SERVER";
            _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine("[MonkeMessaging] Account check failed: " + ex.Message));
        } catch (TaskCanceledException) {
            IsOffline = true;
            StatusText = "SERVER TIMED OUT";
        } catch (Exception ex) {
            IsOffline = true;
            StatusText = "CANNOT REACH SERVER";
            _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine("[MonkeMessaging] Status check error: " + ex.Message));
        }
    }

    public async Task<(bool ok, string? error, bool showWelcome)> RegisterAsync(string desiredName)
    {
        var (createdPriv, createdPub, backupCode, keyBackupBlob, authHash) = await Task.Run(() => {
            var kp = EncryptionStuff.GenerateKeyPair();
            string code = EncryptionStuff.GenerateRecoveryCode(12);
            string? wrapped = EncryptionStuff.EncryptPrivateKey(kp.privateKey, code);
            string hash = EncryptionStuff.RecoveryAuthHash(code);
            return (kp.privateKey, kp.publicKey, code, wrapped, hash);
        });

        var (status, rawJson, err) = await SendJsonAsync("POST", "/api/register", new {
            playerId = _playFabId,
            username = desiredName,
            publicKey = createdPub,
            encryptedPrivateKey = keyBackupBlob,
            recoveryAuth = authHash
        }, useAuth: false);

        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "COULD NOT REGISTER", false);

        var res = JsonConvert.DeserializeObject<RegisterResponse>(rawJson);
        if (res == null || string.IsNullOrEmpty(res.Token)) return (false, "BAD SERVER RESPONSE", false);

        Account = new SavedAccount {
            PlayerId = _playFabId,
            UserId = res.UserId,
            Username = res.Username,
            Token = res.Token,
            RecoveryCode = string.IsNullOrEmpty(res.RecoveryCode) ? backupCode : res.RecoveryCode!,
            Privacy = res.Privacy,
            BlinkEnabled = true,
            FilterEnabled = true,
            XmasMode = true,
            PublicKey = createdPub,
            PrivateKey = createdPriv
        };
        SaveFile.Save(Account);
        AccountExistsOnServer = true;
        IsOffline = false;
        IsBanned = false;
        BanReason = null;

        await RefreshAllAsync();
        StartWebSocket();
        return (true, null, true);
    }

    public async Task<(bool ok, string? error)> RecoverAsync(string inputCode)
    {
        string normCode = EncryptionStuff.NormalizeRecoveryCode(inputCode);
        string authHash = EncryptionStuff.RecoveryAuthHash(normCode);
        string? oldShortCode = normCode.Length <= 8 ? normCode : null;

        var (status, rawJson, err) = await SendJsonAsync("POST", "/api/recover", new {
            playerId = _playFabId,
            recoveryAuth = authHash,
            legacyCode = oldShortCode
        }, useAuth: false);

        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "RECOVERY FAILED");

        var res = JsonConvert.DeserializeObject<RecoverResponse>(rawJson);
        if (res == null || string.IsNullOrEmpty(res.Token)) return (false, "BAD SERVER RESPONSE");

        string? unlockedPriv = null;
        if (!string.IsNullOrEmpty(res.EncryptedPrivateKey))
            unlockedPriv = await Task.Run(() => EncryptionStuff.DecryptPrivateKey(res.EncryptedPrivateKey, normCode));

        Account = new SavedAccount {
            PlayerId = _playFabId,
            UserId = res.UserId,
            Username = res.Username,
            Token = res.Token,
            RecoveryCode = normCode,
            Privacy = res.Privacy,
            BlinkEnabled = Account?.BlinkEnabled ?? true,
            FilterEnabled = Account?.FilterEnabled ?? true,
            XmasMode = Account?.XmasMode ?? true,
            PublicKey = unlockedPriv != null ? (res.PublicKey ?? "") : "",
            PrivateKey = unlockedPriv ?? string.Empty
        };
        SaveFile.Save(Account);
        AccountExistsOnServer = true;
        IsOffline = false;
        IsBanned = false;
        BanReason = null;

        await RefreshAllAsync();
        StartWebSocket();
        return (true, null);
    }

    public async Task<(bool ok, string? codeOrError)> RegenerateRecoveryCodeAsync()
    {
        if (Account == null) return (false, "NOT SIGNED IN");

        bool hadKeys = !string.IsNullOrEmpty(Account.PrivateKey) && !string.IsNullOrEmpty(Account.PublicKey);
        string savedPriv = Account.PrivateKey;
        string savedPub = Account.PublicKey;

        var (nextPriv, nextPub, freshCode, keyBackupBlob, authHash) = await Task.Run(() => {
            string privChoice = hadKeys ? savedPriv : "";
            string pubChoice = hadKeys ? savedPub : "";
            if (!hadKeys) {
                var kp = EncryptionStuff.GenerateKeyPair();
                privChoice = kp.privateKey;
                pubChoice = kp.publicKey;
            }
            string code = EncryptionStuff.GenerateRecoveryCode(12);
            string? wrapped = EncryptionStuff.EncryptPrivateKey(privChoice, code);
            string hash = EncryptionStuff.RecoveryAuthHash(code);
            return (privChoice, pubChoice, code, wrapped, hash);
        });

        HttpStatusCode status;
        string? err;

        if (!hadKeys) {
            (status, _, err) = await SendJsonAsync("POST", "/api/keys", new {
                publicKey = nextPub,
                encryptedPrivateKey = keyBackupBlob,
                recoveryAuth = authHash
            }, useAuth: true);
        } else {
            (status, _, err) = await SendJsonAsync("POST", "/api/recovery/regenerate", new {
                recoveryAuth = authHash,
                encryptedPrivateKey = keyBackupBlob
            }, useAuth: true);
        }

        if (status != HttpStatusCode.OK) return (false, err ?? "FAILED TO UPDATE CODE");

        Account.PrivateKey = nextPriv;
        Account.PublicKey = nextPub;
        Account.RecoveryCode = freshCode;
        SaveFile.Save(Account);

        _unityActions.Enqueue(() => StateChanged?.Invoke());
        return (true, freshCode);
    }


    public async Task<bool> RefreshAllAsync()
    {
        if (Account == null) return false;

        var (status, rawJson, _) = await SendJsonAsync("GET", "/api/me", null, useAuth: true);
        if (IsBanned) return false;

        if (status == HttpStatusCode.Unauthorized) {
            StopWebSocket();
            Account = null;
            SaveFile.Clear();
            await CheckAccountStatusAsync();
            _unityActions.Enqueue(() => StateChanged?.Invoke());
            return false;
        }

        if (status != HttpStatusCode.OK || rawJson == null) {
            IsOffline = true;
            StatusText = "CANNOT REACH SERVER";
            _unityActions.Enqueue(() => StateChanged?.Invoke());
            return false;
        }

        var meData = JsonConvert.DeserializeObject<MeResponse>(rawJson);
        if (meData == null) return false;

        IsOffline = false;
        StatusText = "";

        string? myPriv = Account?.PrivateKey;
        string? myPub = !string.IsNullOrEmpty(Account?.PublicKey) ? Account!.PublicKey : meData.PublicKey;
        foreach (var fr in meData.Friends) {
            fr.LastMessageText = fr.LastMessage != null ? DecryptWire(myPriv, fr.PublicKey, fr.LastMessage) : null;
        }

        var nextGroupKeys = new Dictionary<string, Dictionary<int, string>>();
        foreach (var g in meData.Groups) {
            var verMap = new Dictionary<int, string>();
            var pubByUid = new Dictionary<string, string>();
            foreach (var mem in g.Members) {
                if (!string.IsNullOrEmpty(mem.PublicKey)) pubByUid[mem.UserId] = mem.PublicKey!;
            }
            if (!string.IsNullOrEmpty(meData.UserId) && !string.IsNullOrEmpty(myPub)) {
                pubByUid[meData.UserId] = myPub!;
            }
            foreach (var k in g.MyKeys) {
                if (!pubByUid.TryGetValue(k.SenderId, out string? senderPub)) continue;
                string? rawGrpKey = EncryptionStuff.DecryptGroupKey(myPriv, senderPub, k.EncryptedKey);
                if (!string.IsNullOrEmpty(rawGrpKey)) verMap[k.KeyVersion] = rawGrpKey!;
            }
            nextGroupKeys[g.Id] = verMap;
            if (g.LastMessage != null && verMap.TryGetValue(g.LastMessageKeyVersion, out string? lastKey)) {
                g.LastMessageText = DecryptGroupWire(lastKey, g.LastMessage);
            } else if (g.LastMessage != null) {
                g.LastMessageText = "[UNREADABLE MSG]";
            }
        }

        bool needKeyUpload = Account != null && (string.IsNullOrEmpty(Account.PrivateKey) || string.IsNullOrEmpty(Account.PublicKey) || !string.Equals(meData.PublicKey, Account.PublicKey, StringComparison.Ordinal));

        _unityActions.Enqueue(() => {
            MutedUntil = meData.MutedUntil;
            MuteReason = meData.MuteReason;

            if (Account != null) {
                Account.UserId = meData.UserId;
                Account.Username = meData.Username;
                Account.Privacy = meData.Privacy;
                SaveFile.Save(Account);
            }

            Friends.Clear();
            Friends.AddRange(meData.Friends);
            SortFriends();

            Requests.Clear();
            Requests.AddRange(meData.Requests);

            Blocked.Clear();
            Blocked.AddRange(meData.Blocked);

            GroupKeysById.Clear();
            foreach (var kv in nextGroupKeys) GroupKeysById[kv.Key] = kv.Value;

            Groups.Clear();
            Groups.AddRange(meData.Groups);
            SortGroups();

            StateChanged?.Invoke();
        });

        if (needKeyUpload) await EnsureKeysUploadedAsync(meData.PublicKey);
        return true;
    }

    private async Task EnsureKeysUploadedAsync(string? remotePublicKey)
    {
        if (Account == null) return;

        await _keySyncLock.WaitAsync();
        try {
            if (Account == null) return;

            bool localReady = !string.IsNullOrEmpty(Account.PrivateKey) && !string.IsNullOrEmpty(Account.PublicKey);
            if (localReady && string.Equals(remotePublicKey, Account.PublicKey, StringComparison.Ordinal)) return;

            string savedPriv = Account.PrivateKey;
            string savedPub = Account.PublicKey;
            string savedCode = Account.RecoveryCode;

            var (syncPriv, syncPub, syncCode, keyBackupBlob, authHash) = await Task.Run(() => {
                string privChoice = savedPriv;
                string pubChoice = savedPub;
                if (string.IsNullOrEmpty(privChoice) || string.IsNullOrEmpty(pubChoice)) {
                    var kp = EncryptionStuff.GenerateKeyPair();
                    privChoice = kp.privateKey;
                    pubChoice = kp.publicKey;
                }

                string codeChoice = savedCode;
                if (string.IsNullOrEmpty(codeChoice) || codeChoice.Length < 12) codeChoice = EncryptionStuff.GenerateRecoveryCode(12);

                string? wrapped = EncryptionStuff.EncryptPrivateKey(privChoice, codeChoice);
                string hash = EncryptionStuff.RecoveryAuthHash(codeChoice);
                return (privChoice, pubChoice, codeChoice, wrapped, hash);
            });

            var (status, _, _) = await SendJsonAsync("POST", "/api/keys", new {
                publicKey = syncPub,
                encryptedPrivateKey = keyBackupBlob,
                recoveryAuth = authHash
            }, useAuth: true);

            if (status == HttpStatusCode.OK && Account != null) {
                Account.PrivateKey = syncPriv;
                Account.PublicKey = syncPub;
                Account.RecoveryCode = syncCode;
                SaveFile.Save(Account);
                _unityActions.Enqueue(() => StateChanged?.Invoke());
            }
        } finally {
            _keySyncLock.Release();
        }
    }

    public async Task<(bool ok, string? message)> SendFriendRequestAsync(string friendHandle)
    {
        var (status, rawJson, err) = await SendJsonAsync("POST", "/api/friends/request", new { username = friendHandle }, useAuth: true);
        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "COULD NOT SEND REQUEST");

        var res = JsonConvert.DeserializeObject<FriendRequestResponse>(rawJson);
        await RefreshAllAsync();
        if (res?.Status == "accepted") return (true, $"ADDED {res.Username} AS FRIEND");
        return (true, $"REQUEST SENT TO {res?.Username ?? friendHandle}");
    }

    public async Task<(bool ok, string? error)> RespondFriendRequestAsync(string targetId, bool shouldAccept)
    {
        var (status, _, err) = await SendJsonAsync("POST", "/api/friends/respond", new { userId = targetId, accept = shouldAccept }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "REQUEST FAILED");
        await RefreshAllAsync();
        return (true, null);
    }

    public async Task<(bool ok, string? error)> RemoveFriendAsync(string targetId)
    {
        var (status, _, err) = await SendJsonAsync("POST", "/api/friends/remove", new { userId = targetId }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "FAILED TO REMOVE");
        await RefreshAllAsync();
        return (true, null);
    }

    public async Task<(bool ok, string? error)> SetBlockedAsync(string targetId, bool blockFlag)
    {
        var (status, _, err) = await SendJsonAsync("POST", "/api/friends/block", new { userId = targetId, block = blockFlag }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "FAILED TO UPDATE BLOCK");
        await RefreshAllAsync();
        return (true, null);
    }

    public async Task<(bool ok, string? error)> LoadMessagesAsync(string buddyId)
    {
        string path = "/api/messages?limit=40&with=" + Uri.EscapeDataString(buddyId);
        var (status, rawJson, err) = await SendJsonAsync("GET", path, null, useAuth: true);
        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "COULD NOT LOAD CHAT");

        var msgResp = JsonConvert.DeserializeObject<MessagesResponse>(rawJson);
        if (msgResp == null) return (false, "BAD SERVER RESPONSE");

        _unityActions.Enqueue(() => {
            string? myPriv = Account?.PrivateKey;
            var fr = Friends.FirstOrDefault(f => f.UserId == buddyId);
            string? theirPub = fr?.PublicKey;

            foreach (var m in msgResp.Messages) m.DisplayBody = DecryptWire(myPriv, theirPub, m.Body);

            MessagesByFriend[buddyId] = msgResp.Messages;
            if (fr != null) {
                fr.UnreadCount = 0;
                if (msgResp.Messages.Count > 0) {
                    var last = msgResp.Messages[msgResp.Messages.Count - 1];
                    fr.LastMessage = last.Body;
                    fr.LastMessageText = last.DisplayBody;
                    fr.LastMessageAt = last.CreatedAt;
                }
            }
            SortFriends();
            StateChanged?.Invoke();
        });

        return (true, null);
    }

    public async Task<(bool ok, string? error)> SendMessageAsync(string buddyId, string plainDraft)
    {
        string cleanTxt = CleanOutgoingText(plainDraft);
        if (cleanTxt.Length == 0) return (false, "MESSAGE CANNOT BE EMPTY");
        if (cleanTxt.Length > 160) return (false, "MESSAGE TOO LONG (MAX 160)");

        string? myPriv = Account?.PrivateKey;
        string? theirPub = Friends.FirstOrDefault(f => f.UserId == buddyId)?.PublicKey;
        if (string.IsNullOrEmpty(myPriv) || string.IsNullOrEmpty(theirPub)) return (false, "FRIEND MUST UPDATE MOD FOR E2EE");

        string? sealedBody = EncryptionStuff.EncryptMessage(myPriv!, theirPub!, cleanTxt);
        if (string.IsNullOrEmpty(sealedBody)) return (false, "ENCRYPTION FAILED");

        var (status, rawJson, err) = await SendJsonAsync("POST", "/api/messages", new {
            toUserId = buddyId,
            body = sealedBody
        }, useAuth: true);

        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "FAILED TO SEND");

        var sendResp = JsonConvert.DeserializeObject<SendMessageResponse>(rawJson);
        if (sendResp?.Message != null) {
            var confirmed = sendResp.Message;
            confirmed.DisplayBody = cleanTxt;
            _unityActions.Enqueue(() => {
                AppendLocalMessage(buddyId, confirmed, markUnread: false);
                StateChanged?.Invoke();
            });
        }

        return (true, null);
    }

    public async Task<(bool ok, string? error)> LoadGroupMessagesAsync(string groupId)
    {
        string path = "/api/groups/messages?limit=40&groupId=" + Uri.EscapeDataString(groupId);
        var (status, rawJson, err) = await SendJsonAsync("GET", path, null, useAuth: true);
        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "COULD NOT LOAD GROUP");

        var msgResp = JsonConvert.DeserializeObject<GroupMessagesResponse>(rawJson);
        if (msgResp == null) return (false, "BAD SERVER RESPONSE");

        _unityActions.Enqueue(() => {
            GroupKeysById.TryGetValue(groupId, out var verMap);
            foreach (var m in msgResp.Messages) {
                string? gKey = (verMap != null && verMap.TryGetValue(m.KeyVersion, out string? found)) ? found : null;
                m.DisplayBody = DecryptGroupWire(gKey, m.Body);
            }
            MessagesByGroup[groupId] = msgResp.Messages;
            var grp = Groups.FirstOrDefault(g => g.Id == groupId);
            if (grp != null) {
                grp.UnreadCount = 0;
                if (msgResp.Messages.Count > 0) {
                    var last = msgResp.Messages[msgResp.Messages.Count - 1];
                    grp.LastMessage = last.Body;
                    grp.LastMessageText = last.DisplayBody;
                    grp.LastMessageSenderName = last.SenderUsername;
                    grp.LastMessageKeyVersion = last.KeyVersion;
                    grp.LastMessageAt = last.CreatedAt;
                }
            }
            SortGroups();
            StateChanged?.Invoke();
        });

        return (true, null);
    }

    public async Task<(bool ok, string? error)> SendGroupMessageAsync(string groupId, string plainDraft)
    {
        string cleanTxt = CleanOutgoingText(plainDraft);
        if (cleanTxt.Length == 0) return (false, "MESSAGE CANNOT BE EMPTY");
        if (cleanTxt.Length > 160) return (false, "MESSAGE TOO LONG (MAX 160)");

        var grp = Groups.FirstOrDefault(g => g.Id == groupId);
        if (grp == null) return (false, "GROUP NOT FOUND");

        string? gKey = GetCurrentGroupKey(groupId, grp.CurrentKeyVersion);
        if (string.IsNullOrEmpty(gKey)) return (false, "GROUP E2EE KEY UNAVAILABLE");

        string? sealedBody = EncryptionStuff.EncryptGroupMessage(gKey, cleanTxt);
        if (string.IsNullOrEmpty(sealedBody)) return (false, "ENCRYPTION FAILED");

        var (status, rawJson, err) = await SendJsonAsync("POST", "/api/groups/messages", new {
            groupId,
            keyVersion = grp.CurrentKeyVersion,
            body = sealedBody
        }, useAuth: true);
        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "FAILED TO SEND");

        var sendResp = JsonConvert.DeserializeObject<SendGroupMessageResponse>(rawJson);
        if (sendResp?.Message != null) {
            var confirmed = sendResp.Message;
            confirmed.DisplayBody = cleanTxt;
            _unityActions.Enqueue(() => {
                AppendLocalGroupMessage(groupId, confirmed, markUnread: false);
                StateChanged?.Invoke();
            });
        }
        return (true, null);
    }

    public async Task<(bool ok, string? groupIdOrErr)> CreateGroupAsync(string rawName, List<string> friendIds)
    {
        if (Account == null || string.IsNullOrEmpty(Account.PrivateKey) || string.IsNullOrEmpty(Account.PublicKey))
            return (false, "E2EE KEY UNAVAILABLE");

        string cleanName = CleanGroupNameText(rawName);
        if (cleanName.Length < 3) return (false, "NAME MUST BE 3-16 CHARS");
        if (friendIds.Count < 1 || friendIds.Count > 9) return (false, "PICK 1-9 FRIENDS");

        string gKey = EncryptionStuff.GenerateGroupKey();
        string? selfWrapped = EncryptionStuff.EncryptGroupKey(Account.PrivateKey, Account.PublicKey, gKey);
        if (string.IsNullOrEmpty(selfWrapped)) return (false, "KEY WRAP FAILED");

        var memberKeys = new List<object> {
            new { userId = Account.UserId, encryptedKey = selfWrapped }
        };
        foreach (string fid in friendIds) {
            var fr = Friends.FirstOrDefault(f => f.UserId == fid);
            if (fr == null || string.IsNullOrEmpty(fr.PublicKey)) return (false, "FRIEND MISSING E2EE KEY");
            string? wrapped = EncryptionStuff.EncryptGroupKey(Account.PrivateKey, fr.PublicKey!, gKey!);
            if (string.IsNullOrEmpty(wrapped)) return (false, "KEY WRAP FAILED");
            memberKeys.Add(new { userId = fid, encryptedKey = wrapped });
        }

        var (status, rawJson, err) = await SendJsonAsync("POST", "/api/groups", new {
            name = cleanName,
            memberKeys
        }, useAuth: true);
        if (status != HttpStatusCode.OK || rawJson == null) return (false, err ?? "COULD NOT CREATE GROUP");

        var res = JsonConvert.DeserializeObject<CreateGroupResponse>(rawJson);
        if (res == null || !res.Ok || string.IsNullOrEmpty(res.GroupId)) return (false, "BAD SERVER RESPONSE");

        await RefreshAllAsync();
        return (true, res.GroupId);
    }

    public async Task<(bool ok, string? error)> AddGroupMemberAsync(string groupId, string friendId)
    {
        if (Account == null || string.IsNullOrEmpty(Account.PrivateKey)) return (false, "E2EE KEY UNAVAILABLE");
        var grp = Groups.FirstOrDefault(g => g.Id == groupId);
        var fr = Friends.FirstOrDefault(f => f.UserId == friendId);
        if (grp == null || fr == null || string.IsNullOrEmpty(fr.PublicKey)) return (false, "KEY UNAVAILABLE");

        string? gKey = GetCurrentGroupKey(groupId, grp.CurrentKeyVersion);
        if (string.IsNullOrEmpty(gKey)) return (false, "GROUP KEY UNAVAILABLE");

        string? wrapped = EncryptionStuff.EncryptGroupKey(Account.PrivateKey, fr.PublicKey!, gKey!);
        if (string.IsNullOrEmpty(wrapped)) return (false, "KEY WRAP FAILED");

        var (status, _, err) = await SendJsonAsync("POST", "/api/groups/add", new {
            groupId,
            userId = friendId,
            keyVersion = grp.CurrentKeyVersion,
            encryptedKey = wrapped
        }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "FAILED TO ADD");

        await RefreshAllAsync();
        return (true, null);
    }

    public async Task<(bool ok, string? error)> KickGroupMemberAsync(string groupId, string targetUserId)
    {
        if (Account == null || string.IsNullOrEmpty(Account.PrivateKey) || string.IsNullOrEmpty(Account.PublicKey))
            return (false, "E2EE KEY UNAVAILABLE");
        var grp = Groups.FirstOrDefault(g => g.Id == groupId);
        if (grp == null) return (false, "GROUP NOT FOUND");

        string nextKey = EncryptionStuff.GenerateGroupKey();
        var memberKeys = new List<object>();
        foreach (var mem in grp.Members) {
            if (mem.UserId == targetUserId) continue;
            string? pub = mem.UserId == Account.UserId ? Account.PublicKey : mem.PublicKey;
            if (string.IsNullOrEmpty(pub)) return (false, "MEMBER MISSING E2EE KEY");
            string? wrapped = EncryptionStuff.EncryptGroupKey(Account.PrivateKey, pub!, nextKey);
            if (string.IsNullOrEmpty(wrapped)) return (false, "KEY WRAP FAILED");
            memberKeys.Add(new { userId = mem.UserId, encryptedKey = wrapped });
        }

        var (status, _, err) = await SendJsonAsync("POST", "/api/groups/kick", new {
            groupId,
            userId = targetUserId,
            newKeyVersion = grp.CurrentKeyVersion + 1,
            memberKeys
        }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "FAILED TO KICK");

        await RefreshAllAsync();
        return (true, null);
    }

    public async Task<(bool ok, string? error)> RenameGroupAsync(string groupId, string newName)
    {
        string cleanName = CleanGroupNameText(newName);
        if (cleanName.Length < 3) return (false, "NAME MUST BE 3-16 CHARS");
        var (status, _, err) = await SendJsonAsync("POST", "/api/groups/rename", new { groupId, name = cleanName }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "FAILED TO RENAME");
        await RefreshAllAsync();
        return (true, null);
    }

    public async Task<(bool ok, string? error)> LeaveGroupAsync(string groupId)
    {
        var (status, _, err) = await SendJsonAsync("POST", "/api/groups/leave", new { groupId }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "FAILED TO LEAVE");
        await RefreshAllAsync();
        return (true, null);
    }

    public async Task<(bool ok, string? message)> ReportUserAsync(string buddyId, string reportReason, bool shouldBlock)
    {
        string? myPriv = Account?.PrivateKey;
        string? theirPub = Friends.FirstOrDefault(f => f.UserId == buddyId)?.PublicKey;

        List<ChatMessage> evidenceMsgs;
        string fetchPath = "/api/messages?limit=20&with=" + Uri.EscapeDataString(buddyId);
        var (fetchStatus, fetchJson, _) = await SendJsonAsync("GET", fetchPath, null, useAuth: true);
        if (fetchStatus == HttpStatusCode.OK && fetchJson != null) {
            var history = JsonConvert.DeserializeObject<MessagesResponse>(fetchJson);
            evidenceMsgs = history?.Messages ?? new List<ChatMessage>();
        } else if (MessagesByFriend.TryGetValue(buddyId, out var cachedMsgs)) {
            evidenceMsgs = cachedMsgs.Skip(Math.Max(0, cachedMsgs.Count - 20)).ToList();
        } else {
            evidenceMsgs = new List<ChatMessage>();
        }

        var extractedKeys = await Task.Run(() => {
            var tmpKeys = new List<object>();
            foreach (var m in evidenceMsgs) {
                string? k = EncryptionStuff.ExtractMessageKey(myPriv, theirPub, m.Body);
                if (!string.IsNullOrEmpty(k)) tmpKeys.Add(new { messageId = m.Id, key = k });
            }
            return tmpKeys;
        });

        var (status, _, err) = await SendJsonAsync("POST", "/api/reports", new {
            reportedUserId = buddyId,
            reason = reportReason,
            autoBlock = shouldBlock,
            messageKeys = extractedKeys
        }, useAuth: true);

        if (status != HttpStatusCode.OK) return (false, err ?? "COULD NOT SUBMIT REPORT");

        await RefreshAllAsync();
        return (true, shouldBlock ? "REPORTED AND BLOCKED" : "REPORT SENT");
    }

    public async Task<(bool ok, string? error)> CyclePrivacyAsync()
    {
        if (Account == null) return (false, "NOT SIGNED IN");

        string nextMode = "friends";
        if (Account.Privacy == "friends") nextMode = "public_only";
        else if (Account.Privacy == "public_only") nextMode = "hidden";

        var (status, _, err) = await SendJsonAsync("POST", "/api/settings", new { privacy = nextMode }, useAuth: true);
        if (status != HttpStatusCode.OK) return (false, err ?? "COULD NOT SAVE");

        Account.Privacy = nextMode;
        SaveFile.Save(Account);
        _unityActions.Enqueue(() => StateChanged?.Invoke());
        return (true, null);
    }

    public void ToggleBlink() {
        if (Account == null) return;
        Account.BlinkEnabled = !Account.BlinkEnabled;
        SaveFile.Save(Account);
        _unityActions.Enqueue(() => StateChanged?.Invoke());
    }

    public void ToggleFilter() {
        if (Account == null) return;
        Account.FilterEnabled = !Account.FilterEnabled;
        SaveFile.Save(Account);
        _unityActions.Enqueue(() => StateChanged?.Invoke());
    }

    public void ToggleXmas() {
        if (Account == null) return;
        Account.XmasMode = !Account.XmasMode;
        SaveFile.Save(Account);
        _unityActions.Enqueue(() => StateChanged?.Invoke());
    }

    public bool JoinRoom(string rawRoomCode)
    {
        if (string.IsNullOrWhiteSpace(rawRoomCode) || PhotonNetworkController.Instance == null) return false;

        string lobbyCode = new string(rawRoomCode.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (lobbyCode.Length == 0 || lobbyCode.Length > 12) return false;

        JoinType joinMode = (FriendshipGroupDetection.Instance != null && FriendshipGroupDetection.Instance.IsInParty)
            ? JoinType.ForceJoinWithParty
            : JoinType.Solo;

        PhotonNetworkController.Instance.AttemptToJoinSpecificRoom(lobbyCode, joinMode);
        return true;
    }

    private void OnRoomLeft() {
        _insideRoom = false;
        _currentLobby = null;
        _lobbyIsPrivate = false;
        _ = SendPresenceAsync();
    }

    private void SyncRoomState()
    {
        if (NetworkSystem.Instance == null) return;
        _insideRoom = NetworkSystem.Instance.InRoom;
        _currentLobby = _insideRoom ? NetworkSystem.Instance.RoomName : null;
        _lobbyIsPrivate = _insideRoom && NetworkSystem.Instance.SessionIsPrivate;
        _ = SendPresenceAsync();
    }

    private async Task SendPresenceAsync()
    {
        if (_liveSocket == null || _liveSocket.State != WebSocketState.Open) return;

        string json = JsonConvert.SerializeObject(new {
            type = "presence",
            inRoom = _insideRoom,
            roomCode = _currentLobby,
            isPrivate = _lobbyIsPrivate
        });
        await SendWsTextAsync(json);
    }


    private void StartWebSocket()
    {
        StopWebSocket();
        if (Account == null || string.IsNullOrEmpty(Account.Token) || IsBanned) return;

        _socketCancel = new CancellationTokenSource();
        var loopToken = _socketCancel.Token;
        _ = Task.Run(() => RunWebSocketLoopAsync(loopToken), loopToken);
    }

    private void StopWebSocket()
    {
        try {
            _socketCancel?.Cancel();
            _liveSocket?.Dispose();
        } catch (ObjectDisposedException) {
        } catch (Exception ex) {
            _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine("[MonkeMessaging] WS cleanup: " + ex.Message));
        } finally {
            _socketCancel = null;
            _liveSocket = null;
            WsConnected = false;
        }
    }

    private async Task RunWebSocketLoopAsync(CancellationToken loopToken)
    {
        int backoffMs = 2000;
        while (!loopToken.IsCancellationRequested && Account != null && !IsBanned)
        {
            ClientWebSocket? sock = null;
            CancellationTokenSource? pingCancel = null;

            try {
                sock = new ClientWebSocket();
                sock.Options.SetRequestHeader("Authorization", "Bearer " + Account.Token);
                Uri endpoint = BuildWsUri();

                await sock.ConnectAsync(endpoint, loopToken);
                _liveSocket = sock;
                WsConnected = true;
                backoffMs = 2000;

                _unityActions.Enqueue(SyncRoomState);
                _ = RefreshAllAsync();
                _unityActions.Enqueue(() => StateChanged?.Invoke());

                pingCancel = CancellationTokenSource.CreateLinkedTokenSource(loopToken);
                _ = Task.Run(() => PingLoopAsync(sock, pingCancel.Token), pingCancel.Token);

                var buf = new byte[4096];
                var sb = new StringBuilder();

                while (!loopToken.IsCancellationRequested && sock.State == WebSocketState.Open)
                {
                    var res = await sock.ReceiveAsync(new ArraySegment<byte>(buf), loopToken);
                    if (res.MessageType == WebSocketMessageType.Close) {
                        if (res.CloseStatus == (WebSocketCloseStatus)4001 || res.CloseStatus == (WebSocketCloseStatus)4003) {
                            _ = RefreshAllAsync();
                            return;
                        }
                        break;
                    }

                    if (res.MessageType == WebSocketMessageType.Text) {
                        sb.Append(Encoding.UTF8.GetString(buf, 0, res.Count));
                        if (res.EndOfMessage) {
                            string fullFrame = sb.ToString();
                            sb.Clear();
                            HandleWsPayload(fullFrame);
                        }
                    }
                }
            } catch (OperationCanceledException) {
                break;
            } catch (WebSocketException ex) {
                _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine("[MonkeMessaging] WS disconnected: " + ex.Message));
            } catch (Exception ex) {
                _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine("[MonkeMessaging] WS error: " + ex.Message));
            } finally {
                pingCancel?.Cancel();
                pingCancel?.Dispose();
                if (_liveSocket == sock) _liveSocket = null;
                WsConnected = false;
                sock?.Dispose();
                _unityActions.Enqueue(() => StateChanged?.Invoke());
            }

            if (loopToken.IsCancellationRequested || IsBanned) break;

            try { await Task.Delay(backoffMs, loopToken); }
            catch (OperationCanceledException) { break; }

            backoffMs = Math.Min(backoffMs * 2, 30000);
        }
    }

    private async Task PingLoopAsync(ClientWebSocket sock, CancellationToken pingToken)
    {
        while (!pingToken.IsCancellationRequested && sock.State == WebSocketState.Open)
        {
            try {
                await Task.Delay(25000, pingToken);
                if (sock.State == WebSocketState.Open) await SendWsTextAsync("{\"type\":\"ping\"}", sock, pingToken);
            } catch (OperationCanceledException) {
                break;
            } catch (WebSocketException) {
                break;
            }
        }
    }

    private async Task SendWsTextAsync(string frameText, ClientWebSocket? customSock = null, CancellationToken writeToken = default)
    {
        var activeSock = customSock ?? _liveSocket;
        if (activeSock == null || activeSock.State != WebSocketState.Open) return;

        byte[] utf8 = Encoding.UTF8.GetBytes(frameText);
        await _socketWriteLock.WaitAsync(writeToken);
        try {
            if (activeSock.State == WebSocketState.Open)
                await activeSock.SendAsync(new ArraySegment<byte>(utf8), WebSocketMessageType.Text, true, writeToken);
        } catch (WebSocketException ex) {
            _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine("[MonkeMessaging] WS send failed: " + ex.Message));
        } catch (ObjectDisposedException) {
        } finally {
            _socketWriteLock.Release();
        }
    }

    private void HandleWsPayload(string frameJson)
    {
        WsEvent? ev;
        try { ev = JsonConvert.DeserializeObject<WsEvent>(frameJson); }
        catch (JsonException ex) {
            _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine("[MonkeMessaging] Bad WS json: " + ex.Message));
            return;
        }

        if (ev == null || string.IsNullOrEmpty(ev.Type)) return;

        if (ev.Type == "message" && ev.Message != null)
        {
            var incoming = ev.Message;
            string peerId = (Account != null && incoming.SenderId == Account.UserId) ? incoming.RecipientId : incoming.SenderId;

            bool chatOpen = ActiveChatFriendId == peerId;
            _unityActions.Enqueue(() => {
                string? theirPub = Friends.FirstOrDefault(f => f.UserId == peerId)?.PublicKey;
                incoming.DisplayBody = DecryptWire(Account?.PrivateKey, theirPub, incoming.Body);
                AppendLocalMessage(peerId, incoming, markUnread: !chatOpen);
                StateChanged?.Invoke();
            });

            if (chatOpen) _ = SendJsonAsync("POST", "/api/messages/read", new { withUserId = peerId }, useAuth: true);
        }
        else if (ev.Type == "presence" && !string.IsNullOrEmpty(ev.UserId))
        {
            _unityActions.Enqueue(() => {
                var fr = Friends.FirstOrDefault(f => f.UserId == ev.UserId);
                if (fr != null) {
                    fr.Online = ev.Online;
                    fr.RoomCode = ev.RoomCode;
                    fr.IsPrivate = ev.IsPrivate;
                    StateChanged?.Invoke();
                }
            });
        }
        else if (ev.Type == "group_message" && ev.GroupMessage != null)
        {
            var incoming = ev.GroupMessage;
            string gid = incoming.GroupId;
            bool grpOpen = ActiveGroupId == gid;
            _unityActions.Enqueue(() => {
                string? gKey = GetCurrentGroupKey(gid, incoming.KeyVersion);
                incoming.DisplayBody = DecryptGroupWire(gKey, incoming.Body);
                bool markUnread = !grpOpen && (Account == null || incoming.SenderId != Account.UserId);
                AppendLocalGroupMessage(gid, incoming, markUnread);
                StateChanged?.Invoke();
            });
            if (grpOpen) _ = SendJsonAsync("POST", "/api/groups/read", new { groupId = gid }, useAuth: true);
        }
        else if (ev.Type == "friend_request" || ev.Type == "friend_update" || ev.Type == "group_update")
        {
            _ = RefreshAllAsync();
        }
    }

    private void AppendLocalMessage(string buddyId, ChatMessage msg, bool markUnread)
    {
        if (!MessagesByFriend.TryGetValue(buddyId, out var threadList)) {
            threadList = new List<ChatMessage>();
            MessagesByFriend[buddyId] = threadList;
        }

        if (threadList.All(m => m.Id != msg.Id)) threadList.Add(msg);

        var fr = Friends.FirstOrDefault(f => f.UserId == buddyId);
        if (fr != null) {
            fr.LastMessage = msg.Body;
            fr.LastMessageText = msg.DisplayBody;
            fr.LastMessageAt = msg.CreatedAt;
            if (markUnread) fr.UnreadCount++;
        }

        SortFriends();
    }

    private void AppendLocalGroupMessage(string groupId, GroupMessage msg, bool markUnread)
    {
        if (!MessagesByGroup.TryGetValue(groupId, out var threadList)) {
            threadList = new List<GroupMessage>();
            MessagesByGroup[groupId] = threadList;
        }
        if (threadList.All(m => m.Id != msg.Id)) threadList.Add(msg);

        var grp = Groups.FirstOrDefault(g => g.Id == groupId);
        if (grp != null) {
            grp.LastMessage = msg.Body;
            grp.LastMessageText = msg.DisplayBody;
            grp.LastMessageSenderName = msg.SenderUsername;
            grp.LastMessageKeyVersion = msg.KeyVersion;
            grp.LastMessageAt = msg.CreatedAt;
            if (markUnread) grp.UnreadCount++;
        }
        SortGroups();
    }

    private string? GetCurrentGroupKey(string groupId, int keyVersion)
    {
        if (GroupKeysById.TryGetValue(groupId, out var verMap) && verMap.TryGetValue(keyVersion, out string? found))
            return found;
        return null;
    }

    private static string DecryptGroupWire(string? groupKeyB64, string rawWire)
    {
        string plain = EncryptionStuff.DecryptGroupMessage(groupKeyB64, rawWire);
        return CleanOutgoingText(plain, keepLength: true);
    }

    private static string CleanGroupNameText(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return "";
        var sb = new StringBuilder(rawName.Length);
        bool prevSpace = false;
        foreach (char c in rawName) {
            if (char.IsLetterOrDigit(c)) {
                sb.Append(char.ToUpperInvariant(c));
                prevSpace = false;
            } else if (c == ' ' && !prevSpace && sb.Length > 0) {
                sb.Append(' ');
                prevSpace = true;
            }
        }
        string s = sb.ToString().Trim();
        return s.Length > 16 ? s.Substring(0, 16) : s;
    }

    private void SortGroups()
    {
        Groups.Sort((a, b) => {
            int cmp = b.UnreadCount.CompareTo(a.UnreadCount);
            if (cmp != 0) return cmp;
            cmp = b.LastMessageAt.CompareTo(a.LastMessageAt);
            if (cmp != 0) return cmp;
            return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static string DecryptWire(string? myPriv, string? theirPub, string rawWire) {
        string plain = EncryptionStuff.DecryptMessage(myPriv, theirPub, rawWire);
        return CleanOutgoingText(plain, keepLength: true);
    }

    private static string CleanOutgoingText(string dirtyText, bool keepLength = false)
    {
        if (string.IsNullOrEmpty(dirtyText)) return "";

        var sb = new StringBuilder(dirtyText.Length);
        bool prevSpace = false;
        foreach (char c in dirtyText)
        {
            if (c < ' ' || c > '~' || c == '<' || c == '>') continue;

            if (char.IsWhiteSpace(c)) {
                if (!prevSpace && sb.Length > 0) {
                    sb.Append(' ');
                    prevSpace = true;
                }
            } else {
                sb.Append(char.ToUpperInvariant(c));
                prevSpace = false;
            }
        }

        string s = sb.ToString().Trim();
        if (keepLength || s.Length <= 160) return s;
        return s.Substring(0, 160);
    }

    private void SortFriends()
    {
        Friends.Sort((a, b) => {
            int cmp = b.UnreadCount.CompareTo(a.UnreadCount);
            if (cmp != 0) return cmp;
            cmp = b.LastMessageAt.CompareTo(a.LastMessageAt);
            if (cmp != 0) return cmp;
            cmp = b.Online.CompareTo(a.Online);
            if (cmp != 0) return cmp;
            return string.Compare(a.Username, b.Username, StringComparison.OrdinalIgnoreCase);
        });
    }

    private async Task<(HttpStatusCode status, string? body, string? error)> SendJsonAsync(string httpVerb, string routePath, object? reqBody, bool useAuth)
    {
        try {
            using var req = new HttpRequestMessage(new HttpMethod(httpVerb), _workerBaseUrl + routePath);
            if (useAuth && Account != null && !string.IsNullOrEmpty(Account.Token))
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Account.Token);

            if (reqBody != null) {
                string json = JsonConvert.SerializeObject(reqBody);
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            using var resp = await _httpClient.SendAsync(req);
            string raw = await resp.Content.ReadAsStringAsync();

            if (!resp.IsSuccessStatusCode) {
                ApiError? apiErr = null;
                try { apiErr = JsonConvert.DeserializeObject<ApiError>(raw); } catch (JsonException) { }

                if (resp.StatusCode == HttpStatusCode.Forbidden && apiErr?.Banned == true) {
                    IsBanned = true;
                    BanReason = apiErr.Reason;
                    StopWebSocket();
                    _unityActions.Enqueue(() => StateChanged?.Invoke());
                }
                return (resp.StatusCode, null, apiErr?.Error?.ToUpperInvariant());
            }

            return (resp.StatusCode, raw, null);
        } catch (HttpRequestException ex) {
            IsOffline = true;
            StatusText = "CANNOT REACH SERVER";
            _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine($"[MonkeMessaging] {httpVerb} {routePath}: {ex.Message}"));
            return (HttpStatusCode.ServiceUnavailable, null, "CANNOT REACH SERVER");
        } catch (TaskCanceledException) {
            IsOffline = true;
            StatusText = "REQUEST TIMED OUT";
            return (HttpStatusCode.RequestTimeout, null, "REQUEST TIMED OUT");
        } catch (Exception ex) {
            IsOffline = true;
            StatusText = "CANNOT REACH SERVER";
            _unityActions.Enqueue(() => Plugin.Instance?.Log.WriteLine($"[MonkeMessaging] {httpVerb} {routePath} error: {ex.Message}"));
            return (HttpStatusCode.ServiceUnavailable, null, "CANNOT REACH SERVER");
        }
    }

    private Uri BuildWsUri()
    {
        string wsRoot;
        if (_workerBaseUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            wsRoot = "wss://" + _workerBaseUrl.Substring("https://".Length);
        else if (_workerBaseUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            wsRoot = "ws://" + _workerBaseUrl.Substring("http://".Length);
        else
            wsRoot = "wss://" + _workerBaseUrl;

        return new Uri(wsRoot + "/ws");
    }

    public void Dispose() {
        UnhookRoomEvents();
        StopWebSocket();
        _httpClient.Dispose();
        _socketWriteLock.Dispose();
        _keySyncLock.Dispose();
    }
}
