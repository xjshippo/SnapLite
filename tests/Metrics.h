// Compiled exclusively into the isolated integration build.
LARGE_INTEGER startTime, frequency;
int firstPaint, readyTime;
void startMeasurement() {
    QueryPerformanceFrequency(&frequency);
    QueryPerformanceCounter(&startTime);
    firstPaint = readyTime = 0;
}
int elapsedMs() {
    LARGE_INTEGER now;
    QueryPerformanceCounter(&now);
    return int(1000 * (now.QuadPart - startTime.QuadPart) / frequency.QuadPart);
}
void measurePreview() { firstPaint = elapsedMs(); }
void measureReady() { readyTime = elapsedMs(); }

int metric(int field) {
    switch (field) {
    case 1: return firstPaint;
    case 2: return readyTime;
    case 3: return editor.id;
    case 4: return sync.id;
    default: return key.id;
    }
}
int startTest(int chord) {
    UINT original = key.active;
    if (!RegisterHotKey(host,9,HIWORD(chord),LOWORD(chord))) return 0;
    bool conflict = !key.reserve(chord);
    UnregisterHotKey(host,9);
    if (!conflict || key.active != original || !key.reserve(chord)) return 0;
    key.finish(false);
    if (key.active != original || !RegisterHotKey(host,9,HIWORD(chord),LOWORD(chord))) return 0;
    UnregisterHotKey(host,9);
    return 1;
}
