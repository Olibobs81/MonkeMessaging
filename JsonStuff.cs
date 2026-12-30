using System.Collections.Generic;
using Newtonsoft.Json;

namespace MonkeMessaging;

public class SavedAccount
{
    [JsonProperty("playerId")] public string PlayerId { get; set; } = "";
    [JsonProperty("userId")] public string UserId { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
    [JsonProperty("token")] public string Token { get; set; } = string.Empty;
    [JsonProperty("recoveryCode")] public string RecoveryCode { get; set; } = "";
    [JsonProperty("privacy")] public string Privacy { get; set; } = "friends";
    [JsonProperty("blinkEnabled")] public bool BlinkEnabled { get; set; } = true;
    [JsonProperty("filterEnabled")] public bool FilterEnabled { get; set; } = true;
    [JsonProperty("xmasMode")] public bool XmasMode { get; set; } = true;

    [JsonProperty("publicKey")]
    public string PublicKey { get; set; } = "";
    [JsonProperty("privateKey")]
    public string PrivateKey { get; set; } = "";
}


public class FriendInfo
{
    [JsonProperty("userId")] public string UserId { get; set; } = string.Empty;
    [JsonProperty("username")] public string Username { get; set; } = "";
    [JsonProperty("publicKey")] public string? PublicKey { get; set; }
    [JsonProperty("online")] public bool Online { get; set; }
    [JsonProperty("roomCode")] public string? RoomCode { get; set; }
    [JsonProperty("isPrivate")] public bool IsPrivate { get; set; }
    [JsonProperty("unreadCount")] public int UnreadCount { get; set; }
    [JsonProperty("lastMessage")] public string? LastMessage { get; set; }
    [JsonProperty("lastMessageAt")] public long LastMessageAt { get; set; }
    [JsonIgnore] public string? LastMessageText { get; set; }
}

public class FriendRequestInfo
{
    [JsonProperty("userId")] public string UserId { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
    [JsonProperty("incoming")] public bool Incoming { get; set; }
}

public class BlockedUserInfo
{
    [JsonProperty("userId")] public string UserId { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
}


public class ChatMessage
{
    [JsonProperty("id")] public long Id { get; set; }
    [JsonProperty("senderId")] public string SenderId { get; set; } = "";
    [JsonProperty("recipientId")] public string RecipientId { get; set; } = "";
    [JsonProperty("body")] public string Body { get; set; } = "";
    [JsonProperty("createdAt")] public long CreatedAt { get; set; }

    [JsonIgnore]
    public string DisplayBody { get; set; } = string.Empty;
}

internal class ApiError
{
    [JsonProperty("error")] public string? Error { get; set; }
    [JsonProperty("banned")] public bool Banned { get; set; }
    [JsonProperty("reason")] public string? Reason { get; set; }
}

internal class AccountStatusResponse {
    [JsonProperty("exists")] public bool Exists { get; set; }
}

internal class RegisterResponse
{
    [JsonProperty("userId")] public string UserId { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
    [JsonProperty("token")] public string Token { get; set; } = "";
    [JsonProperty("recoveryCode")] public string? RecoveryCode { get; set; }
    [JsonProperty("privacy")] public string Privacy { get; set; } = "friends";
    [JsonProperty("publicKey")] public string? PublicKey { get; set; }
}

internal class RecoverResponse
{
    [JsonProperty("userId")] public string UserId { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
    [JsonProperty("token")] public string Token { get; set; } = "";
    [JsonProperty("privacy")] public string Privacy { get; set; } = "friends";
    [JsonProperty("publicKey")] public string? PublicKey { get; set; }
    [JsonProperty("encryptedPrivateKey")] public string? EncryptedPrivateKey { get; set; }
}

internal class RegenerateRecoveryResponse
{
    [JsonProperty("ok")] public bool Ok { get; set; }
    [JsonProperty("recoveryCode")] public string? RecoveryCode { get; set; }
}


internal class MeResponse
{
    [JsonProperty("userId")] public string UserId { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
    [JsonProperty("privacy")] public string Privacy { get; set; } = "friends";
    [JsonProperty("publicKey")] public string? PublicKey { get; set; }
    [JsonProperty("mutedUntil")] public long MutedUntil { get; set; }
    [JsonProperty("muteReason")] public string? MuteReason { get; set; }
    [JsonProperty("friends")] public List<FriendInfo> Friends { get; set; } = new();
    [JsonProperty("requests")] public List<FriendRequestInfo> Requests { get; set; } = new();
    [JsonProperty("blocked")] public List<BlockedUserInfo> Blocked { get; set; } = new();
    [JsonProperty("groups")] public List<GroupInfo> Groups { get; set; } = new();
}

public class GroupMemberInfo
{
    [JsonProperty("userId")] public string UserId { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
    [JsonProperty("publicKey")] public string? PublicKey { get; set; }
    [JsonProperty("joinedAt")] public long JoinedAt { get; set; }
}

public class GroupKeyInfo
{
    [JsonProperty("keyVersion")] public int KeyVersion { get; set; }
    [JsonProperty("senderId")] public string SenderId { get; set; } = "";
    [JsonProperty("encryptedKey")] public string EncryptedKey { get; set; } = "";
}

public class GroupInfo
{
    [JsonProperty("id")] public string Id { get; set; } = "";
    [JsonProperty("name")] public string Name { get; set; } = "";
    [JsonProperty("ownerId")] public string OwnerId { get; set; } = "";
    [JsonProperty("currentKeyVersion")] public int CurrentKeyVersion { get; set; }
    [JsonProperty("createdAt")] public long CreatedAt { get; set; }
    [JsonProperty("updatedAt")] public long UpdatedAt { get; set; }
    [JsonProperty("unreadCount")] public int UnreadCount { get; set; }
    [JsonProperty("lastMessage")] public string? LastMessage { get; set; }
    [JsonProperty("lastMessageKeyVersion")] public int LastMessageKeyVersion { get; set; }
    [JsonProperty("lastMessageSenderId")] public string? LastMessageSenderId { get; set; }
    [JsonProperty("lastMessageSenderName")] public string? LastMessageSenderName { get; set; }
    [JsonProperty("lastMessageAt")] public long LastMessageAt { get; set; }
    [JsonProperty("members")] public List<GroupMemberInfo> Members { get; set; } = new();
    [JsonProperty("myKeys")] public List<GroupKeyInfo> MyKeys { get; set; } = new();
    [JsonIgnore] public string? LastMessageText { get; set; }
}

public class GroupMessage
{
    [JsonProperty("id")] public long Id { get; set; }
    [JsonProperty("groupId")] public string GroupId { get; set; } = "";
    [JsonProperty("senderId")] public string SenderId { get; set; } = "";
    [JsonProperty("senderUsername")] public string SenderUsername { get; set; } = "";
    [JsonProperty("keyVersion")] public int KeyVersion { get; set; }
    [JsonProperty("body")] public string Body { get; set; } = "";
    [JsonProperty("createdAt")] public long CreatedAt { get; set; }
    [JsonIgnore] public string DisplayBody { get; set; } = "";
}

internal class GroupMessagesResponse
{
    [JsonProperty("messages")] public List<GroupMessage> Messages { get; set; } = new();
}

internal class SendGroupMessageResponse
{
    [JsonProperty("message")] public GroupMessage? Message { get; set; }
}

internal class CreateGroupResponse
{
    [JsonProperty("ok")] public bool Ok { get; set; }
    [JsonProperty("groupId")] public string GroupId { get; set; } = "";
    [JsonProperty("name")] public string Name { get; set; } = "";
}

internal class MessagesResponse {
    [JsonProperty("messages")] public List<ChatMessage> Messages { get; set; } = new();
}
internal class SendMessageResponse {
    [JsonProperty("message")] public ChatMessage? Message { get; set; }
}

internal class FriendRequestResponse
{
    [JsonProperty("status")] public string Status { get; set; } = "";
    [JsonProperty("username")] public string Username { get; set; } = "";
}

internal class WsEvent
{
    [JsonProperty("type")] public string Type { get; set; } = string.Empty;
    [JsonProperty("userId")] public string? UserId { get; set; }
    [JsonProperty("username")] public string? Username { get; set; }
    [JsonProperty("online")] public bool Online { get; set; }
    [JsonProperty("roomCode")] public string? RoomCode { get; set; }
    [JsonProperty("isPrivate")] public bool IsPrivate { get; set; }
    [JsonProperty("message")] public ChatMessage? Message { get; set; }
    [JsonProperty("groupId")] public string? GroupId { get; set; }
    [JsonProperty("groupMessage")] public GroupMessage? GroupMessage { get; set; }
}
