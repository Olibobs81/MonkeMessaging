using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GorillaNetworking;

namespace MonkeMessaging.Screens;

internal static class GroupsScreen
{
    private const int ChatRowsShown = 8;

    public static void Handle(MenuStuff ui, GorillaComputer pc, GorillaKeyboardBindings k)
    {
        if (ui.CurScreen == ScreenPage.Groups) HandleList(ui, pc, k);
        else if (ui.CurScreen == ScreenPage.GroupChat) HandleChat(ui, k);
        else if (ui.CurScreen == ScreenPage.CreateGroup) HandleCreate(ui, k);
        else if (ui.CurScreen == ScreenPage.GroupManage) HandleManage(ui, k);
        else if (ui.CurScreen == ScreenPage.GroupMembers) HandleMembers(ui, k);
        else if (ui.CurScreen == ScreenPage.GroupRename) HandleRename(ui, k);
    }

    private static void HandleList(MenuStuff ui, GorillaComputer pc, GorillaKeyboardBindings k)
    {
        var grpList = ui.Client.Groups;
        if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, grpList.Count); return; }
        if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, grpList.Count); return; }

        if (k == GorillaKeyboardBindings.enter) {
            if (grpList.Count > 0) {
                ui.ClampCursor(grpList.Count);
                OpenGroupChat(ui, grpList[ui.Cursor]);
            } else {
                StartCreateFlow(ui);
            }
            return;
        }

        if (k == GorillaKeyboardBindings.option1) {
            StartCreateFlow(ui);
            return;
        }

        if (k == GorillaKeyboardBindings.option2 && grpList.Count > 0) {
            ui.ClampCursor(grpList.Count);
            ui.SelectedGroupId = grpList[ui.Cursor].Id;
            ui.MenuCursor = 0;
            ui.CurScreen = ScreenPage.GroupManage;
            ui.Notice = null;
            return;
        }

        if (k == GorillaKeyboardBindings.option3) ui.GoTo(ScreenPage.Inbox);
        else if (k == GorillaKeyboardBindings.delete) ui.Close(pc);
    }

    private static void StartCreateFlow(MenuStuff ui)
    {
        ui.GroupCreateStep = 0;
        ui.GroupDraftName = "";
        ui.GroupPickedIds.Clear();
        ui.GoTo(ScreenPage.CreateGroup);
    }

    private static void OpenGroupChat(MenuStuff ui, GroupInfo grp)
    {
        ui.Client.ActiveChatFriendId = null;
        ui.Client.ActiveGroupId = grp.Id;
        ui.SelectedGroupId = grp.Id;
        ui.CurScreen = ScreenPage.GroupChat;
        ui.Draft = "";
        ui.ChatScroll = 0;
        ui.Notice = null;
        _ = ui.Client.LoadGroupMessagesAsync(grp.Id);
    }

    private static void HandleChat(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var grp = ui.Client.Groups.FirstOrDefault(g => g.Id == ui.Client.ActiveGroupId);
        if (grp == null) {
            ui.Client.ActiveGroupId = null;
            ui.GoTo(ScreenPage.Groups);
            return;
        }

        if (k == GorillaKeyboardBindings.option3) {
            ui.Client.ActiveGroupId = null;
            ui.GoTo(ScreenPage.Groups);
            return;
        }

        if (k == GorillaKeyboardBindings.option2 && ui.Draft.Length == 0) {
            ui.SelectedGroupId = grp.Id;
            ui.Client.ActiveGroupId = null;
            ui.MenuCursor = 0;
            ui.CurScreen = ScreenPage.GroupManage;
            ui.Notice = null;
            return;
        }

        if (k == GorillaKeyboardBindings.up) { ui.ChatScroll++; return; }
        if (k == GorillaKeyboardBindings.down) { if (ui.ChatScroll > 0) ui.ChatScroll--; return; }

        if (k == GorillaKeyboardBindings.delete) {
            if (ui.Draft.Length > 0) ui.Draft = ui.Draft.Substring(0, ui.Draft.Length - 1);
            else {
                ui.Client.ActiveGroupId = null;
                ui.GoTo(ScreenPage.Groups);
            }
            return;
        }

        if (k == GorillaKeyboardBindings.option1) {
            if (ui.Draft.Length > 0 && ui.Draft.Length < 160 && !ui.Draft.EndsWith(" ")) ui.Draft += " ";
            return;
        }

        if (k == GorillaKeyboardBindings.enter) {
            string draftTxt = ui.Draft.Trim();
            if (draftTxt.Length == 0) return;
            DispatchGroupDraft(ui, grp.Id, draftTxt);
            return;
        }

        if (k.TryGetTypedText(out string ch) && ui.Draft.Length < 160) {
            ui.Draft += ch.ToUpperInvariant();
            ui.Notice = null;
        }
    }

    private static async void DispatchGroupDraft(MenuStuff ui, string groupId, string outgoingText)
    {
        ui.Draft = "";
        ui.ChatScroll = 0;
        ui.RefreshComputer();

        try {
            var (ok, err) = await ui.Client.SendGroupMessageAsync(groupId, outgoingText);
            if (!ok) {
                ui.SetNotice(err ?? "FAILED TO SEND", true);
                ui.RefreshComputer();
            }
        } catch (Exception ex) {
            Plugin.Instance?.Log.WriteException(ex);
            ui.SetNotice("FAILED TO SEND", true);
            ui.RefreshComputer();
        }
    }

    private static void HandleCreate(MenuStuff ui, GorillaKeyboardBindings k)
    {
        if (ui.GroupCreateStep == 0)
        {
            if (k == GorillaKeyboardBindings.option3) { ui.GoTo(ScreenPage.Groups); return; }
            if (k == GorillaKeyboardBindings.delete) {
                if (ui.GroupDraftName.Length > 0) ui.GroupDraftName = ui.GroupDraftName.Substring(0, ui.GroupDraftName.Length - 1);
                else ui.GoTo(ScreenPage.Groups);
                return;
            }
            if (k == GorillaKeyboardBindings.option1) {
                if (ui.GroupDraftName.Length > 0 && ui.GroupDraftName.Length < 16 && !ui.GroupDraftName.EndsWith(" "))
                    ui.GroupDraftName += " ";
                return;
            }
            if (k == GorillaKeyboardBindings.enter) {
                string cleanName = ui.GroupDraftName.Trim();
                if (cleanName.Length < 3) { ui.SetNotice("NAME MUST BE 3-16 CHARS", true); return; }
                ui.GroupDraftName = cleanName;
                ui.GroupCreateStep = 1;
                ui.Cursor = 0;
                ui.Scroll = 0;
                ui.Notice = null;
                return;
            }
            if (k.TryGetTypedText(out string ch) && ui.GroupDraftName.Length < 16) {
                string up = ch.ToUpperInvariant();
                if (up.All(c => char.IsLetterOrDigit(c) || c == ' ')) {
                    ui.GroupDraftName += up;
                    ui.Notice = null;
                }
            }
            return;
        }

        var keyFriends = ui.Client.Friends.Where(f => !string.IsNullOrEmpty(f.PublicKey)).ToList();
        if (k == GorillaKeyboardBindings.option3 || k == GorillaKeyboardBindings.delete) {
            ui.GroupCreateStep = 0;
            ui.Notice = null;
            return;
        }
        if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, keyFriends.Count); return; }
        if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, keyFriends.Count); return; }

        if (k == GorillaKeyboardBindings.option1 && keyFriends.Count > 0) {
            ui.ClampCursor(keyFriends.Count);
            string fid = keyFriends[ui.Cursor].UserId;
            if (ui.GroupPickedIds.Contains(fid)) ui.GroupPickedIds.Remove(fid);
            else if (ui.GroupPickedIds.Count < 9) ui.GroupPickedIds.Add(fid);
            else ui.SetNotice("MAX 9 FRIENDS (10 TOTAL)", true);
            return;
        }

        if (k == GorillaKeyboardBindings.enter) {
            if (ui.GroupPickedIds.Count == 0) {
                ui.SetNotice("PICK AT LEAST 1 FRIEND (OPT 1)", true);
                return;
            }
            string gName = ui.GroupDraftName;
            var pickedCopy = ui.GroupPickedIds.ToList();
            ui.RunBusy("CREATING GROUP...", "COULD NOT CREATE GROUP", async () => {
                var (ok, groupIdOrErr) = await ui.Client.CreateGroupAsync(gName, pickedCopy);
                if (ok && !string.IsNullOrEmpty(groupIdOrErr)) {
                    ui.GroupPickedIds.Clear();
                    ui.SelectedGroupId = groupIdOrErr;
                    ui.Client.ActiveGroupId = groupIdOrErr;
                    ui.CurScreen = ScreenPage.GroupChat;
                    ui.Draft = "";
                    ui.ChatScroll = 0;
                    ui.SetNotice("GROUP CREATED", false);
                } else {
                    ui.CurScreen = ScreenPage.CreateGroup;
                    ui.SetNotice(groupIdOrErr ?? "COULD NOT CREATE GROUP", true);
                }
            });
        }
    }

    private static void HandleManage(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var grp = ui.Client.Groups.FirstOrDefault(g => g.Id == ui.SelectedGroupId);
        if (grp == null) { ui.GoTo(ScreenPage.Groups); return; }

        bool isOwner = ui.Client.Account != null && grp.OwnerId == ui.Client.Account.UserId;
        int optionTotal = isOwner ? 5 : 3;

        if (k == GorillaKeyboardBindings.up) { ui.MenuCursor = (ui.MenuCursor - 1 + optionTotal) % optionTotal; return; }
        if (k == GorillaKeyboardBindings.down) { ui.MenuCursor = (ui.MenuCursor + 1) % optionTotal; return; }

        if (k == GorillaKeyboardBindings.option3 || k == GorillaKeyboardBindings.delete) {
            ui.GoTo(ScreenPage.Groups);
            return;
        }

        if (k != GorillaKeyboardBindings.enter) return;

        if (isOwner) {
            if (ui.MenuCursor == 0) { ui.GroupMemberMode = 0; ui.GoTo(ScreenPage.GroupMembers); return; }
            if (ui.MenuCursor == 1) { ui.GroupMemberMode = 1; ui.GoTo(ScreenPage.GroupMembers); return; }
            if (ui.MenuCursor == 2) { ui.Draft = grp.Name; ui.GoTo(ScreenPage.GroupRename); return; }
            if (ui.MenuCursor == 3) { DoLeave(ui, grp.Id, grp.Name); return; }
            ui.GoTo(ScreenPage.Groups);
        } else {
            if (ui.MenuCursor == 0) { ui.GroupMemberMode = 2; ui.GoTo(ScreenPage.GroupMembers); return; }
            if (ui.MenuCursor == 1) { DoLeave(ui, grp.Id, grp.Name); return; }
            ui.GoTo(ScreenPage.Groups);
        }
    }

    private static void DoLeave(MenuStuff ui, string groupId, string groupName)
    {
        ui.RunBusy("LEAVING GROUP...", "FAILED TO LEAVE", async () => {
            var (ok, err) = await ui.Client.LeaveGroupAsync(groupId);
            ui.GoTo(ScreenPage.Groups);
            ui.SetNotice(ok ? $"LEFT {groupName}" : (err ?? "FAILED TO LEAVE"), !ok);
        });
    }

    private static void HandleMembers(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var grp = ui.Client.Groups.FirstOrDefault(g => g.Id == ui.SelectedGroupId);
        if (grp == null) { ui.GoTo(ScreenPage.Groups); return; }

        if (k == GorillaKeyboardBindings.option3 || k == GorillaKeyboardBindings.delete) {
            ui.CurScreen = ScreenPage.GroupManage;
            ui.Notice = null;
            return;
        }

        if (ui.GroupMemberMode == 0) {
            var existingIds = new HashSet<string>(grp.Members.Select(m => m.UserId));
            var addable = ui.Client.Friends.Where(f => !string.IsNullOrEmpty(f.PublicKey) && !existingIds.Contains(f.UserId)).ToList();
            if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, addable.Count); return; }
            if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, addable.Count); return; }
            if (k == GorillaKeyboardBindings.enter && addable.Count > 0) {
                ui.ClampCursor(addable.Count);
                var pick = addable[ui.Cursor];
                ui.RunBusy("ADDING FRIEND...", "FAILED TO ADD", async () => {
                    var (ok, err) = await ui.Client.AddGroupMemberAsync(grp.Id, pick.UserId);
                    ui.CurScreen = ScreenPage.GroupManage;
                    ui.SetNotice(ok ? $"ADDED {pick.Username}" : (err ?? "FAILED TO ADD"), !ok);
                });
            }
            return;
        }

        if (ui.GroupMemberMode == 1) {
            string ownId = ui.Client.Account?.UserId ?? "";
            var kickable = grp.Members.Where(m => m.UserId != ownId).ToList();
            if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, kickable.Count); return; }
            if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, kickable.Count); return; }
            if (k == GorillaKeyboardBindings.enter && kickable.Count > 0) {
                ui.ClampCursor(kickable.Count);
                var pick = kickable[ui.Cursor];
                ui.RunBusy("KICKING & ROTATING KEY...", "FAILED TO KICK", async () => {
                    var (ok, err) = await ui.Client.KickGroupMemberAsync(grp.Id, pick.UserId);
                    ui.CurScreen = ScreenPage.GroupManage;
                    ui.SetNotice(ok ? $"KICKED {pick.Username}" : (err ?? "FAILED TO KICK"), !ok);
                });
            }
            return;
        }

        if (k == GorillaKeyboardBindings.up) ui.MoveCursor(-1, grp.Members.Count);
        else if (k == GorillaKeyboardBindings.down) ui.MoveCursor(1, grp.Members.Count);
    }

    private static void HandleRename(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var grp = ui.Client.Groups.FirstOrDefault(g => g.Id == ui.SelectedGroupId);
        if (grp == null) { ui.GoTo(ScreenPage.Groups); return; }

        if (k == GorillaKeyboardBindings.option3) { ui.CurScreen = ScreenPage.GroupManage; ui.Notice = null; return; }
        if (k == GorillaKeyboardBindings.delete) {
            if (ui.Draft.Length > 0) ui.Draft = ui.Draft.Substring(0, ui.Draft.Length - 1);
            else { ui.CurScreen = ScreenPage.GroupManage; ui.Notice = null; }
            return;
        }
        if (k == GorillaKeyboardBindings.option1) {
            if (ui.Draft.Length > 0 && ui.Draft.Length < 16 && !ui.Draft.EndsWith(" ")) ui.Draft += " ";
            return;
        }
        if (k == GorillaKeyboardBindings.enter) {
            string newName = ui.Draft.Trim();
            if (newName.Length < 3) { ui.SetNotice("NAME MUST BE 3-16 CHARS", true); return; }
            ui.RunBusy("RENAMING...", "FAILED TO RENAME", async () => {
                var (ok, err) = await ui.Client.RenameGroupAsync(grp.Id, newName);
                ui.CurScreen = ScreenPage.GroupManage;
                ui.SetNotice(ok ? $"RENAMED TO {newName}" : (err ?? "FAILED TO RENAME"), !ok);
            });
            return;
        }
        if (k.TryGetTypedText(out string ch) && ui.Draft.Length < 16) {
            string up = ch.ToUpperInvariant();
            if (up.All(c => char.IsLetterOrDigit(c) || c == ' ')) {
                ui.Draft += up;
                ui.Notice = null;
            }
        }
    }

    public static void Render(MenuStuff ui, StringBuilder sb)
    {
        if (ui.CurScreen == ScreenPage.Groups) RenderList(ui, sb);
        else if (ui.CurScreen == ScreenPage.GroupChat) RenderChat(ui, sb);
        else if (ui.CurScreen == ScreenPage.CreateGroup) RenderCreate(ui, sb);
        else if (ui.CurScreen == ScreenPage.GroupManage) RenderManage(ui, sb);
        else if (ui.CurScreen == ScreenPage.GroupMembers) RenderMembers(ui, sb);
        else if (ui.CurScreen == ScreenPage.GroupRename) RenderRename(ui, sb);
    }

    private static void RenderList(MenuStuff ui, StringBuilder sb)
    {
        var grpList = ui.Client.Groups;
        ui.ClampCursor(grpList.Count);
        ui.DrawHeader(sb, "MONKEMSG = GROUPS", grpList.Count > 0 ? $"{ui.Cursor + 1}/{grpList.Count}" : "0");

        if (grpList.Count == 0) {
            ui.AppendSnowLine(sb, 5);
            sb.AppendLine("NO GROUP CHATS YET.");
            sb.AppendLine("PRESS OPT 1 OR ENTER TO CREATE ONE.");
            for (int p = 0; p < 4; p++) ui.AppendSnowLine(sb, p + 6);
        } else {
            for (int i = 0; i < MenuStuff.MaxListRows; i++) {
                int idx = ui.Scroll + i;
                if (idx >= grpList.Count) { ui.AppendSnowLine(sb, i + 5); continue; }
                var g = grpList[idx];
                string pre = idx == ui.Cursor ? "> " : "  ";
                string badge = g.UnreadCount > 0 ? $"[{g.UnreadCount}] " : "";
                string nameCol = MenuStuff.Truncate(MenuStuff.CleanText(g.Name), 14).PadRight(14);
                int msgBudget = Math.Max(4, MenuStuff.MaxCols - 2 - nameCol.Length - 1 - badge.Length);
                string preview = g.LastMessageText != null
                    ? ui.Client.FilterText(MenuStuff.CleanText(g.LastMessageText))
                    : $"{g.Members.Count} MEMBERS";
                string line = pre + nameCol + " " + badge + MenuStuff.Truncate(preview, msgBudget);
                if (g.UnreadCount > 0) sb.AppendLine($"<color={ui.UnreadHex}>{line}</color>");
                else if (idx == ui.Cursor) sb.AppendLine($"<color={ui.SelectHex}>{line}</color>");
                else sb.AppendLine(line);
            }
        }

        ui.DrawNotice(sb);
        string opt2 = grpList.Count > 0 ? "OPT 2: MANAGE  " : "";
        ui.DrawFooter(sb, $"ENTER: OPEN  OPT 1: NEW GROUP\n{opt2}OPT 3: INBOX  DEL: EXIT");
    }

    private static void RenderChat(MenuStuff ui, StringBuilder sb)
    {
        var grp = ui.Client.Groups.FirstOrDefault(g => g.Id == ui.Client.ActiveGroupId);
        string rightHeader = grp != null ? $"E2EE {grp.Members.Count}/10" : "";
        ui.DrawHeader(sb, "GRP: " + (grp?.Name ?? ""), rightHeader);

        var chatRows = BuildGroupChatLines(ui, grp);
        int topScrollBound = Math.Max(0, chatRows.Count - ChatRowsShown);
        if (ui.ChatScroll > topScrollBound) ui.ChatScroll = topScrollBound;

        int firstIdx = Math.Max(0, chatRows.Count - ChatRowsShown - ui.ChatScroll);
        for (int i = 0; i < ChatRowsShown; i++) {
            int rowIdx = firstIdx + i;
            sb.AppendLine(rowIdx < chatRows.Count ? chatRows[rowIdx] : string.Empty);
        }

        if (!string.IsNullOrEmpty(ui.Notice)) ui.DrawNotice(sb);
        else ui.DrawDivider(sb);

        string tail = ui.Draft.Length > 40 ? ui.Draft.Substring(ui.Draft.Length - 40) : ui.Draft;
        sb.AppendLine($"> <color={ui.UnreadHex}>{tail}_</color>");
        ui.DrawFooter(sb, "ENTER: SEND  OPT 1: SPACE  DEL: BACK\nUP/DN: SCROLL  OPT 2: MANAGE  OPT 3: BACK");
    }

    private static List<string> BuildGroupChatLines(MenuStuff ui, GroupInfo? grp)
    {
        var outLines = new List<string>();
        if (grp == null || !ui.Client.MessagesByGroup.TryGetValue(grp.Id, out var msgs) || msgs.Count == 0) {
            outLines.Add(ui.Xmas ? "<color=#AAAAAA>NO LETTERS YET. MERRY XMAS!</color>" : "<color=#AAAAAA>NO MESSAGES YET. SAY HI!</color>");
            return outLines;
        }

        string ownId = ui.Client.Account?.UserId ?? "";
        foreach (var m in msgs) {
            bool mine = m.SenderId == ownId;
            string senderTag = mine ? "YOU" : MenuStuff.Truncate(MenuStuff.CleanText(m.SenderUsername), 8);
            string hex = mine ? ui.MeHex : ui.UnreadHex;
            string prefix = senderTag + ": ";
            string body = ui.Client.FilterText(MenuStuff.CleanText(m.DisplayBody));
            var wrapped = MenuStuff.WrapText(body, Math.Max(12, MenuStuff.MaxCols - prefix.Length));
            for (int i = 0; i < wrapped.Count; i++) {
                if (i == 0) outLines.Add($"<color={hex}>{prefix}</color>{wrapped[i]}");
                else outLines.Add(new string(' ', prefix.Length) + wrapped[i]);
            }
        }
        return outLines;
    }

    private static void RenderCreate(MenuStuff ui, StringBuilder sb)
    {
        if (ui.GroupCreateStep == 0) {
            ui.DrawHeader(sb, "NEW GROUP = NAME", "STEP 1/2");
            ui.AppendSnowLine(sb, 1);
            sb.AppendLine("GROUP NAME (3-16 LETTERS/NUMBERS):");
            sb.AppendLine($"> <color={ui.UnreadHex}>{ui.GroupDraftName}_</color>");
            for (int p = 0; p < 4; p++) ui.AppendSnowLine(sb, p + 2);
            ui.DrawNotice(sb);
            ui.DrawFooter(sb, "ENTER: NEXT  OPT 1: SPACE\nDEL: BACKSPACE  OPT 3: CANCEL");
            return;
        }

        var keyFriends = ui.Client.Friends.Where(f => !string.IsNullOrEmpty(f.PublicKey)).ToList();
        ui.ClampCursor(keyFriends.Count);
        ui.DrawHeader(sb, "NEW GROUP = MEMBERS", $"{ui.GroupPickedIds.Count}/9");

        if (keyFriends.Count == 0) {
            ui.AppendSnowLine(sb, 1);
            sb.AppendLine("NO FRIENDS WITH E2EE KEYS.");
            for (int p = 0; p < 5; p++) ui.AppendSnowLine(sb, p + 2);
        } else {
            for (int i = 0; i < MenuStuff.MaxListRows; i++) {
                int idx = ui.Scroll + i;
                if (idx >= keyFriends.Count) { ui.AppendSnowLine(sb, i + 1); continue; }
                var fr = keyFriends[idx];
                bool picked = ui.GroupPickedIds.Contains(fr.UserId);
                string pre = idx == ui.Cursor ? "> " : "  ";
                string box = picked ? "[X] " : "[ ] ";
                string line = pre + box + MenuStuff.CleanText(fr.Username);
                if (picked) sb.AppendLine($"<color={ui.UnreadHex}>{line}</color>");
                else if (idx == ui.Cursor) sb.AppendLine($"<color={ui.SelectHex}>{line}</color>");
                else sb.AppendLine(line);
            }
        }

        ui.DrawNotice(sb);
        ui.DrawFooter(sb, "OPT 1: TOGGLE  ENTER: CREATE\nUP/DN: MOVE  OPT 3: BACK");
    }

    private static void RenderManage(MenuStuff ui, StringBuilder sb)
    {
        var grp = ui.Client.Groups.FirstOrDefault(g => g.Id == ui.SelectedGroupId);
        bool isOwner = grp != null && ui.Client.Account != null && grp.OwnerId == ui.Client.Account.UserId;
        ui.DrawHeader(sb, "GROUP = MANAGE", grp != null ? $"{grp.Members.Count}/10" : "");
        sb.AppendLine("GROUP: " + $"<color={ui.SelectHex}>{MenuStuff.CleanText(grp?.Name)}</color>");
        sb.AppendLine();

        string[] labels = isOwner
            ? new[] { "ADD FRIEND", "KICK MEMBER", "RENAME GROUP", "LEAVE GROUP", "BACK" }
            : new[] { "VIEW MEMBERS", "LEAVE GROUP", "BACK" };
        for (int i = 0; i < labels.Length; i++) {
            string line = (i == ui.MenuCursor ? "> " : "  ") + labels[i];
            sb.AppendLine(i == ui.MenuCursor ? $"<color={ui.SelectHex}>{line}</color>" : line);
        }

        ui.DrawNotice(sb);
        ui.DrawFooter(sb, "UP/DOWN: MOVE  ENTER: SELECT\nOPT 3 / DEL: BACK");
    }

    private static void RenderMembers(MenuStuff ui, StringBuilder sb)
    {
        var grp = ui.Client.Groups.FirstOrDefault(g => g.Id == ui.SelectedGroupId);
        if (grp == null) { ui.DrawHeader(sb, "GROUP", ""); return; }

        if (ui.GroupMemberMode == 0) {
            var existingIds = new HashSet<string>(grp.Members.Select(m => m.UserId));
            var addable = ui.Client.Friends.Where(f => !string.IsNullOrEmpty(f.PublicKey) && !existingIds.Contains(f.UserId)).ToList();
            ui.ClampCursor(addable.Count);
            ui.DrawHeader(sb, "ADD TO GROUP", $"{grp.Members.Count}/10");
            if (addable.Count == 0) {
                ui.AppendSnowLine(sb, 1);
                sb.AppendLine("NO FRIENDS AVAILABLE TO ADD.");
                for (int p = 0; p < 5; p++) ui.AppendSnowLine(sb, p + 2);
            } else {
                for (int i = 0; i < MenuStuff.MaxListRows; i++) {
                    int idx = ui.Scroll + i;
                    if (idx >= addable.Count) { ui.AppendSnowLine(sb, i + 1); continue; }
                    string pre = idx == ui.Cursor ? "> " : "  ";
                    string line = pre + MenuStuff.CleanText(addable[idx].Username);
                    sb.AppendLine(idx == ui.Cursor ? $"<color={ui.SelectHex}>{line}</color>" : line);
                }
            }
            ui.DrawNotice(sb);
            ui.DrawFooter(sb, "ENTER: ADD FRIEND\nOPT 3 / DEL: BACK");
            return;
        }

        if (ui.GroupMemberMode == 1) {
            string ownId = ui.Client.Account?.UserId ?? "";
            var kickable = grp.Members.Where(m => m.UserId != ownId).ToList();
            ui.ClampCursor(kickable.Count);
            ui.DrawHeader(sb, "KICK MEMBER", $"{kickable.Count}");
            if (kickable.Count == 0) {
                ui.AppendSnowLine(sb, 1);
                sb.AppendLine("NO OTHER MEMBERS TO KICK.");
                for (int p = 0; p < 5; p++) ui.AppendSnowLine(sb, p + 2);
            } else {
                for (int i = 0; i < MenuStuff.MaxListRows; i++) {
                    int idx = ui.Scroll + i;
                    if (idx >= kickable.Count) { ui.AppendSnowLine(sb, i + 1); continue; }
                    string pre = idx == ui.Cursor ? "> " : "  ";
                    string line = pre + MenuStuff.CleanText(kickable[idx].Username);
                    sb.AppendLine(idx == ui.Cursor ? $"<color={ui.WarnHex}>{line}</color>" : line);
                }
            }
            ui.DrawNotice(sb);
            ui.DrawFooter(sb, "ENTER: KICK & ROTATE KEY\nOPT 3 / DEL: BACK");
            return;
        }

        ui.ClampCursor(grp.Members.Count);
        ui.DrawHeader(sb, "GROUP MEMBERS", $"{grp.Members.Count}/10");
        for (int i = 0; i < MenuStuff.MaxListRows; i++) {
            int idx = ui.Scroll + i;
            if (idx >= grp.Members.Count) { ui.AppendSnowLine(sb, i + 1); continue; }
            var m = grp.Members[idx];
            string tag = m.UserId == grp.OwnerId ? " (OWNER)" : "";
            string pre = idx == ui.Cursor ? "> " : "  ";
            string line = pre + MenuStuff.CleanText(m.Username) + tag;
            sb.AppendLine(idx == ui.Cursor ? $"<color={ui.SelectHex}>{line}</color>" : line);
        }
        ui.DrawNotice(sb);
        ui.DrawFooter(sb, "UP/DN: SCROLL\nOPT 3 / DEL: BACK");
    }

    private static void RenderRename(MenuStuff ui, StringBuilder sb)
    {
        ui.DrawHeader(sb, "RENAME GROUP", "");
        ui.AppendSnowLine(sb, 1);
        sb.AppendLine("NEW NAME (3-16 LETTERS/NUMBERS):");
        sb.AppendLine($"> <color={ui.UnreadHex}>{ui.Draft}_</color>");
        for (int p = 0; p < 4; p++) ui.AppendSnowLine(sb, p + 2);
        ui.DrawNotice(sb);
        ui.DrawFooter(sb, "ENTER: SAVE  OPT 1: SPACE\nDEL: BACKSPACE  OPT 3: CANCEL");
    }
}
