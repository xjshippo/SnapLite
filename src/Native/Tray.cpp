#include <algorithm>

#include <windows.h>
#include <shlobj.h>
#include <strsafe.h>
#include <initializer_list>
#include "Preview.h"
#include "Hotkey.h"

namespace {
constexpr wchar_t runKey[] = L"Software\\Microsoft\\Windows\\CurrentVersion\\Run";
constexpr wchar_t title[] = L"轻截 SnapLite";
#ifdef SNAP_TEST
constexpr wchar_t instance[] = L"Local\\SnapLite.Test.83B7BC2A";
constexpr wchar_t className[] = L"SnapLite.Test";
#else
constexpr wchar_t instance[] = L"Local\\SnapLite.Tray.83B7BC2A";
constexpr wchar_t className[] = L"SnapLite.Tray";
#endif
enum { Reserve = WM_APP+1, Finish, Ready, Done, Saved, Error, Tray, SettingsWindow };
enum { Capture = 1, Settings, Folder, Startup, Quit };
constexpr int delay = 1, reload = 2, watchdog = 3;
WCHAR exe[MAX_PATH], worker[MAX_PATH], directory[MAX_PATH], startupPath[MAX_PATH+3];
HANDLE job, config, changes = INVALID_HANDLE_VALUE;
HWND host, settingsWindow;
UINT taskbar;
NOTIFYICONDATAW icon{};
Hotkey key;
Preview preview;
struct Child {
    HANDLE process = nullptr;
    DWORD id = 0;
    void reset() {
        if (process) CloseHandle(process);
        process = nullptr;
        id = 0;
    }
};
Child editor, settings, sync;
DWORD reservation;
bool dirty;
#ifdef SNAP_TEST
#include "../../tests/Metrics.h"
#endif

void notify(LPCWSTR message, bool warning = true) {
    icon.uFlags = NIF_INFO;
    icon.dwInfoFlags = warning ? NIIF_WARNING : NIIF_INFO;
    StringCchCopyW(icon.szInfoTitle,64,title);
    StringCchCopyNW(icon.szInfo,256,message,255);
    Shell_NotifyIconW(NIM_MODIFY,&icon);
}
void addIcon() {
    icon.uFlags = NIF_ICON | NIF_MESSAGE | NIF_TIP;
    if (!Shell_NotifyIconW(NIM_ADD,&icon)) Shell_NotifyIconW(NIM_MODIFY,&icon);
}

bool launch(Child &child, LPCWSTR mode, HANDLE image = nullptr, HANDLE ready = nullptr) {
    WCHAR args[1024];
    StringCchPrintfW(args,1024,L"\"%s\" %s %llu %llu %llu %llu",worker,mode,
                     (UINT_PTR)host,(UINT_PTR)config,(UINT_PTR)image,(UINT_PTR)ready);
    STARTUPINFOW si{};
    si.cb = sizeof(si);
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(worker,args,nullptr,nullptr,TRUE,CREATE_SUSPENDED,nullptr,directory,&si,&pi))
        return false;
    bool ok = AssignProcessToJobObject(job,pi.hProcess) && ResumeThread(pi.hThread) != DWORD(-1);
    CloseHandle(pi.hThread);
    if (!ok) {
        TerminateProcess(pi.hProcess,1);
        CloseHandle(pi.hProcess);
        return false;
    }
    child.process = pi.hProcess;
    child.id = pi.dwProcessId;
    AllowSetForegroundWindow(child.id);
    return true;
}

void syncConfig() {
    dirty = sync.process != nullptr;
    if (!dirty && !launch(sync,L"sync")) notify(L"无法加载配置，请检查 SnapLite.Editor.exe。");
}

void closePreview() {
    KillTimer(host,watchdog);
    preview.release();
}

struct StartupTask {
    Child child;
    HANDLE ready;
    static DWORD WINAPI run(void *context) {
        auto &task = *static_cast<StartupTask*>(context);
        return launch(task.child,L"capture",preview.mapping,task.ready);
    }
};

void capture() {
    KillTimer(host,delay);
    if (editor.process || preview.mapping) return;
#ifdef SNAP_TEST
    startMeasurement();
#endif
    if (!preview.prepare()) {
        closePreview();
        notify(L"无法捕获当前桌面。");
        return;
    }
    // Start the CLR while the UI thread enumerates windows and copies pixels.
    // The child cannot read the DIB until GdiFlush and the first native paint.
    SECURITY_ATTRIBUTES sa{sizeof(sa),nullptr,TRUE};
    StartupTask task{{},CreateEventW(&sa,TRUE,FALSE,nullptr)};
    HANDLE thread = task.ready ? CreateThread(nullptr,0,StartupTask::run,&task,0,nullptr) : nullptr;
    bool frozen = preview.freeze();
#ifdef SNAP_TEST
    measurePreview();
#endif
    if (thread) {
        WaitForSingleObject(thread,INFINITE);
        CloseHandle(thread);
    } else if (task.ready && frozen) {
        StartupTask::run(&task);
    }
    editor = task.child;
    SetHandleInformation(preview.mapping,HANDLE_FLAG_INHERIT,0);
    if (task.ready) {
        if (frozen) SetEvent(task.ready);
        CloseHandle(task.ready);
    }
    if (!frozen || !editor.process) {
        if (editor.process) {
            TerminateProcess(editor.process,1);
            editor.reset();
        }
        closePreview();
        notify(frozen ? L"无法启动 SnapLite.Editor.exe，请检查两个程序是否在同一目录。" : L"无法捕获当前桌面。");
    } else SetTimer(host,watchdog,10000,nullptr);
}

bool autostart() {
    WCHAR value[MAX_PATH+3]{};
    DWORD bytes = sizeof(value);
    return RegGetValueW(HKEY_CURRENT_USER,runKey,L"SnapLite",RRF_RT_REG_SZ,nullptr,value,&bytes)
        == ERROR_SUCCESS && !lstrcmpiW(value,startupPath);
}
void menu() {
    HMENU m = CreatePopupMenu();
    AppendMenuW(m,MF_STRING,Capture,L"立即截图");
    AppendMenuW(m,MF_SEPARATOR,0,nullptr);
    AppendMenuW(m,MF_STRING,Settings,L"设置…");
    AppendMenuW(m,MF_STRING,Folder,L"打开截图目录");
    AppendMenuW(m,MF_STRING | (autostart()? MF_CHECKED : 0),Startup,L"开机自启");
    AppendMenuW(m,MF_SEPARATOR,0,nullptr);
    AppendMenuW(m,MF_STRING,Quit,L"退出");
    POINT p;
    GetCursorPos(&p);
    SetForegroundWindow(host);
    int item = TrackPopupMenu(m,TPM_RETURNCMD|TPM_RIGHTBUTTON,p.x,p.y,0,host,nullptr);
    DestroyMenu(m);
    PostMessageW(host,WM_NULL,0,0);
    switch (item) {
    case Capture: SetTimer(host,delay,120,nullptr); break;
    case Settings:
        if (settings.process) {
            if (settingsWindow) SetForegroundWindow(settingsWindow);
        } else if (!launch(settings,L"settings")) notify(L"无法打开设置。");
        break;
    case Folder: {
        Child folder;
        if (!launch(folder,L"folder")) notify(L"无法打开截图目录。");
        folder.reset();
        break;
    }
    case Startup: {
        LONG status = autostart() ? RegDeleteKeyValueW(HKEY_CURRENT_USER,runKey,L"SnapLite") :
            RegSetKeyValueW(HKEY_CURRENT_USER,runKey,L"SnapLite",REG_SZ,startupPath,
                            DWORD((lstrlenW(startupPath)+1)*sizeof(WCHAR)));
        if (status != ERROR_SUCCESS) notify(L"无法修改开机自启。");
        break;
    }
    case Quit: PostQuitMessage(0); break;
    }
}

LRESULT CALLBACK proc(HWND hwnd, UINT msg, WPARAM w, LPARAM l) {
    if (msg == taskbar && taskbar) { addIcon(); return 0; }
    switch (msg) {
    case WM_CLOSE: PostQuitMessage(0); return 0;
    case Tray:
        if (l == WM_LBUTTONUP) SetTimer(hwnd,delay,120,nullptr);
        if (l == WM_RBUTTONUP) menu();
        return 0;
    case WM_TIMER:
        KillTimer(hwnd,w);
        if (w == delay) capture();
        if (w == reload) syncConfig();
        if (w == watchdog && preview.mapping) {
            if (editor.process) {
                TerminateProcess(editor.process,1);
                editor.reset();
            }
            closePreview();
            notify(L"截图编辑器启动超时。");
        }
        return 0;
    case WM_HOTKEY:
        if (int(w) == key.id && (!settingsWindow || GetForegroundWindow() != settingsWindow)) capture();
        return 0;
    case Reserve:
        if (!w || (w != settings.id && w != sync.id) || !key.reserve(UINT(l))) return 0;
        reservation = DWORD(w);
        return 1;
    case Finish:
        if (!w || reservation != w) return 0;
        key.finish(l != 0);
        reservation = 0;
        return 1;
    case SettingsWindow:
        if (w == settings.id && w) settingsWindow = HWND(l);
        return key.active;
    case Ready:
        if (!w || w != editor.id || !preview.mapping) return 0;
#ifdef SNAP_TEST
        measureReady();
#endif
        closePreview();
        return 1;
    case Done:
        if (w && w == editor.id) {
            closePreview();
            editor.reset(); // A pin may outlive its overlay. The job still owns it.
        }
        return 1;
    case Saved: notify(L"PNG 已保存到截图目录。",false); return 1;
    case Error:
        notify(l == 1 ? L"配置读取失败，保留原设置。" :
               l == 2 ? L"热键注册失败，请从托盘设置中更换组合键。" : L"截图编辑器启动失败。");
        return 1;
#ifdef SNAP_TEST
    case WM_APP+40: return key.active;
    case WM_APP+41: return startTest(int(l));
    case WM_APP+42: return metric(int(l));
#endif
    }
    return DefWindowProcW(hwnd,msg,w,l);
}

void run() {
    // Block on shell messages, config changes and child exits. No idle polling.
    for (;;) {
        HANDLE handles[4];
        DWORD count = 0;
        if (changes != INVALID_HANDLE_VALUE) handles[count++] = changes;
        for (auto child : {&editor,&sync,&settings})
            if (child->process) handles[count++] = child->process;
        DWORD i = MsgWaitForMultipleObjectsEx(count,handles,INFINITE,QS_ALLINPUT,MWMO_INPUTAVAILABLE);
        if (i == WAIT_FAILED) return;
        if (i < count) {
            HANDLE h = handles[i];
            if (h == changes) {
                if (!FindNextChangeNotification(changes)) {
                    FindCloseChangeNotification(changes);
                    changes = INVALID_HANDLE_VALUE;
                }
                SetTimer(host,reload,300,nullptr);
            }
            for (auto child : {&editor,&sync,&settings}) {
                if (h != child->process) continue;
                if (reservation == child->id) { key.finish(false); reservation = 0; }
                if (child == &settings) settingsWindow = nullptr;
                if (child == &editor) closePreview();
                child->reset();
                if (child == &sync && dirty) syncConfig();
            }
        }
        MSG msg;
        while (PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) {
            if (msg.message == WM_QUIT) return;
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }
}
} // namespace

int WINAPI wWinMain(HINSTANCE module,HINSTANCE,LPWSTR,int) {
    HANDLE mutex = CreateMutexW(nullptr,TRUE,instance);
    if (!mutex || GetLastError() == ERROR_ALREADY_EXISTS) {
        MessageBoxW(nullptr,L"轻截已在运行，可以从系统托盘打开设置。",title,MB_OK);
        return 1;
    }
    if (GetModuleFileNameW(nullptr,exe,MAX_PATH) >= MAX_PATH) return 1;
    StringCchCopyW(directory,MAX_PATH,exe);
    *wcsrchr(directory,L'\\') = 0;
    StringCchPrintfW(startupPath,MAX_PATH+3,L"\"%s\"",exe);
    if (FAILED(StringCchPrintfW(worker,MAX_PATH,L"%s\\SnapLite.Editor.exe",directory)) ||
        GetFileAttributesW(worker) == INVALID_FILE_ATTRIBUTES) {
        MessageBoxW(nullptr,L"请将 SnapLite.Editor.exe 与 SnapLite.exe 放在同一目录。",title,MB_ICONWARNING);
        return 1;
    }
    job = CreateJobObjectW(nullptr,nullptr);
    JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
    limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
    SECURITY_ATTRIBUTES sa{sizeof(sa),nullptr,TRUE};
    config = CreateFileMappingW(INVALID_HANDLE_VALUE,&sa,PAGE_READWRITE,0,131072,nullptr);
    if (!config || !job || !SetInformationJobObject(job,JobObjectExtendedLimitInformation,&limits,sizeof(limits))) return 1;

    WNDCLASSW cls{};
    cls.hInstance = module;
    cls.lpszClassName = className;
    cls.lpfnWndProc = proc;
    RegisterClassW(&cls);
    host = CreateWindowExW(WS_EX_TOOLWINDOW,className,title,WS_POPUP,0,0,0,0,nullptr,nullptr,module,nullptr);
    if (!host) return 1;
    key.owner = host;
    icon.cbSize = sizeof(icon);
    icon.hWnd = host;
    icon.uID = 1;
    icon.uCallbackMessage = Tray;
    icon.hIcon = LoadIconW(module,MAKEINTRESOURCEW(1));
    StringCchCopyW(icon.szTip,128,title);
    taskbar = RegisterWindowMessageW(L"TaskbarCreated");
    addIcon();
    WCHAR path[MAX_PATH]{};
#ifdef SNAP_TEST
    StringCchCopyW(path,MAX_PATH,directory);
#else
    if (SUCCEEDED(SHGetFolderPathW(nullptr,CSIDL_LOCAL_APPDATA,nullptr,0,path)))
        StringCchCatW(path,MAX_PATH,L"\\SnapLite");
#endif
    CreateDirectoryW(path,nullptr);
    changes = FindFirstChangeNotificationW(path,FALSE,FILE_NOTIFY_CHANGE_FILE_NAME |
                                          FILE_NOTIFY_CHANGE_LAST_WRITE | FILE_NOTIFY_CHANGE_SIZE);
    if (changes == INVALID_HANDLE_VALUE) notify(L"无法监视配置文件。");
    syncConfig();
    run();
    key.clear();
    Shell_NotifyIconW(NIM_DELETE,&icon);
    closePreview();
    if (changes != INVALID_HANDLE_VALUE) FindCloseChangeNotification(changes);
    CloseHandle(job);
    CloseHandle(config);
    DestroyWindow(host);
    CloseHandle(mutex);
    return 0;
}
