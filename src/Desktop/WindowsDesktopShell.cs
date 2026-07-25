using System.Runtime.InteropServices;
using Godot;

namespace DesktopBuddy.Desktop;

/// <summary>Windows-only finishing touches that Godot does not expose as window flags.</summary>
public static class WindowsDesktopShell
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExAppWindow = 0x00040000L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpFrameChanged = 0x0020;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr(nint hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr(nint hWnd, int nIndex, nint value);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    public static void SetTaskbarVisibility(bool visible)
    {
        if (!OperatingSystem.IsWindows()) return;
        var handle = DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (handle == 0) return;
        var hwnd = (nint)handle;
        var style = (long)GetWindowLongPtr(hwnd, GwlExStyle);
        style = visible ? (style | WsExAppWindow) & ~WsExToolWindow : (style | WsExToolWindow) & ~WsExAppWindow;
        _ = SetWindowLongPtr(hwnd, GwlExStyle, (nint)style);
        _ = SetWindowPos(hwnd, 0, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoZOrder | SwpFrameChanged);
    }
}

public static class DesktopWindowBootstrap
{
    /// <summary>Applies desktop-only flags before the desktop scene is entered.</summary>
    public static void Configure(Viewport viewport, Window window)
    {
        viewport.TransparentBg = true;
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Transparent, true);
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true);
        DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.AlwaysOnTop,
            !OS.GetCmdlineUserArgs().Contains("--no-always-on-top"));
        window.Unresizable = true;
        WindowsDesktopShell.SetTaskbarVisibility(false);
    }
}
