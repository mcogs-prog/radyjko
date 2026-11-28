using System;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace RADYJKO;

public class GlobalHotkeys : IDisposable
{
    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private IntPtr _hwnd;
    private HwndSource? _source;
    public Action? OnPlayPause;
    public Action? OnNextStation;
    public Action? OnPrevStation;
    public Action<int>? OnPresetStation;

    public void Register(System.Windows.Window window)
    {
        _hwnd = new WindowInteropHelper(window).EnsureHandle();
        _source = HwndSource.FromHwnd(_hwnd);
        _source.AddHook(HwndHook);
        // Modifier 3 = MOD_ALT (1) | MOD_CONTROL (2)
        RegisterHotKey(_hwnd, 9001, 3, 0x20); // Ctrl+Alt+Space
        RegisterHotKey(_hwnd, 9002, 3, 0x27); // Ctrl+Alt+Right
        RegisterHotKey(_hwnd, 9003, 3, 0x25); // Ctrl+Alt+Left
        RegisterHotKey(_hwnd, 9011, 3, 0x31); // Ctrl+Alt+1
        RegisterHotKey(_hwnd, 9012, 3, 0x32); // Ctrl+Alt+2
        RegisterHotKey(_hwnd, 9013, 3, 0x33); // Ctrl+Alt+3
        RegisterHotKey(_hwnd, 9014, 3, 0x34); // Ctrl+Alt+4
        RegisterHotKey(_hwnd, 9015, 3, 0x35); // Ctrl+Alt+5
    }

    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0312)
        {
            int id = wParam.ToInt32();
            if (id == 9001) { OnPlayPause?.Invoke(); handled = true; }
            else if (id == 9002) { OnNextStation?.Invoke(); handled = true; }
            else if (id == 9003) { OnPrevStation?.Invoke(); handled = true; }
            else if (id >= 9011 && id <= 9015) { OnPresetStation?.Invoke(id - 9011); handled = true; }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, 9001);
            UnregisterHotKey(_hwnd, 9002);
            UnregisterHotKey(_hwnd, 9003);
            for (int id = 9011; id <= 9015; id++) UnregisterHotKey(_hwnd, id);
        }
        _source?.RemoveHook(HwndHook);
    }
}
