using System.Text;
using GorillaNetworking;

namespace MonkeMessaging.Screens;

internal static class SettingsScreen
{
    public static void Handle(MenuStuff ui, GorillaComputer pc, GorillaKeyboardBindings k)
    {
        if (ui.CurScreen == ScreenPage.Blocked) { HandleBlocked(ui, k); return; }

        const int rowCount = 6;

        if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, rowCount); return; }
        if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, rowCount); return; }

        if (k == GorillaKeyboardBindings.enter)
        {
            ui.ClampCursor(rowCount);
            if (ui.Cursor == 0) {
                ui.RunBusy("SAVING...", "COULD NOT UPDATE", async () => {
                    var (ok, err) = await ui.Client.CyclePrivacyAsync();
                    if (!ok) ui.SetNotice(err ?? "COULD NOT UPDATE", true);
                });
            } else if (ui.Cursor == 1) {
                ui.Client.ToggleBlink();
                Patches.ComputerPatches.RefreshBananaBlink();
            } else if (ui.Cursor == 2) {
                ui.Client.ToggleFilter();
            } else if (ui.Cursor == 3) {
                ui.ShowRecov = !ui.ShowRecov;
            } else if (ui.Cursor == 4) {
                ui.GoTo(ScreenPage.Blocked);
            } else if (ui.Cursor == 5) {
                ui.OpenOfficialMail(pc);
            }
            return;
        }

        if (k == GorillaKeyboardBindings.option1) {
            if (ui.Cursor == 3) {
                ui.RunBusy("UPDATING CODE...", "FAILED TO UPDATE", async () => {
                    var (ok, res) = await ui.Client.RegenerateRecoveryCodeAsync();
                    if (ok) {
                        ui.ShowRecov = true;
                        ui.SetNotice("NEW RECOVERY CODE GENERATED", false);
                    } else {
                        ui.SetNotice(res ?? "FAILED TO UPDATE", true);
                    }
                });
            } else {
                ui.GoTo(ScreenPage.Inbox);
            }
            return;
        }

        if (k == GorillaKeyboardBindings.option2) ui.GoTo(ScreenPage.Friends);
        else if (k == GorillaKeyboardBindings.option3) ui.GoTo(ScreenPage.Inbox);
        else if (k == GorillaKeyboardBindings.delete) ui.Close(pc);
    }

    private static void HandleBlocked(MenuStuff ui, GorillaKeyboardBindings k)
    {
        var blockedList = ui.Client.Blocked;

        if (k == GorillaKeyboardBindings.up) ui.MoveCursor(-1, blockedList.Count);
        else if (k == GorillaKeyboardBindings.down) ui.MoveCursor(1, blockedList.Count);
        else if (k == GorillaKeyboardBindings.enter && blockedList.Count > 0) {
            ui.ClampCursor(blockedList.Count);
            var pickedUser = blockedList[ui.Cursor];
            ui.RunBusy("WORKING...", "FAILED TO UNBLOCK", async () => {
                var (ok, err) = await ui.Client.SetBlockedAsync(pickedUser.UserId, false);
                ui.CurScreen = ScreenPage.Blocked;
                ui.SetNotice(ok ? $"UNBLOCKED {pickedUser.Username}" : (err ?? "FAILED TO UNBLOCK"), !ok);
                ui.ClampCursor(ui.Client.Blocked.Count);
            });
        }
        else if (k == GorillaKeyboardBindings.option3 || k == GorillaKeyboardBindings.delete) ui.GoTo(ScreenPage.Settings);
    }


    public static void Render(MenuStuff ui, StringBuilder sb)
    {
        if (ui.CurScreen == ScreenPage.Blocked) { RenderBlocked(ui, sb); return; }

        ui.ClampCursor(6);
        ui.DrawHeader(sb, "MONKEMSG = SETTINGS", ui.Client.Account?.Username ?? "");
        sb.AppendLine();

        string rawPrivacy = ui.Client.Account?.Privacy ?? "friends";
        string privacyText = "FRIENDS";
        if (rawPrivacy == "public_only") privacyText = "PUBLIC ONLY";
        else if (rawPrivacy == "hidden") privacyText = "HIDDEN";

        string lightText = ui.Client.BlinkEnabled ? "ON" : "OFF";
        string filterText = ui.Client.FilterEnabled ? "ON" : "OFF";
        string codeText;
        if (ui.ShowRecov)
            codeText = !string.IsNullOrEmpty(ui.Client.Account?.RecoveryCode) ? ui.Client.Account!.RecoveryCode : "PRESS OPT 1";
        else
            codeText = "HIDDEN (ENTER)";

        string[] settingRows = {
            "ROOM CODE SHARING: " + privacyText,
            $"NOTIFICATION LIGHT: {lightText}",
            $"CHAT FILTER: {filterText}",
            $"RECOVERY CODE: {codeText}",
            $"BLOCKED USERS ({ui.Client.Blocked.Count})",
            "VIEW OFFICIAL BANANA MAIL"
        };

        for (int i = 0; i < settingRows.Length; i++) {
            string line = (i == ui.Cursor ? "> " : "  ") + settingRows[i];
            sb.AppendLine(i == ui.Cursor ? $"<color=#FFFF00>{line}</color>" : line);
        }

        ui.DrawNotice(sb);

        if (ui.Cursor == 3) sb.Append("<color=#FFFF00>ENTER: SHOW/HIDE  OPT 1: NEW CODE\nOPT 3: BACK  DELETE: EXIT</color>");
        else sb.Append("<color=#FFFF00>ENTER: CHANGE  OPT 1: INBOX\nOPT 2: FRIENDS  DELETE: EXIT</color>");
    }

    private static void RenderBlocked(MenuStuff ui, StringBuilder sb)
    {
        var blockedList = ui.Client.Blocked;
        ui.ClampCursor(blockedList.Count);
        ui.DrawHeader(sb, "MONKEMSG = BLOCKED", blockedList.Count.ToString());

        if (blockedList.Count == 0) {
            sb.AppendLine();
            sb.AppendLine("NO BLOCKED USERS.");
            sb.Append("\n\n\n\n\n");
        } else {
            for (int i = 0; i < MenuStuff.MaxListRows; i++) {
                int idx = ui.Scroll + i;
                if (idx >= blockedList.Count) { sb.AppendLine(); continue; }
                string line = (idx == ui.Cursor ? "> " : "  ") + MenuStuff.CleanText(blockedList[idx].Username);
                sb.AppendLine(idx == ui.Cursor ? $"<color=#FFFF00>{line}</color>" : line);
            }
        }

        ui.DrawNotice(sb);
        sb.Append(blockedList.Count > 0 ? "<color=#FFFF00>ENTER: UNBLOCK  OPTION 3: BACK</color>" : "<color=#FFFF00>OPTION 3: BACK</color>");
    }
}
