#pragma once
#include <stdint.h>
#include <stdbool.h>
#ifdef __cplusplus
extern "C" {
#endif
typedef void (*RostokResultCallback)(const char *json);
void RostokPushEmg(int a1, int a2);
void RostokPushPattern(int gesture, float confidence);
void RostokHostBridge_Receive(const char *json);
void RostokRegisterResultCallback(RostokResultCallback callback);
char *RostokTakeCommand(void);
void RostokFreeString(char *text);
bool RostokPoll(int gestures, double *a, double *b, int64_t *sequence, double *timeMs, double *ageMs);
void RostokReturnResult(const char *json);
#ifdef __cplusplus
}
#endif
