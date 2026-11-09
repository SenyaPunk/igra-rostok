#import <Foundation/Foundation.h>
#include "RostokHost.h"
#include <mutex>
#include <string>
#include <cmath>
#include <cstring>
#include <cstdlib>

static std::mutex gate;
struct Sample { double a = 0, b = 0; int64_t seq = 0; double time = 0; };
static Sample emg, pattern;
static std::string command;
static RostokResultCallback callback = nullptr;
extern "C" {
void RostokPushEmg(int a1, int a2) {
    std::lock_guard<std::mutex> lock(gate);
    emg.a = MAX(0, MIN(255, a1)); emg.b = MAX(0, MIN(255, a2));
    ++emg.seq; emg.time = NSProcessInfo.processInfo.systemUptime * 1000.0;
}
void RostokPushPattern(int gesture, float confidence) {
    if (gesture < 0 || gesture > 6 || !std::isfinite(confidence)) return;
    std::lock_guard<std::mutex> lock(gate);
    pattern.a = gesture; pattern.b = MAX(0, MIN(1, confidence));
    ++pattern.seq; pattern.time = NSProcessInfo.processInfo.systemUptime * 1000.0;
}
void RostokHostBridge_Receive(const char *json) {
    std::lock_guard<std::mutex> lock(gate); command = json ? json : "";
}
char *RostokTakeCommand() {
    std::lock_guard<std::mutex> lock(gate);
    if (command.empty()) return nullptr;
    char *result = strdup(command.c_str()); command.clear(); return result;
}
void RostokFreeString(char *text) { free(text); }
bool RostokPoll(int gestures, double *a, double *b, int64_t *seq, double *timeMs, double *ageMs) {
    std::lock_guard<std::mutex> lock(gate); const Sample &s = gestures ? pattern : emg;
    *a = s.a; *b = s.b; *seq = s.seq; *timeMs = s.time; *ageMs = NSProcessInfo.processInfo.systemUptime * 1000.0 - s.time; return s.seq > 0;
}
void RostokRegisterResultCallback(RostokResultCallback fn) { std::lock_guard<std::mutex> lock(gate); callback = fn; }
void RostokReturnResult(const char *json) {
    RostokResultCallback fn; { std::lock_guard<std::mutex> lock(gate); fn = callback; }
    if (fn) fn(json); // Pointer is valid for this call; host copies before returning.
}
}
