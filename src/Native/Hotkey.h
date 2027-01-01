#pragma once
// Reserve a spare ID until the settings worker commits its atomic file write.
struct Hotkey {
    HWND owner = nullptr;
    UINT active = 0, pending = 0;
    int id = 1;
    int spare() const { return 3 - id; }

    bool reserve(UINT chord) {
        if (!chord || pending) return false;
        if (chord != active && !RegisterHotKey(owner,spare(),HIWORD(chord)|MOD_NOREPEAT,LOWORD(chord)))
            return false;
        pending = chord;
        return true;
    }
    void finish(bool commit) {
        if (pending && pending != active) {
            if (commit) {
                if (active) UnregisterHotKey(owner,id);
                id = spare();
                active = pending;
            } else UnregisterHotKey(owner,spare());
        }
        pending = 0;
    }
    void clear() {
        finish(false);
        if (active) UnregisterHotKey(owner,id);
    }
};
