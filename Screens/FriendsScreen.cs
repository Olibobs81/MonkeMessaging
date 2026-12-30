using System;
using System.Linq;
using System.Text;
using GorillaNetworking;

namespace MonkeMessaging.Screens;

internal static class FriendsScreen
{
    public static void Handle(MenuStuff ui, GorillaComputer pc, GorillaKeyboardBindings k)
    {
        if (ui.CurScreen == ScreenPage.Inbox) { HandleInbox(ui, pc, k); return; }
        if (ui.CurScreen == ScreenPage.Friends) { HandleFriends(ui, pc, k); return; }
        if (ui.CurScreen == ScreenPage.FriendMenu) { HandleManage(ui, k); return; }
        HandleAddOrReq(ui, k);
    }

    private static void HandleInbox(MenuStuff ui, GorillaComputer pc, GorillaKeyboardBindings k)
    {
        var buddyList = ui.Client.Friends;
        int totalRows = 1 + buddyList.Count;

        if (k == GorillaKeyboardBindings.up) ui.MoveCursor(-1, totalRows);
        else if (k == GorillaKeyboardBindings.down) ui.MoveCursor(1, totalRows);
        else if (k == GorillaKeyboardBindings.enter) {
            ui.ClampCursor(totalRows);
            if (ui.Cursor == 0) {
                ui.GoTo(ScreenPage.Groups);
            } else {
                OpenChat(ui, buddyList[ui.Cursor - 1], ScreenPage.Inbox);
            }
        }
        else if (k == GorillaKeyboardBindings.option1) ui.GoTo(ScreenPage.Friends);
        else if (k == GorillaKeyboardBindings.option2) ui.GoTo(ScreenPage.AddOrRequests);
        else if (k == GorillaKeyboardBindings.option3) ui.GoTo(ScreenPage.Settings);
        else if (k == GorillaKeyboardBindings.delete) ui.Close(pc);
    }

    private static void HandleFriends(MenuStuff ui, GorillaComputer pc, GorillaKeyboardBindings k)
    {
        var buddyList = ui.Client.Friends;

        if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, buddyList.Count); return; }
        if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, buddyList.Count); return; }

        if (k == GorillaKeyboardBindings.enter && buddyList.Count > 0) {
            ui.ClampCursor(buddyList.Count);
            OpenChat(ui, buddyList[ui.Cursor], ScreenPage.Friends);
            return;
        }

        if (k == GorillaKeyboardBindings.option1 && buddyList.Count > 0)
        {
            ui.ClampCursor(buddyList.Count);
            var picked = buddyList[ui.Cursor];
            if (!string.IsNullOrEmpty(picked.RoomCode) && ui.Client.JoinRoom(picked.RoomCode!))
                ui.SetNotice("JOINING ROOM " + picked.RoomCode + "...", false);
            else
                ui.SetNotice("NO JOINABLE ROOM CODE", true);
            return;
        }

        if (k == GorillaKeyboardBindings.option2) {
            if (buddyList.Count > 0) {
                ui.ClampCursor(buddyList.Count);
                ui.SelectedFriendId = buddyList[ui.Cursor].UserId;
                ui.MenuCursor = 0;
                ui.CurScreen = ScreenPage.FriendMenu;
                ui.Notice = null;
            } else {
                ui.GoTo(ScreenPage.AddOrRequests);
            }
            return;
        }

        if (k == GorillaKeyboardBindings.option3) ui.GoTo(ScreenPage.Inbox);
        else if (k == GorillaKeyboardBindings.delete) ui.Close(pc);
    }


    private static void HandleManage(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var picked = ui.Client.Friends.FirstOrDefault(f => f.UserId == ui.SelectedFriendId);
        if (picked == null) { ui.GoTo(ScreenPage.Friends); return; }

        const int menuOptionTotal = 4;

        if (k == GorillaKeyboardBindings.up) { ui.MenuCursor = (ui.MenuCursor - 1 + menuOptionTotal) % menuOptionTotal; return; }
        if (k == GorillaKeyboardBindings.down) { ui.MenuCursor = (ui.MenuCursor + 1) % menuOptionTotal; return; }

        if (k == GorillaKeyboardBindings.option3 || k == GorillaKeyboardBindings.delete) {
            ui.CurScreen = ScreenPage.Friends;
            ui.Notice = null;
            return;
        }

        if (k != GorillaKeyboardBindings.enter) return;

        if (ui.MenuCursor == 0) {
            ui.SelectedFriendId = picked.UserId;
            ui.ReportBackScreen = ScreenPage.FriendMenu;
            ui.GoTo(ScreenPage.ReportPlayer);
            return;
        }

        if (ui.MenuCursor == 1) {
            string uid = picked.UserId;
            string uname = picked.Username;
            ui.RunBusy("WORKING...", "FAILED TO REMOVE", async () => {
                var (ok, err) = await ui.Client.RemoveFriendAsync(uid);
                ui.CurScreen = ScreenPage.Friends;
                ui.SetNotice(ok ? $"REMOVED {uname}" : (err ?? "FAILED TO REMOVE"), !ok);
                ui.ClampCursor(ui.Client.Friends.Count);
            });
            return;
        }

        if (ui.MenuCursor == 2) {
            string uid = picked.UserId;
            string uname = picked.Username;
            ui.RunBusy("WORKING...", "FAILED TO BLOCK", async () => {
                var (ok, err) = await ui.Client.SetBlockedAsync(uid, true);
                ui.CurScreen = ScreenPage.Friends;
                ui.SetNotice(ok ? $"BLOCKED {uname}" : (err ?? "FAILED TO BLOCK"), !ok);
                ui.ClampCursor(ui.Client.Friends.Count);
            });
            return;
        }

        ui.CurScreen = ScreenPage.Friends;
        ui.Notice = null;
    }

    private static void HandleAddOrReq(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var incomingReqs = ui.Client.Requests.Where(req => req.Incoming).ToList();

        if (ui.Draft.Length == 0 && incomingReqs.Count > 0)
        {
            if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, incomingReqs.Count); return; }
            if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, incomingReqs.Count); return; }
            if (k == GorillaKeyboardBindings.enter || k == GorillaKeyboardBindings.option1) {
                ui.ClampCursor(incomingReqs.Count);
                var req = incomingReqs[ui.Cursor];
                bool acceptReq = k == GorillaKeyboardBindings.enter;

                ui.RunBusy("WORKING...", "REQUEST FAILED", async () => {
                    var (ok, err) = await ui.Client.RespondFriendRequestAsync(req.UserId, acceptReq);
                    ui.CurScreen = ScreenPage.AddOrRequests;
                    if (ok) ui.SetNotice((acceptReq ? "ADDED " : "DECLINED ") + req.Username, false);
                    else ui.SetNotice(err ?? "REQUEST FAILED", true);
                    ui.ClampCursor(ui.Client.Requests.Count(r => r.Incoming));
                });
                return;
            }
        }

        if (k == GorillaKeyboardBindings.option3) { ui.GoTo(ScreenPage.Inbox); return; }

        if (k == GorillaKeyboardBindings.delete) {
            if (ui.Draft.Length > 0) ui.Draft = ui.Draft.Substring(0, ui.Draft.Length - 1);
            else ui.GoTo(ScreenPage.Inbox);
            return;
        }

        if (k == GorillaKeyboardBindings.enter && ui.Draft.Length > 0) {
            string targetHandle = ui.Draft;
            ui.RunBusy("SENDING REQUEST...", "COULD NOT SEND REQUEST", async () => {
                var (ok, msg) = await ui.Client.SendFriendRequestAsync(targetHandle);
                if (ok) ui.Draft = "";
                ui.SetNotice(msg ?? (ok ? "REQUEST SENT" : "COULD NOT SEND REQUEST"), !ok);
            });
            return;
        }

        if (k.TryGetTypedText(out string ch) && ui.Draft.Length < 12) {
            ui.Draft += ch.ToUpperInvariant();
            ui.Notice = null;
        }
    }

    private static void OpenChat(MenuStuff ui, FriendInfo fr, ScreenPage backTo) {
        ui.ChatBackScreen = backTo;
        ui.Client.ActiveChatFriendId = fr.UserId;
        ui.CurScreen = ScreenPage.Chat;
        ui.Draft = string.Empty;
        ui.ChatScroll = 0;
        ui.Notice = null;
        _ = ui.Client.LoadMessagesAsync(fr.UserId);
    }

    public static void Render(MenuStuff ui, StringBuilder sb)
    {
        if (ui.CurScreen == ScreenPage.Inbox) RenderInbox(ui, sb);
        else if (ui.CurScreen == ScreenPage.Friends) RenderFriends(ui, sb);
        else if (ui.CurScreen == ScreenPage.FriendMenu) RenderManage(ui, sb);
        else if (ui.CurScreen == ScreenPage.AddOrRequests) RenderAddOrReq(ui, sb);
    }

    private static void RenderInbox(MenuStuff ui, StringBuilder sb)
    {
        string ownName = ui.Client.Account?.Username ?? "";
        string rightTop = !ui.Client.WsConnected ? "RECONNECTING" : (ui.Xmas ? MenuStuff.XmasCountdown() : ownName);
        ui.DrawHeader(sb, "MONKEMSG = INBOX", rightTop);

        var buddyList = ui.Client.Friends;
        int totalRows = 1 + buddyList.Count;
        ui.ClampCursor(totalRows);

        int grpCount = ui.Client.Groups.Count;
        int grpUnread = ui.Client.Groups.Sum(g => g.UnreadCount);

        for (int i = 0; i < MenuStuff.MaxListRows; i++)
        {
            int listIdx = ui.Scroll + i;
            if (listIdx >= totalRows) { ui.AppendSnowLine(sb, i + 1); continue; }

            if (listIdx == 0) {
                string preG = ui.Cursor == 0 ? "> " : "  ";
                string grpBadge = grpUnread > 0 ? $"[{grpUnread}] " : "";
                string grpHint = grpCount > 0 ? $"{grpCount} GROUP{(grpCount == 1 ? "" : "S")}" : "CREATE/VIEW";
                string grpLine = preG + "GROUPS".PadRight(12) + " " + grpBadge + grpHint;
                if (grpUnread > 0) sb.AppendLine($"<color={ui.UnreadHex}>{grpLine}</color>");
                else if (ui.Cursor == 0) sb.AppendLine($"<color={ui.SelectHex}>{grpLine}</color>");
                else sb.AppendLine(grpLine);
                continue;
            }

            var fr = buddyList[listIdx - 1];
            string pre = listIdx == ui.Cursor ? "> " : "  ";
            string badge = fr.UnreadCount > 0 ? $"[{fr.UnreadCount}] " : "";
            string nameCol = MenuStuff.CleanText(fr.Username).PadRight(12);
            int msgBudget = Math.Max(4, MenuStuff.MaxCols - 2 - nameCol.Length - 1 - badge.Length);
            string previewTxt;
            if (fr.LastMessageText != null) previewTxt = ui.Client.FilterText(MenuStuff.CleanText(fr.LastMessageText));
            else previewTxt = fr.Online ? "ONLINE" : "OFFLINE";

            string line = pre + nameCol + " " + badge + MenuStuff.Truncate(previewTxt, msgBudget);
            if (fr.UnreadCount > 0) sb.AppendLine($"<color={ui.UnreadHex}>{line}</color>");
            else if (listIdx == ui.Cursor) sb.AppendLine($"<color={ui.SelectHex}>{line}</color>");
            else sb.AppendLine(line);
        }

        if (buddyList.Count == 0 && grpCount == 0 && string.IsNullOrEmpty(ui.Notice)) {
            ui.SetNotice(ui.Xmas ? "PRESS OPT 2 TO ADD TO NICE LIST!" : "PRESS OPT 2 TO ADD FRIENDS!", false);
        }

        ui.DrawNotice(sb);
        string reqTag = ui.Client.IncomingRequests > 0 ? $"ADD/REQ[{ui.Client.IncomingRequests}]" : "ADD/REQ";
        string friendsLabel = ui.Xmas ? "NICE LIST" : "FRIENDS";
        ui.DrawFooter(sb, $"ENTER: CHAT  OPT 1: {friendsLabel}  DEL: EXIT\nOPT 2: {reqTag}  OPT 3: SETTINGS");
    }

    private static void RenderFriends(MenuStuff ui, StringBuilder sb)
    {
        var buddyList = ui.Client.Friends;
        ui.ClampCursor(buddyList.Count);
        ui.DrawHeader(sb, ui.Xmas ? "MONKEMSG = NICE LIST" : "MONKEMSG = FRIENDS", buddyList.Count > 0 ? $"{ui.Cursor + 1}/{buddyList.Count}" : "0");

        if (buddyList.Count == 0) {
            ui.AppendSnowLine(sb, 10);
            sb.AppendLine(ui.Xmas ? "YOUR NICE LIST IS EMPTY." : "YOUR FRIENDS LIST IS EMPTY.");
            sb.AppendLine("PRESS OPTION 2 TO ADD SOMEONE.");
            for (int p = 0; p < 4; p++) ui.AppendSnowLine(sb, p + 11);
        } else {
            for (int i = 0; i < MenuStuff.MaxListRows; i++) {
                int listIdx = ui.Scroll + i;
                if (listIdx >= buddyList.Count) { ui.AppendSnowLine(sb, i + 10); continue; }

                var fr = buddyList[listIdx];
                string pre = listIdx == ui.Cursor ? "> " : "  ";
                string unread = fr.UnreadCount > 0 ? $" [{fr.UnreadCount}]" : "";
                string statusLabel = MenuStuff.FriendStatus(fr);

                string statusColor = ui.SelectHex;
                if (!fr.Online) statusColor = "#AAAAAA";
                else if (!string.IsNullOrEmpty(fr.RoomCode)) statusColor = ui.UnreadHex;

                string leftCol = MenuStuff.Truncate(pre + MenuStuff.CleanText(fr.Username) + unread, 22).PadRight(22);
                string leftText = listIdx == ui.Cursor ? $"<color={ui.SelectHex}>{leftCol}</color>" : leftCol;
                sb.AppendLine(leftText + $"<color={statusColor}>{statusLabel}</color>");
            }
        }

        ui.DrawNotice(sb);
        string opt1 = (buddyList.Count > 0 && !string.IsNullOrEmpty(buddyList[ui.Cursor].RoomCode)) ? "JOIN ROOM" : "NO ROOM";
        string opt2 = buddyList.Count > 0 ? "MANAGE" : "ADD";
        ui.DrawFooter(sb, $"ENTER: CHAT  OPT 1: {opt1}\nOPT 2: {opt2}  OPT 3: INBOX  DEL: EXIT");
    }

    private static void RenderManage(MenuStuff ui, StringBuilder sb)
    {
        var picked = ui.Client.Friends.FirstOrDefault(f => f.UserId == ui.SelectedFriendId);
        ui.DrawHeader(sb, "MONKEMSG = MANAGE", picked?.Username ?? "");
        sb.AppendLine();
        sb.AppendLine((ui.Xmas ? "NICE LIST: " : "FRIEND: ") + $"<color={ui.SelectHex}>{MenuStuff.CleanText(picked?.Username)}</color>");
        sb.AppendLine();

        string[] menuLabels = ui.Xmas
            ? new[] { "REPORT USER", "REMOVE FROM NICE LIST", "PUT ON NAUGHTY LIST", "CANCEL" }
            : new[] { "REPORT USER", "REMOVE FRIEND", "BLOCK USER", "CANCEL" };
        for (int i = 0; i < menuLabels.Length; i++) {
            string line = (i == ui.MenuCursor ? "> " : "  ") + menuLabels[i];
            sb.AppendLine(i == ui.MenuCursor ? $"<color={ui.SelectHex}>{line}</color>" : line);
        }

        ui.DrawNotice(sb);
        ui.DrawFooter(sb, "UP/DOWN: MOVE  ENTER: SELECT\nOPT 3 / DEL: BACK");
    }

    private static void RenderAddOrReq(MenuStuff ui, StringBuilder sb)
    {
        var incomingReqs = ui.Client.Requests.Where(r => r.Incoming).ToList();
        var sentReqs = ui.Client.Requests.Where(r => !r.Incoming).ToList();

        ui.DrawHeader(sb, "MONKEMSG = ADD / REQ", incomingReqs.Count > 0 ? $"REQ:{incomingReqs.Count}" : "");
        sb.AppendLine($"ADD USERNAME: > <color={ui.UnreadHex}>{ui.Draft}_</color>");

        if (incomingReqs.Count > 0) {
            ui.ClampCursor(incomingReqs.Count);
            sb.AppendLine($"<color={ui.SelectHex}>INCOMING REQUESTS:</color>");
            int shownCount = Math.Min(4, incomingReqs.Count);
            int firstIdx = ui.Cursor >= shownCount ? ui.Cursor - shownCount + 1 : 0;
            for (int i = 0; i < shownCount; i++) {
                int idx = firstIdx + i;
                string pre = (ui.Draft.Length == 0 && idx == ui.Cursor) ? "> " : "  ";
                sb.AppendLine(pre + MenuStuff.CleanText(incomingReqs[idx].Username));
            }
            for (int p = 0; p < 5 - shownCount; p++) ui.AppendSnowLine(sb, p + 25);
        } else if (sentReqs.Count > 0) {
            sb.AppendLine("<color=#AAAAAA>SENT REQUESTS:</color>");
            int shownCount = Math.Min(4, sentReqs.Count);
            for (int i = 0; i < shownCount; i++) sb.AppendLine("  " + MenuStuff.CleanText(sentReqs[i].Username) + " (PENDING)");
            for (int p = 0; p < 5 - shownCount; p++) ui.AppendSnowLine(sb, p + 25);
        } else {
            ui.AppendSnowLine(sb, 24);
            sb.AppendLine("NO PENDING REQUESTS.");
            for (int p = 0; p < 4; p++) ui.AppendSnowLine(sb, p + 25);
        }

        ui.DrawNotice(sb);
        if (ui.Draft.Length == 0 && incomingReqs.Count > 0)
            ui.DrawFooter(sb, "ENTER: ACCEPT  OPT 1: DECLINE\nTYPE NAME TO ADD  OPT 3: BACK");
        else
            ui.DrawFooter(sb, "ENTER: SEND REQUEST  DELETE: BACKSPACE\nOPTION 3: BACK TO INBOX");
    }
}
