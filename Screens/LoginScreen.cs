using System.Text;
using GorillaNetworking;

namespace MonkeMessaging.Screens;

internal static class LoginScreen
{
    public static void Handle(MenuStuff ui, GorillaComputer pc, GorillaKeyboardBindings k)
    {
        if (ui.CurScreen == ScreenPage.Connecting || ui.CurScreen == ScreenPage.Banned) {
            if (k == GorillaKeyboardBindings.option3) ui.OpenOfficialMail(pc);
            else if (k == GorillaKeyboardBindings.delete) ui.Close(pc);
            return;
        }

        if (ui.CurScreen == ScreenPage.Offline)
        {
            if (k == GorillaKeyboardBindings.enter) {
                ui.CurScreen = ScreenPage.Connecting;
                _ = ui.Client.StartSessionAsync(Plugin.Instance.PlayerId);
            }
            else if (k == GorillaKeyboardBindings.option3) ui.OpenOfficialMail(pc);
            else if (k == GorillaKeyboardBindings.delete) ui.Close(pc);
            return;
        }

        if (ui.CurScreen == ScreenPage.Welcome) {
            if (k == GorillaKeyboardBindings.enter || k == GorillaKeyboardBindings.option1 || k == GorillaKeyboardBindings.option2) ui.GoTo(ScreenPage.Inbox);
            return;
        }

        bool isSetup = ui.CurScreen == ScreenPage.Setup;

        if (k == GorillaKeyboardBindings.option1) { ui.GoTo(isSetup ? ScreenPage.Recover : ScreenPage.Setup); return; }
        if (k == GorillaKeyboardBindings.option3) { ui.OpenOfficialMail(pc); return; }

        if (k == GorillaKeyboardBindings.delete) {
            if (ui.Draft.Length > 0) ui.Draft = ui.Draft.Substring(0, ui.Draft.Length - 1);
            else ui.Close(pc);
            return;
        }

        if (isSetup && ui.Client.AccountExistsOnServer) return;

        if (k == GorillaKeyboardBindings.enter)
        {
            if (isSetup) {
                if (ui.Draft.Length < 3) { ui.SetNotice("NAME MUST BE 3-12 CHARS", true); return; }

                string chosenName = ui.Draft;
                ui.RunBusy("CREATING ACCOUNT...", "COULD NOT REGISTER", async () => {
                    var (ok, err, showWelcomePage) = await ui.Client.RegisterAsync(chosenName);
                    if (ok && showWelcomePage) {
                        ui.WelcomeCode = ui.Client.Account?.RecoveryCode ?? "";
                        ui.Draft = string.Empty;
                        ui.Notice = null;
                        ui.CurScreen = ScreenPage.Welcome;
                    } else if (!ok) {
                        ui.SetNotice(err ?? "COULD NOT REGISTER", true);
                    }
                });
                return;
            }

            if (ui.Draft.Length < 6) {
                ui.SetNotice("ENTER FULL RECOVERY CODE", true);
                return;
            }

            string enteredCode = ui.Draft;
            ui.RunBusy("RECOVERING ACCOUNT...", "RECOVERY FAILED", async () => {
                var (ok, err) = await ui.Client.RecoverAsync(enteredCode);
                if (ok) ui.GoTo(ScreenPage.Inbox);
                else ui.SetNotice(err ?? "INVALID RECOVERY CODE", true);
            });
            return;
        }

        if (k.TryGetTypedText(out string ch) && ui.Draft.Length < 12) {
            ui.Draft += ch.ToUpperInvariant();
            ui.Notice = null;
        }
    }


    public static void Render(MenuStuff ui, StringBuilder sb)
    {
        if (ui.CurScreen == ScreenPage.Connecting) {
            ui.DrawHeader(sb, "MONKEMSG =", ui.Xmas ? MenuStuff.XmasCountdown() : "WAIT");
            ui.AppendSnowLine(sb, 1);
            sb.AppendLine(ui.Client.StatusText);
            ui.AppendSnowLine(sb, 2);
            ui.AppendSnowLine(sb, 3);
            ui.DrawFooter(sb, "OPTION 3: BANANA MAIL  DELETE: EXIT");
            return;
        }

        if (ui.CurScreen == ScreenPage.Banned) {
            ui.DrawHeader(sb, "MONKEMSG = BANNED");
            ui.AppendSnowLine(sb, 1);
            sb.AppendLine($"<color={ui.WarnHex}>THIS ACCOUNT HAS BEEN BANNED.</color>");
            sb.AppendLine();
            if (!string.IsNullOrEmpty(ui.Client.BanReason))
            {
                var reasonLines = MenuStuff.WrapText("REASON: " + MenuStuff.CleanText(ui.Client.BanReason), MenuStuff.MaxCols);
                for (int i = 0; i < reasonLines.Count && i < 3; i++) sb.AppendLine(reasonLines[i]);
            }
            ui.AppendSnowLine(sb, 2);
            ui.DrawFooter(sb, "OPTION 3: BANANA MAIL  DELETE: EXIT");
            return;
        }

        if (ui.CurScreen == ScreenPage.Offline) {
            ui.DrawHeader(sb, "MONKEMSG =", "OFFLINE");
            ui.AppendSnowLine(sb, 1);
            sb.AppendLine("CANNOT REACH SERVER.");
            sb.AppendLine("CHECK CONNECTION OR TRY AGAIN.");
            ui.AppendSnowLine(sb, 2);
            ui.DrawNotice(sb);
            ui.DrawFooter(sb, "ENTER: RETRY   OPTION 3: BANANA MAIL\nDELETE: EXIT");
            return;
        }

        if (ui.CurScreen == ScreenPage.Welcome)
        {
            ui.DrawHeader(sb, "MONKEMSG = ACCOUNT READY");
            sb.AppendLine();
            sb.AppendLine($"USERNAME: <color={ui.UnreadHex}>{MenuStuff.CleanText(ui.Client.Account?.Username)}</color>");
            sb.AppendLine();
            sb.AppendLine("SAVE THIS RECOVERY CODE IN CASE YOU");
            sb.AppendLine("EVER SWITCH PCS (UNLOCKS E2EE CHATS):");
            sb.AppendLine($"  CODE: <color={ui.SelectHex}>{ui.WelcomeCode}</color>");
            sb.AppendLine("(ALSO VIEWABLE IN SETTINGS)");
            ui.AppendSnowLine(sb, 1);
            ui.DrawFooter(sb, "PRESS ENTER TO CONTINUE");
            return;
        }

        if (ui.CurScreen == ScreenPage.Recover) {
            ui.DrawHeader(sb, "MONKEMSG = RECOVER", ui.Xmas ? MenuStuff.XmasCountdown() : "");
            ui.AppendSnowLine(sb, 1);
            sb.AppendLine("ENTER YOUR RECOVERY CODE:");
            sb.AppendLine();
            sb.AppendLine($"> <color={ui.UnreadHex}>{ui.Draft}_</color>");
            ui.AppendSnowLine(sb, 2);
            ui.DrawNotice(sb);
            ui.DrawFooter(sb, "ENTER: RECOVER  DELETE: BACK/EXIT\nOPTION 1: BACK  OPTION 3: BANANA MAIL");
            return;
        }

        ui.DrawHeader(sb, "MONKEMSG = SETUP", ui.Xmas ? MenuStuff.XmasCountdown() : "");
        ui.AppendSnowLine(sb, 1);

        if (ui.Client.AccountExistsOnServer)
        {
            sb.AppendLine("THIS PLAYER ID ALREADY HAS AN ACCOUNT.");
            sb.AppendLine();
            sb.AppendLine("PRESS OPTION 1 TO ENTER YOUR RECOVERY");
            sb.AppendLine("CODE FROM YOUR PREVIOUS INSTALL/PC.");
            ui.AppendSnowLine(sb, 2);
            ui.DrawNotice(sb);
            ui.DrawFooter(sb, "OPTION 1: RECOVER  OPTION 3: BANANA MAIL\nDELETE: EXIT");
            return;
        }

        sb.AppendLine("CHOOSE A UNIQUE USERNAME");
        sb.AppendLine("3-12 CHARS (A-Z, 0-9):");
        sb.AppendLine();
        sb.AppendLine($"> <color={ui.UnreadHex}>{ui.Draft}_</color>");
        ui.AppendSnowLine(sb, 2);
        ui.DrawNotice(sb);
        ui.DrawFooter(sb, "ENTER: CLAIM  DELETE: BACK/EXIT\nOPTION 1: RECOVER  OPTION 3: BANANA MAIL");
    }
}
