#pragma once
#include <stddef.h>
#include <stdint.h>
#if defined(_WIN32)
#define TSNET_MLIR_API __declspec(dllexport)
#else
#define TSNET_MLIR_API __attribute__((visibility("default")))
#endif
#ifdef __cplusplus
extern "C" {
#endif
typedef struct tsnet_mlir_session tsnet_mlir_session;
enum tsnet_mlir_status {
    TSNET_MLIR_OK = 0, TSNET_MLIR_INVALID_ARGUMENT = 1,
    TSNET_MLIR_PARSE_FAILED = 2, TSNET_MLIR_PIPELINE_FAILED = 3,
    TSNET_MLIR_VERIFY_FAILED = 4, TSNET_MLIR_EXCEPTION = 5,
    TSNET_MLIR_BUFFER_TOO_SMALL = 6, TSNET_MLIR_SNAPSHOT_FAILED = 7
};
TSNET_MLIR_API uint32_t tsnet_mlir_abi_version(void);
TSNET_MLIR_API tsnet_mlir_session *tsnet_mlir_create(void);
TSNET_MLIR_API void tsnet_mlir_destroy(tsnet_mlir_session *session);
// A run replaces the previous module. Failure clears output. Text is UTF-8,
// explicitly sized; embedded NUL is rejected rather than silently truncated.
TSNET_MLIR_API int tsnet_mlir_run(tsnet_mlir_session *session,
    const char *source, size_t source_size, const char *pipeline, size_t pipeline_size,
    int options); // bit 0: allow unregistered dialects; bit 1: skip textual output
// Materializes a structural snapshot only after a successful verified run.
TSNET_MLIR_API int tsnet_mlir_snapshot(tsnet_mlir_session *session);
// field=0: verified output; field=1: diagnostics; field=2: structural snapshot.
// Size excludes a terminator.
// Copies are session-owned snapshots; no native pointer escapes to the caller.
TSNET_MLIR_API int tsnet_mlir_copy(tsnet_mlir_session *session, int field,
    char *buffer, size_t capacity, size_t *required);
#ifdef __cplusplus
}
#endif
