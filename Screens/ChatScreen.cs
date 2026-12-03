using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using GorillaNetworking;

namespace MonkeMessaging.Screens;

internal static class ChatScreen
{
    private const int ChatRowsShown = 8;

    public static void Handle(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var fr = ui.Client.Friends.FirstOrDefault(f => f.UserId == ui.Client.ActiveChatFriendId);
        if (fr == null) { ui.Client.ActiveChatFriendId = null; ui.GoTo(ui.ChatBackScreen); return; }

        if (k == GorillaKeyboardBindings.option3) {
            ui.Client.ActiveChatFriendId = null;
            ui.GoTo(ui.ChatBackScreen);
            return;
        }

        if (k == GorillaKeyboardBindings.option2 && ui.Draft.Length == 0)
        {
            if (!string.IsNullOrEmpty(fr.RoomCode)) {
                if (ui.Client.JoinRoom(fr.RoomCode!)) ui.SetNotice($"JOINING {fr.RoomCode}...", false);
            } else {
                ui.SelectedFriendId = fr.UserId;
                ui.ReportBackScreen = ScreenPage.Chat;
                ui.Client.ActiveChatFriendId = null;
                ui.GoTo(ScreenPage.ReportPlayer);
            }
            return;
        }

        if (k == GorillaKeyboardBindings.up) { ui.ChatScroll++; return; }
        if (k == GorillaKeyboardBindings.down) { if (ui.ChatScroll > 0) ui.ChatScroll--; return; }

        if (k == GorillaKeyboardBindings.delete) {
            if (ui.Draft.Length > 0) ui.Draft = ui.Draft.Substring(0, ui.Draft.Length - 1);
            else {
                ui.Client.ActiveChatFriendId = null;
                ui.GoTo(ui.ChatBackScreen);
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
            DispatchDraft(ui, fr.UserId, draftTxt);
            return;
        }

        if (k.TryGetTypedText(out string ch) && ui.Draft.Length < 160) {
            ui.Draft += ch.ToUpperInvariant();
            ui.Notice = null;
        }
    }

    private static async void DispatchDraft(MenuStuff ui, string recipientId, string outgoingText)
    {
        ui.Draft = "";
        ui.ChatScroll = 0;
        ui.RefreshComputer();

        try {
            var (ok, err) = await ui.Client.SendMessageAsync(recipientId, outgoingText);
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


    public static void Render(MenuStuff ui, StringBuilder sb)
    {
        var fr = ui.Client.Friends.FirstOrDefault(f => f.UserId == ui.Client.ActiveChatFriendId);
        string statusLabel = fr != null ? MenuStuff.FriendStatus(fr) : "OFFLINE";
        string rightHeader = (fr != null && !string.IsNullOrEmpty(fr.PublicKey)) ? "E2EE " + statusLabel : statusLabel;
        ui.DrawHeader(sb, "CHAT: " + (fr?.Username ?? ""), rightHeader);

        var chatRows = BuildChatLines(ui, fr);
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

        string row2 = (ui.Draft.Length == 0 && fr != null && !string.IsNullOrEmpty(fr.RoomCode))
            ? "UP/DN: SCROLL  OPT 2: JOIN  OPT 3: BACK"
            : "UP/DN: SCROLL  OPT 2: REPORT  OPT 3: BACK";
        ui.DrawFooter(sb, $"ENTER: SEND  OPT 1: SPACE  DEL: BACK\n{row2}");
    }

    private static List<string> BuildChatLines(MenuStuff ui, FriendInfo? fr)
    {
        var outLines = new List<string>();
        if (fr == null || !ui.Client.MessagesByFriend.TryGetValue(fr.UserId, out var threadMsgs) || threadMsgs.Count == 0) {
            outLines.Add(ui.Xmas ? "<color=#AAAAAA>NO LETTERS YET. MERRY XMAS!</color>" : "<color=#AAAAAA>NO MESSAGES YET. SAY HI!</color>");
            return outLines;
        }

        string ownId = ui.Client.Account?.UserId ?? "";
        foreach (var m in threadMsgs)
        {
            bool mine = m.SenderId == ownId;
            string senderTag = mine ? "YOU" : MenuStuff.Truncate(MenuStuff.CleanText(fr.Username), 8);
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
}
