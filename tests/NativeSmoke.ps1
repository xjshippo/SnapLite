$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class NativeSmoke {
    [DllImport("user32.dll")] public static extern IntPtr FindWindow(string cls, IntPtr title);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, int w, int l);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, int msg, int w, int l);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    public static void Drag(IntPtr preview) {
        // Match the preview PMv2 context so Windows preserves physical test coordinates.
        IntPtr old = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            SendMessage(preview,0x201,1,160*65536+120);
            SendMessage(preview,0x202,0,390*65536+480);
        } finally { SetThreadDpiAwarenessContext(old); }
    }
    private delegate bool Callback(IntPtr hwnd, IntPtr unused);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Callback f, IntPtr unused);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    public static IntPtr VisibleWindow(int process) {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr hwnd,IntPtr unused) {
            int id;
            GetWindowThreadProcessId(hwnd,out id);
            if(id == process && IsWindowVisible(hwnd)) {
                found = hwnd;
                return false;
            }
            return true;
        },IntPtr.Zero);
        return found;
    }
}
"@
function Wait-UntilTrue([scriptblock]$condition, [string]$label) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!(& $condition)) {
        if ($timer.ElapsedMilliseconds -gt 6000) { throw "Timed out waiting for $label" }
        Start-Sleep -Milliseconds 15
    }
}
function Read-TrayMetric([int]$index) {
    [NativeSmoke]::SendMessage($hwnd, 0x802a, 0, $index).ToInt32()
}
function Show-SnapMemory {
    Start-Sleep -Milliseconds 1200
    Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "Name LIKE 'SnapLite%'" |
        Select-Object Name,IDProcess,WorkingSetPrivate | Format-Table -AutoSize
}
$dir = Join-Path $PSScriptRoot '..\obj\integration'
$file = Join-Path $dir 'config.json'
Set-Content -LiteralPath $file -Encoding UTF8 -Value '{"hotkey":"Ctrl+Alt+Shift+F22"}'
$p = Start-Process -WindowStyle Hidden -FilePath "$dir\SnapLite.exe" -PassThru
$hwnd = [IntPtr]::Zero
try {
    Wait-UntilTrue { [NativeSmoke]::FindWindow('SnapLite.Test',[IntPtr]::Zero) -ne [IntPtr]::Zero } 'tray'
    $target = [NativeSmoke]::FindWindow('SnapLite.Test',[IntPtr]::Zero)
    $owner = 0
    [void][NativeSmoke]::GetWindowThreadProcessId($target,[ref]$owner)
    if ($owner -ne $p.Id) { throw 'Another integration test is already running.' }
    $hwnd = $target
    Wait-UntilTrue { [NativeSmoke]::SendMessage($hwnd,0x8028,0,0).ToInt32() -eq 0x70085 } 'initial binding'
    if (![NativeSmoke]::SendMessage($hwnd,0x8029,0,0x70086).ToInt32()) { throw 'Hotkey rollback failed' }
    Set-Content -LiteralPath "$file.tmp" -Encoding UTF8 -Value '{"hotkey":"Ctrl+Alt+Shift+F23"}'
    [IO.File]::Replace("$file.tmp",$file,"$file.bak")
    Wait-UntilTrue { [NativeSmoke]::SendMessage($hwnd,0x8028,0,0).ToInt32() -eq 0x70086 } 'atomic replace'
    Set-Content -LiteralPath $file -Encoding UTF8 -Value '{"hotkey":"Ctrl+Alt+Shift+F22"}'
    Wait-UntilTrue { [NativeSmoke]::SendMessage($hwnd,0x8028,0,0).ToInt32() -eq 0x70085 } 'config edit'
    Wait-UntilTrue { (Read-TrayMetric 4) -eq 0 } 'config helper exit'
    Write-Host "OK  native binding, rollback and live reload. Test tray PID $($p.Id)"
    Show-SnapMemory
    foreach ($i in 1..6) {
        $id = Read-TrayMetric 0
        [void][NativeSmoke]::SendMessage($hwnd,0x312,$id,0x850007)
        $editor = Read-TrayMetric 3
        if (!$editor) { throw 'Editor did not launch' }
        $child = Get-Process -Id $editor
        [void]$child.Handle
        Wait-UntilTrue { (Read-TrayMetric 2) -gt 0 } 'shared frame and editor'
        Write-Host "Preview $(Read-TrayMetric 1) ms, editor $(Read-TrayMetric 2) ms"
        $overlay = [NativeSmoke]::VisibleWindow($editor)
        if (!$overlay.ToInt64()) { throw 'No overlay found' }
        [void][NativeSmoke]::PostMessage($overlay,0x10,0,0)
        if (!$child.WaitForExit(3000)) { throw 'Editor did not exit' }
        Wait-UntilTrue { (Read-TrayMetric 3) -eq 0 } 'session cleanup'
    }
    foreach ($action in 'escape','pin') {
        [void][NativeSmoke]::SendMessage($hwnd,0x312,$id,0x850007)
        $editor = Read-TrayMetric 3
        $preview = [NativeSmoke]::FindWindow('SnapLite.Preview',[IntPtr]::Zero)
        $owner = 0
        [void][NativeSmoke]::GetWindowThreadProcessId($preview,[ref]$owner)
        if ($owner -ne $p.Id) { throw 'Missing native preview' }
        $child = Get-Process -Id $editor
        [void]$child.Handle
        if ($action -eq 'escape') {
            [void][NativeSmoke]::SendMessage($preview,0x100,27,0)
        } else {
            [NativeSmoke]::Drag($preview)
            Wait-UntilTrue { (Read-TrayMetric 2) -gt 0 } 'editor'
            $overlay = [NativeSmoke]::VisibleWindow($editor)
            $result = [NativeSmoke]::SendMessage($overlay,0x8030,0,0).ToInt32()
            if ($result -ne 1) {throw "Result $result hwnd $overlay"}
            Wait-UntilTrue { (Read-TrayMetric 3) -eq 0 } 'detached pin'
            Wait-UntilTrue { [NativeSmoke]::VisibleWindow($editor).ToInt64() -ne 0 } 'visible pin'
            [void][NativeSmoke]::PostMessage([NativeSmoke]::VisibleWindow($editor),0x10,0,0)
        }
        if (!$child.WaitForExit(3000) -or $child.ExitCode -ne 0) { throw "Failed $action cleanup, exited $($child.HasExited) code $($child.ExitCode)" }
        Wait-UntilTrue { (Read-TrayMetric 3) -eq 0 } 'cleanup'
    }
    Write-Host 'OK  early Esc, drag handoff and independent pin'
    Show-SnapMemory
    Write-Host 'PASS native integration'
}
finally {
    if ($hwnd -ne [IntPtr]::Zero) {
        [void][NativeSmoke]::PostMessage($hwnd,0x10,0,0)
        if (!$p.WaitForExit(3000)) { throw 'Tray did not exit' }
    }
}
