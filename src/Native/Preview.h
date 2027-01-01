#pragma once
#include <windowsx.h>
#include <dwmapi.h>
#include <shellscalingapi.h>

// The first 64 KiB are shared metadata. Pixels are a top-down 32-bit DIB.
// See SharedFrame.cs for the corresponding field offsets.
struct FrameHeader {
    int x, y, width, height, count;
    int gesture; // 0 hover, 1 dragging, 2 released
    POINT start, end;
    int action; // 1 copy, 2 save, -1 cancel
    RECT windows[4090];
};
constexpr DWORD pixelOffset = 65536;
static_assert(sizeof(FrameHeader) <= pixelOffset && offsetof(FrameHeader, windows) == 44);

class Preview {
    HDC memory = nullptr;
    HBITMAP dib = nullptr;
    HGDIOBJ previous = nullptr;
    FrameHeader *frame = nullptr;
    HWND window = nullptr;

    static BOOL CALLBACK collect(HWND hwnd, LPARAM data) {
        auto &f = *reinterpret_cast<FrameHeader*>(data);
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd)) return TRUE;
        DWORD cloaked = 0;
        DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, &cloaked, sizeof(cloaked));
        if (cloaked) return TRUE;
        WCHAR name[256]{};
        GetClassNameW(hwnd, name, 256);
        for (auto ignore : {L"Progman", L"WorkerW", L"tooltips_class32", L"SysShadow", L"Windows.UI.Core.CoreWindow"})
            if (!lstrcmpW(name, ignore)) return TRUE;
        RECT r;
        if (FAILED(DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, &r, sizeof(r))) &&
            !GetWindowRect(hwnd, &r)) return TRUE;
        if (r.right - r.left > 1 && r.bottom - r.top > 1) f.windows[f.count++] = r;
        return f.count < 4090;
    }

    void lens(HDC dc, RECT area) {
        auto &f = *frame;
        POINT p = f.end;
        HMONITOR monitor = MonitorFromPoint({p.x+f.x,p.y+f.y},MONITOR_DEFAULTTONEAREST);
        MONITORINFO info{sizeof(info)};
        if (!GetMonitorInfoW(monitor,&info)) return;
        RECT room = info.rcMonitor;
        OffsetRect(&room,-f.x,-f.y);
        UINT dpi = 96, ydpi = 96;
        GetDpiForMonitor(monitor,MDT_EFFECTIVE_DPI,&dpi,&ydpi);
        auto s = [dpi](int v) { return MulDiv(v,dpi,96); };
        int w = s(184), h = s(148), gap = s(19), cell = s(8);
        int x = p.x + gap + w < room.right ? p.x + gap : p.x - gap - w;
        int y = p.y + gap + h < room.bottom ? p.y + gap : p.y - gap - h;
        int saved = SaveDC(dc);
        if (!saved) return;
        SetDCBrushColor(dc,RGB(25,35,48));
        SelectObject(dc,GetStockObject(DC_BRUSH));
        SelectObject(dc,GetStockObject(NULL_PEN));
        RoundRect(dc,x,y,x+w,y+h,s(18),s(18));
        int left = x+(w-19*cell)/2, top = y+s(10);
        SetStretchBltMode(dc,COLORONCOLOR);
        StretchBlt(dc,left,top,19*cell,9*cell,memory,p.x-9,p.y-4,19,9,SRCCOPY);
        RECT center{left+9*cell,top+4*cell,left+10*cell,top+5*cell};
        SetDCBrushColor(dc,RGB(0,213,172));
        FrameRect(dc,&center,(HBRUSH)GetStockObject(DC_BRUSH));
        COLORREF rgb = GetPixel(memory,p.x,p.y);
        int r = GetRValue(rgb), g = GetGValue(rgb), b = GetBValue(rgb);
        HFONT font = CreateFontW(-s(13),0,0,0,FW_NORMAL,0,0,0,DEFAULT_CHARSET,0,0,0,0,L"Segoe UI");
        SelectObject(dc,font);
        SetBkMode(dc,TRANSPARENT);
        SetTextColor(dc,RGB(246,249,252));
        WCHAR text[64];
        StringCchPrintfW(text,64,L"#%02X%02X%02X",r,g,b);
        TextOutW(dc,x+s(12),y+s(87),text,lstrlenW(text));
        StringCchPrintfW(text,64,L"RGB  %d, %d, %d",r,g,b);
        TextOutW(dc,x+s(12),y+s(105),text,lstrlenW(text));
        SetTextColor(dc,RGB(0,213,172));
        StringCchPrintfW(text,64,L"%ld × %ld px",area.right-area.left,area.bottom-area.top);
        TextOutW(dc,x+s(12),y+s(124),text,lstrlenW(text));
        RestoreDC(dc,saved);
        DeleteObject(font);
    }

    void paint(HDC dc) {
        auto &f = *frame;
        RECT area{};
        if (f.gesture && f.start.x != f.end.x && f.start.y != f.end.y) {
            area = {std::min(f.start.x,f.end.x), std::min(f.start.y,f.end.y),
                    std::max(f.start.x,f.end.x), std::max(f.start.y,f.end.y)};
        } else {
            POINT p = f.gesture ? f.start : f.end;
            p.x += f.x;
            p.y += f.y;
            MONITORINFO info{sizeof(info)};
            GetMonitorInfoW(MonitorFromPoint(p, MONITOR_DEFAULTTONEAREST), &info);
            area = info.rcMonitor;
            for (int i = 0; i < f.count; ++i)
                if (PtInRect(&f.windows[i], p)) { area = f.windows[i]; break; }
            OffsetRect(&area, -f.x, -f.y);
        }
        RECT bounds{0,0,f.width,f.height};
        IntersectRect(&area,&bounds,&area);
        BitBlt(dc, 0, 0, f.width, f.height, memory, 0, 0, SRCCOPY);
        // Match the editor's shade without modifying shared pixels.
        int state = SaveDC(dc);
        if (state) {
            ExcludeClipRect(dc, area.left, area.top, area.right, area.bottom);
            SetDCBrushColor(dc,RGB(4,10,20));
            RECT all{0,0,f.width,f.height};
            FillRect(dc,&all,(HBRUSH)GetStockObject(DC_BRUSH));
            AlphaBlend(dc,0,0,f.width,f.height,memory,0,0,f.width,f.height,
                       BLENDFUNCTION{AC_SRC_OVER,0,139,0});
            RestoreDC(dc,state);
        }
        SetDCBrushColor(dc, RGB(0, 213, 172));
        FrameRect(dc, &area, (HBRUSH)GetStockObject(DC_BRUSH));
        lens(dc,area);
    }

    static LRESULT CALLBACK proc(HWND hwnd, UINT msg, WPARAM w, LPARAM l) {
        auto self = reinterpret_cast<Preview*>(GetWindowLongPtrW(hwnd,GWLP_USERDATA));
        if (!self || !self->frame) return DefWindowProcW(hwnd,msg,w,l);
        auto &f = *self->frame;
        POINT p{GET_X_LPARAM(l), GET_Y_LPARAM(l)};
        switch (msg) {
        case WM_PAINT: {
            PAINTSTRUCT ps;
            HDC dc = BeginPaint(hwnd,&ps);
            self->paint(dc);
            EndPaint(hwnd,&ps);
            return 0;
        }
        case WM_DPICHANGED: return 0;
        case WM_CLOSE:
        case WM_DISPLAYCHANGE:
        case WM_RBUTTONDOWN:
            f.action = -1;
            ShowWindow(hwnd, SW_HIDE);
            return 0;
        case WM_KEYDOWN:
            if (w == VK_ESCAPE) SendMessageW(hwnd, WM_CLOSE, 0, 0);
            else if (f.gesture != 1) {
                if (w == VK_RETURN) f.action = 1;
                if (w == 'S' && GetKeyState(VK_CONTROL) < 0) f.action = 2;
            }
            return 0;
        case WM_LBUTTONDBLCLK:
            f.action = 1;
            return 0;
        case WM_LBUTTONDOWN:
            f.start = f.end = p;
            f.gesture = 1;
            SetCapture(hwnd);
            break;
        case WM_MOUSEMOVE:
            if (f.gesture == 2 || f.action) return 0;
            f.end = p;
            break;
        case WM_LBUTTONUP:
            if (f.gesture != 1) return 0;
            f.end = p;
            f.gesture = 2;
            ReleaseCapture();
            break;
        default: return DefWindowProcW(hwnd,msg,w,l);
        }
        InvalidateRect(hwnd,nullptr,FALSE);
        return 0;
    }

public:
    HANDLE mapping = nullptr;
    bool prepare() {
        int x = GetSystemMetrics(SM_XVIRTUALSCREEN), y = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int width = GetSystemMetrics(SM_CXVIRTUALSCREEN), height = GetSystemMetrics(SM_CYVIRTUALSCREEN);
        if (width <= 0 || height <= 0 || 4LL * width * height > INT_MAX) return false;
        SECURITY_ATTRIBUTES sa{sizeof(sa), nullptr, TRUE};
        mapping = CreateFileMappingW(INVALID_HANDLE_VALUE,&sa,PAGE_READWRITE,0,pixelOffset+4*width*height,nullptr);
        if (!mapping) return false;
        frame = (FrameHeader*)MapViewOfFile(mapping,FILE_MAP_WRITE,0,0,pixelOffset);
        if (!frame) return false;
        frame->x = x; frame->y = y; frame->width = width; frame->height = height;
        return true;
    }

    bool freeze() {
        int x = frame->x, y = frame->y, width = frame->width, height = frame->height;
        GetCursorPos(&frame->end);
        frame->end.x -= x; frame->end.y -= y;
        EnumWindows(collect,(LPARAM)frame);

        BITMAPINFO info{};
        info.bmiHeader = {sizeof(BITMAPINFOHEADER),width,-height,1,32,BI_RGB};
        void *pixels = nullptr;
        HDC screen = GetDC(nullptr);
        if (!screen) return false;
        memory = CreateCompatibleDC(screen);
        dib = CreateDIBSection(screen,&info,DIB_RGB_COLORS,&pixels,mapping,pixelOffset);
        if (memory && dib) previous = SelectObject(memory,dib);
        BOOL ok = previous && BitBlt(memory,0,0,width,height,screen,x,y,SRCCOPY | CAPTUREBLT);
        GdiFlush();
        ReleaseDC(nullptr,screen);
        if (!ok) return false;
        WNDCLASSW cls{};
        cls.hInstance = GetModuleHandleW(nullptr);
        cls.lpszClassName = L"SnapLite.Preview";
        cls.style = CS_DBLCLKS;
        cls.hCursor = LoadCursorW(nullptr,IDC_CROSS);
        cls.lpfnWndProc = proc;
        RegisterClassW(&cls);
        window = CreateWindowExW(WS_EX_TOPMOST|WS_EX_TOOLWINDOW,cls.lpszClassName,L"",WS_POPUP,
                                 x,y,width,height,nullptr,nullptr,cls.hInstance,nullptr);
        if (!window) return false;
        SetWindowLongPtrW(window,GWLP_USERDATA,(LONG_PTR)this);
        SetWindowPos(window, HWND_TOPMOST, x,y,width,height,SWP_SHOWWINDOW);
        SetForegroundWindow(window);
        UpdateWindow(window);
        return true;
    }

    void release() {
        if (window) DestroyWindow(window);
        if (previous) SelectObject(memory,previous);
        if (memory) DeleteDC(memory);
        if (dib) DeleteObject(dib);
        if (frame) UnmapViewOfFile(frame);
        if (mapping) CloseHandle(mapping);
        *this = Preview{};
    }
};
