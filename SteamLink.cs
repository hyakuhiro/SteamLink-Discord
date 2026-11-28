using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

internal static class SteamStoreLink
{
    private const string DiscordGameUrl = "https://steam-store-link.convivialbiscuit5.chatgpt.site/game/";

    private static readonly Regex StoreUrl = new Regex(
        @"\Ahttps?://store\.steampowered\.com/(?:agecheck/)?app/([0-9]{1,10})(?:/[^/\\\s?#<>]*)?/?(?:\?[^\s#<>]*)?(?:\#[^\s<>]*)?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MarkdownLink = new Regex(@"\A\[[^\]\r\n]*\]\(([^\r\n]+)\)\z");

    internal static string ToDiscordUrl(string text)
    {
        if (text == null || text.Length > 8192)
            return null;

        text = text.Trim();

        Match markdown = MarkdownLink.Match(text);
        if (markdown.Success)
            text = markdown.Groups[1].Value.Trim();

        if (text.StartsWith("<", StringComparison.Ordinal) && text.EndsWith(">", StringComparison.Ordinal))
            text = text.Substring(1, text.Length - 2);

        Match match = StoreUrl.Match(text);
        uint appId;
        if (!match.Success || !uint.TryParse(match.Groups[1].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out appId) || appId == 0)
            return null;

        return DiscordGameUrl + appId.ToString(CultureInfo.InvariantCulture);
    }
}

internal enum ClipboardResult
{
    Ignored,
    Converted,
    Busy,
    WriteFailed
}

internal static class ClipboardAccess
{
    internal const int UpdateMessage = 0x031D;
    private const uint UnicodeText = 13;
    private const uint MovableMemory = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool AddClipboardFormatListener(IntPtr window);

    [DllImport("user32.dll")]
    internal static extern bool RemoveClipboardFormatListener(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("user32.dll")]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    private static extern IntPtr SetClipboardData(uint format, IntPtr memory);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalFree(IntPtr memory);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr memory);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr memory);

    [DllImport("kernel32.dll")]
    private static extern UIntPtr GlobalSize(IntPtr memory);

    internal static ClipboardResult ConvertToDiscordUrl(IntPtr window)
    {
        if (!OpenClipboard(window))
            return ClipboardResult.Busy;

        try
        {
            // Keep the clipboard locked from the read to the optional write.
            // A newer copy from another process cannot be overwritten in between.
            string replacement = SteamStoreLink.ToDiscordUrl(ReadText());
            if (replacement == null)
                return ClipboardResult.Ignored;

            return WriteText(replacement) ? ClipboardResult.Converted : ClipboardResult.WriteFailed;
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static string ReadText()
    {
        IntPtr memory = GetClipboardData(UnicodeText);
        if (memory == IntPtr.Zero)
            return null;

        IntPtr data = GlobalLock(memory);
        if (data == IntPtr.Zero)
            return null;

        try
        {
            int length = (int)Math.Min(GlobalSize(memory).ToUInt64() / 2, 8193UL);
            for (int i = 0; i < length; i++)
            {
                if (Marshal.ReadInt16(data, i * 2) == 0)
                    return Marshal.PtrToStringUni(data, i);
            }
            return null;
        }
        finally
        {
            GlobalUnlock(memory);
        }
    }

    private static bool WriteText(string text)
    {
        byte[] bytes = Encoding.Unicode.GetBytes(text + '\0');
        IntPtr memory = GlobalAlloc(MovableMemory, (UIntPtr)bytes.Length);
        if (memory == IntPtr.Zero)
            return false;

        try
        {
            IntPtr buffer = GlobalLock(memory);
            if (buffer == IntPtr.Zero)
                return false;

            try
            {
                Marshal.Copy(bytes, 0, buffer, bytes.Length);
            }
            finally
            {
                GlobalUnlock(memory);
            }

            if (!EmptyClipboard() || SetClipboardData(UnicodeText, memory) == IntPtr.Zero)
                return false;

            // Windows owns the allocation after SetClipboardData succeeds.
            memory = IntPtr.Zero;
            return true;
        }
        finally
        {
            if (memory != IntPtr.Zero)
                GlobalFree(memory);
        }
    }
}

internal sealed class ClipboardListener : NativeWindow, IDisposable
{
    private static readonly IntPtr MessageOnlyWindow = new IntPtr(-3);
    private readonly Action clipboardChanged;

    internal ClipboardListener(Action clipboardChanged)
    {
        this.clipboardChanged = clipboardChanged;
        CreateHandle(new CreateParams { Parent = MessageOnlyWindow });
        if (ClipboardAccess.AddClipboardFormatListener(Handle))
            return;

        int error = Marshal.GetLastWin32Error();
        DestroyHandle();
        throw new Win32Exception(error, "クリップボードの監視を開始できませんでした。");
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == ClipboardAccess.UpdateMessage)
        {
            clipboardChanged();
            return;
        }

        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (Handle == IntPtr.Zero)
            return;

        ClipboardAccess.RemoveClipboardFormatListener(Handle);
        DestroyHandle();
    }
}

internal sealed class DiscordTrayApplication : ApplicationContext
{
    internal const string AppName = "Discord用Steamリンク変換";
    private const int RetryCount = 8;
    private readonly ClipboardListener listener;
    private readonly NotifyIcon trayIcon;
    private readonly ContextMenuStrip menu;
    private readonly Timer retry = new Timer { Interval = 75 };
    private readonly string trayTitle;
    private int retriesLeft;

    internal DiscordTrayApplication(Icon icon)
    {
        listener = new ClipboardListener(OnClipboardChanged);
        menu = new ContextMenuStrip();
        menu.Items.Add("終了", null, delegate { ExitThread(); });
        trayTitle = StartupRegistration.TryRegisterForCurrentUser(Application.ExecutablePath)
            ? AppName
            : AppName + "（自動起動の登録に失敗）";
        trayIcon = new NotifyIcon
        {
            Icon = icon,
            Text = trayTitle,
            ContextMenuStrip = menu,
            Visible = true
        };

        retry.Tick += delegate { ConvertClipboard(); };
        OnClipboardChanged();
    }

    private void OnClipboardChanged()
    {
        retriesLeft = RetryCount;
        ConvertClipboard();
    }

    private void ConvertClipboard()
    {
        ClipboardResult result = ClipboardAccess.ConvertToDiscordUrl(listener.Handle);
        if (result == ClipboardResult.Busy && retriesLeft > 0)
        {
            retriesLeft--;
            retry.Start();
            return;
        }

        retry.Stop();
        switch (result)
        {
            case ClipboardResult.Converted:
                trayIcon.Text = trayTitle + "（変換済み）";
                break;
            case ClipboardResult.WriteFailed:
                trayIcon.Text = trayTitle + "（書き込みに失敗）";
                break;
            case ClipboardResult.Busy:
                trayIcon.Text = trayTitle + "（クリップボード使用中）";
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            retry.Stop();
            listener.Dispose();
            trayIcon.Dispose();
            menu.Dispose();
            retry.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal static class Program
{
    private const string InstanceName = @"Local\SteamLink-Discord-Tray-567360a6";

    [STAThread]
    private static void Main()
    {
        bool firstInstance;
        using (var instance = new Mutex(false, InstanceName, out firstInstance))
        {
            if (!firstInstance)
                return;

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (Icon icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath))
                using (var app = new DiscordTrayApplication(icon ?? SystemIcons.Application))
                    Application.Run(app);
            }
            catch (Win32Exception error)
            {
                MessageBox.Show(error.Message, DiscordTrayApplication.AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
