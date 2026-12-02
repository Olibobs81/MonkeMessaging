using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using GorillaNetworking;
using MonkeMessaging.Screens;

namespace MonkeMessaging;

public enum ScreenPage
{
    Connecting,
    Offline,
    Banned,
    Setup,
    Recover,
    Welcome,
    Inbox,
    Friends,
    FriendMenu,
    AddOrRequests,
    Chat,
    ReportPlayer,
    Settings,
    Blocked
}

public class MenuStuff
{
    public const int MaxCols = 44;
    public const int MaxListRows = 7;

    internal readonly ServerStuff Client;
    internal ScreenPage CurScreen = ScreenPage.Connecting;
    internal ScreenPage ChatBackScreen = ScreenPage.Inbox;
    internal ScreenPage ReportBackScreen = ScreenPage.FriendMenu;

    internal int Cursor;
    internal int MenuCursor;
    internal int Scroll;
    internal int ChatScroll;
    internal string Draft = "";
    internal string? Notice;
    internal bool NoticeErr;
    internal bool Busy;
    internal bool ShowRecov;
    internal string? SelectedFriendId;
    internal string WelcomeCode = string.Empty;

    public bool InOfficialMail { get; private set; }

    public MenuStuff(ServerStuff netClient) {
        Client = netClient;
        Client.StateChanged += OnStateChanged;
    }

    public void Open(GorillaComputer pc)
    {
        InOfficialMail = false;
        Notice = null;
        SyncScreen();

        pc.SwitchState(GorillaComputer.ComputerState.Messages);
        pc.UpdateScreen();

        if (Client.Account != null && !Client.IsBanned) _ = Client.RefreshAllAsync();
    }

    public void Close(GorillaComputer pc) {
        InOfficialMail = false;
        Client.ActiveChatFriendId = null;
        pc.SwitchState(pc.GetState(pc.currentStateIndex));
        pc.UpdateScreen();
    }

    public void ReturnFromOfficialMail()
    {
        InOfficialMail = false;
        if (Client.IsBanned) CurScreen = ScreenPage.Banned;
        else if (Client.Account != null) CurScreen = ScreenPage.Settings;
        else CurScreen = ScreenPage.Setup;
        Notice = null;
    }

    internal void OpenOfficialMail(GorillaComputer pc)
    {
        InOfficialMail = true;
        Client.ActiveChatFriendId = null;
        pc.mailCheckoutState = GorillaComputer.MailCheckoutState.None;
        pc.mailIndex = 0;
        pc.mailPage = 0;
        pc.UpdateScreen();
    }

    private void OnStateChanged() {
        SyncScreen();
        RefreshComputer();
        Patches.ComputerPatches.RefreshBananaBlink();
    }


    internal void SyncScreen()
    {
        if (Busy) return;
        if (Client.IsBanned) { CurScreen = ScreenPage.Banned; return; }
        if (!Client.SessionReady) { CurScreen = ScreenPage.Connecting; return; }

        if (Client.IsOffline && Client.Account == null) {
            if (CurScreen == ScreenPage.Connecting || CurScreen == ScreenPage.Setup) CurScreen = ScreenPage.Offline;
            return;
        }

        if (Client.Account == null) {
            if (CurScreen != ScreenPage.Recover) CurScreen = ScreenPage.Setup;
            return;
        }

        if (CurScreen == ScreenPage.Connecting || CurScreen == ScreenPage.Offline || CurScreen == ScreenPage.Banned || CurScreen == ScreenPage.Setup || CurScreen == ScreenPage.Recover) {
            CurScreen = ScreenPage.Inbox;
        }
    }

    internal void RefreshComputer()
    {
        var pc = GorillaComputer.instance;
        if (pc != null && pc.currentState == GorillaComputer.ComputerState.Messages && !InOfficialMail) pc.UpdateScreen();
    }

    public void HandleKey(GorillaComputer pc, GorillaKeyboardBindings k)
    {
        if (Busy) return;

        if (CurScreen == ScreenPage.Connecting || CurScreen == ScreenPage.Offline || CurScreen == ScreenPage.Banned || CurScreen == ScreenPage.Setup || CurScreen == ScreenPage.Recover || CurScreen == ScreenPage.Welcome)
            LoginScreen.Handle(this, pc, k);
        else if (CurScreen == ScreenPage.Inbox || CurScreen == ScreenPage.Friends || CurScreen == ScreenPage.FriendMenu || CurScreen == ScreenPage.AddOrRequests)
            FriendsScreen.Handle(this, pc, k);
        else if (CurScreen == ScreenPage.Chat)
            ChatScreen.Handle(this, k);
        else if (CurScreen == ScreenPage.ReportPlayer)
            ReportScreen.Handle(this, k);
        else if (CurScreen == ScreenPage.Settings || CurScreen == ScreenPage.Blocked)
            SettingsScreen.Handle(this, pc, k);
    }

    public string Render()
    {
        var sb = new StringBuilder();

        if (CurScreen == ScreenPage.Connecting || CurScreen == ScreenPage.Offline || CurScreen == ScreenPage.Banned || CurScreen == ScreenPage.Setup || CurScreen == ScreenPage.Recover || CurScreen == ScreenPage.Welcome)
            LoginScreen.Render(this, sb);
        else if (CurScreen == ScreenPage.Inbox || CurScreen == ScreenPage.Friends || CurScreen == ScreenPage.FriendMenu || CurScreen == ScreenPage.AddOrRequests)
            FriendsScreen.Render(this, sb);
        else if (CurScreen == ScreenPage.Chat)
            ChatScreen.Render(this, sb);
        else if (CurScreen == ScreenPage.ReportPlayer)
            ReportScreen.Render(this, sb);
        else if (CurScreen == ScreenPage.Settings || CurScreen == ScreenPage.Blocked)
            SettingsScreen.Render(this, sb);

        return sb.ToString();
    }

    internal async void RunBusy(string workNotice, string failNotice, Func<Task> job)
    {
        Busy = true;
        SetNotice(workNotice, false);
        RefreshComputer();

        try {
            await job();
        } catch (Exception ex) {
            Plugin.Instance?.Log.WriteException(ex);
            SetNotice(failNotice, true);
        } finally {
            Busy = false;
            SyncScreen();
            RefreshComputer();
        }
    }

    internal void GoTo(ScreenPage nextPage)
    {
        CurScreen = nextPage;
        Cursor = 0;
        Scroll = 0;
        Draft = "";
        Notice = null;
        ShowRecov = false;
    }

    internal void MoveCursor(int delta, int count)
    {
        if (count <= 0) { Cursor = 0; Scroll = 0; return; }
        Cursor = (Cursor + delta + count) % count;
        if (Cursor < Scroll) Scroll = Cursor;
        else if (Cursor >= Scroll + MaxListRows) Scroll = Cursor - MaxListRows + 1;
    }

    internal void ClampCursor(int count)
    {
        if (count <= 0) {
            Cursor = 0;
            Scroll = 0;
            return;
        }
        if (Cursor >= count) Cursor = count - 1;
        if (Cursor < 0) Cursor = 0;
        if (Scroll > Cursor) Scroll = Cursor;
        if (Scroll + MaxListRows <= Cursor) Scroll = Cursor - MaxListRows + 1;
    }

    internal void SetNotice(string msg, bool isErr) {
        Notice = msg;
        NoticeErr = isErr;
    }


    internal void DrawHeader(StringBuilder sb, string leftTitle, string rightLabel = "")
    {
        string l = CleanText(leftTitle);
        string r = CleanText(rightLabel);
        string full = string.IsNullOrEmpty(r) ? l : l + new string(' ', Math.Max(1, MaxCols - l.Length - r.Length)) + r;
        sb.AppendLine("<color=#FFFF00>" + Truncate(full, MaxCols) + "</color>");
    }

    internal void DrawNotice(StringBuilder sb)
    {
        if (string.IsNullOrEmpty(Notice)) {
            sb.AppendLine();
            return;
        }
        string hex = NoticeErr ? "#FF6B6B" : "#85FFA5";
        sb.AppendLine($"<color={hex}>{Truncate(CleanText(Notice), MaxCols)}</color>");
    }

    internal static string FriendStatus(FriendInfo fr)
    {
        if (!fr.Online) return "OFFLINE";
        if (!string.IsNullOrEmpty(fr.RoomCode)) return "ROOM:" + CleanText(fr.RoomCode);
        return fr.IsPrivate ? "PRIVATE" : "ONLINE";
    }

    internal static string CleanText(string? txt)
    {
        if (string.IsNullOrEmpty(txt)) return "";
        var cleanBuf = new StringBuilder(txt!.Length);
        foreach (char c in txt) {
            if (c >= ' ' && c <= '~' && c != '<' && c != '>') cleanBuf.Append(c);
        }
        return cleanBuf.ToString();
    }

    internal static string Truncate(string? txt, int max)
    {
        if (string.IsNullOrEmpty(txt)) return string.Empty;
        if (txt!.Length <= max) return txt;
        return txt.Substring(0, max);
    }

    internal static List<string> WrapText(string txt, int width)
    {
        var wrappedLines = new List<string>();
        if (string.IsNullOrEmpty(txt)) { wrappedLines.Add(""); return wrappedLines; }

        int pos = 0;
        while (pos < txt.Length)
        {
            if (txt.Length - pos <= width) {
                wrappedLines.Add(txt.Substring(pos));
                break;
            }
            int cut = txt.LastIndexOf(' ', pos + width - 1, width);
            if (cut <= pos) {
                wrappedLines.Add(txt.Substring(pos, width));
                pos += width;
            } else {
                wrappedLines.Add(txt.Substring(pos, cut - pos));
                pos = cut + 1;
            }
        }
        return wrappedLines;
    }
}
