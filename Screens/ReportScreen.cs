using System.Linq;
using System.Text;
using GorillaNetworking;

namespace MonkeMessaging.Screens
{
    internal static class ReportScreen
    {
        private static readonly (string label, string code)[] ReportChoices = {
            ("HARASSMENT / BULLYING", "HARASSMENT"),
            ("HATE SPEECH / SLURS", "HATE_SPEECH"),
            ("SPAM / SCAM", "SPAM"),
            ("INAPPROPRIATE CONTENT", "INAPPROPRIATE")
        };

        public static void Handle(MenuStuff ui, GorillaKeyboardBindings k)
        {
            var fr = ui.Client.Friends.FirstOrDefault(f => f.UserId == ui.SelectedFriendId);
            if (fr == null) { ui.GoTo(ScreenPage.Inbox); return; }

            if (k == GorillaKeyboardBindings.up) { ui.MoveCursor(-1, ReportChoices.Length); return; }
            if (k == GorillaKeyboardBindings.down) { ui.MoveCursor(1, ReportChoices.Length); return; }

            if (k == GorillaKeyboardBindings.option3 || k == GorillaKeyboardBindings.delete) {
                if (ui.ReportBackScreen == ScreenPage.Chat) {
                    ui.Client.ActiveChatFriendId = fr.UserId;
                    ui.GoTo(ScreenPage.Chat);
                } else {
                    ui.GoTo(ui.ReportBackScreen);
                }
                return;
            }

            if (k == GorillaKeyboardBindings.enter || k == GorillaKeyboardBindings.option1)
            {
                ui.ClampCursor(ReportChoices.Length);
                bool alsoBlock = k == GorillaKeyboardBindings.enter;
                string pickedCode = ReportChoices[ui.Cursor].code;
                string targetId = fr.UserId;

                ui.RunBusy("SUBMITTING REPORT...", "COULD NOT SUBMIT REPORT", async () => {
                    var (ok, res) = await ui.Client.ReportUserAsync(targetId, pickedCode, alsoBlock);
                    if (ok) {
                        if (!alsoBlock && ui.ReportBackScreen == ScreenPage.Chat) {
                            ui.Client.ActiveChatFriendId = targetId;
                            ui.GoTo(ScreenPage.Chat);
                        } else {
                            ui.GoTo(alsoBlock ? ScreenPage.Inbox : ui.ReportBackScreen);
                        }
                        ui.SetNotice(res ?? "REPORT SENT", false);
                    } else {
                        ui.SetNotice(res ?? "COULD NOT SUBMIT REPORT", true);
                    }
                });
            }
        }


        public static void Render(MenuStuff ui, StringBuilder sb)
        {
            var fr = ui.Client.Friends.FirstOrDefault(f => f.UserId == ui.SelectedFriendId);
            ui.ClampCursor(ReportChoices.Length);
            ui.DrawHeader(sb, "MONKEMSG = REPORT", fr?.Username ?? "");
            sb.AppendLine($"REPORT <color={ui.WarnHex}>{MenuStuff.CleanText(fr?.Username)}</color>?");
            sb.AppendLine("RECENT CHAT MESSAGES WITH THIS USER");
            sb.AppendLine("WILL BE DECRYPTED FOR MOD REVIEW.");
            sb.AppendLine();

            for (int i = 0; i < ReportChoices.Length; i++) {
                string line = (i == ui.Cursor ? "> " : "  ") + ReportChoices[i].label;
                sb.AppendLine(i == ui.Cursor ? $"<color={ui.SelectHex}>{line}</color>" : line);
            }

            ui.AppendSnowLine(sb, 30);
            ui.DrawNotice(sb);
            ui.DrawFooter(sb, "ENTER: REPORT & BLOCK  OPT 1: REPORT ONLY\nOPT 3 / DEL: CANCEL");
        }
    }
}
