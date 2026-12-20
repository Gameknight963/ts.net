#include "bridge.h"
#include "snapshot.h"
#include "tsnet_dialect.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/ControlFlow/IR/ControlFlowOps.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/Dialect/Func/Extensions/InlinerExtension.h"
#include "mlir/Dialect/MemRef/IR/MemRef.h"
#include "mlir/Dialect/UB/IR/UBOps.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/Diagnostics.h"
#include "mlir/IR/Verifier.h"
#include "mlir/Parser/Parser.h"
#include "mlir/Pass/PassManager.h"
#include "mlir/Pass/PassRegistry.h"
#include "mlir/Transforms/Passes.h"
#include "llvm/Config/llvm-config.h"
#include "llvm/Support/raw_ostream.h"
#include <cstring>
#include <mutex>
#include <string>

static_assert(LLVM_VERSION_MAJOR == 19 && LLVM_VERSION_MINOR == 1 &&
              LLVM_VERSION_PATCH == 7, "The bridge requires LLVM/MLIR 19.1.7");

void registerGuardedLoopReads();
void registerGuardedLoopStores();
void registerGuardedByteReads();
void registerProveByteIndices();
void registerNarrowCharacterIndices();
void registerFoldUint32BitwiseReads();
void registerNarrowIntegerQuotients();
void registerForwardByteCopies();
void registerBytePrefixes();
void registerRegExpMatchViews();
void registerIntegerResults();
void registerConstantCaptureArguments();
void registerRemoveScalarRepacks();
void registerDropUnusedStringProofs();
void registerIncrementNumberIndices();
void registerMoveNumberIndices();
void registerScalarSpreads();
void registerScalarRecords();
void registerInlineTyped();
void registerStringScans();
void registerReuseStaticReads();

struct tsnet_mlir_session {
    mlir::MLIRContext context{mlir::MLIRContext::Threading::DISABLED};
    mlir::OwningOpRef<mlir::ModuleOp> module;
    std::string output, diagnostics, snapshot;
    bool verified = false;
    tsnet_mlir_session() {
        mlir::DialectRegistry registry;
        registry.insert<tsnet::Dialect, mlir::arith::ArithDialect, mlir::cf::ControlFlowDialect,
            mlir::func::FuncDialect, mlir::memref::MemRefDialect, mlir::ub::UBDialect>();
        mlir::func::registerInlinerExtension(registry);
        context.appendDialectRegistry(registry);
    }
};

uint32_t tsnet_mlir_abi_version(void) { return 32; }

tsnet_mlir_session *tsnet_mlir_create(void) {
    try {
        static std::once_flag registered;
        std::call_once(registered, [] {
            mlir::registerInliner(); mlir::registerSROA(); mlir::registerMem2Reg();
            mlir::registerCanonicalizer(); mlir::registerCSE(); mlir::registerSymbolDCE();
            mlir::registerSCCP();
            registerGuardedLoopReads();
            registerGuardedLoopStores();
            registerGuardedByteReads();
            registerProveByteIndices();
            registerNarrowCharacterIndices();
            registerFoldUint32BitwiseReads();
            registerNarrowIntegerQuotients();
            registerForwardByteCopies();
            registerBytePrefixes();
            registerRegExpMatchViews();
            registerIntegerResults();
            registerConstantCaptureArguments();
            registerRemoveScalarRepacks();
            registerDropUnusedStringProofs();
            registerIncrementNumberIndices();
            registerMoveNumberIndices();
            registerScalarSpreads();
            registerScalarRecords();
            registerInlineTyped();
            registerStringScans();
            registerReuseStaticReads();
        });
        return new tsnet_mlir_session();
    } catch (...) { return nullptr; }
}

void tsnet_mlir_destroy(tsnet_mlir_session *session) {
    try { delete session; } catch (...) { /* Never unwind into managed code. */ }
}

int tsnet_mlir_run(tsnet_mlir_session *s, const char *source, size_t source_size,
    const char *pipeline, size_t pipeline_size, int options) {
    if (!s) return TSNET_MLIR_INVALID_ARGUMENT;
    try {
        s->verified = false; s->module = nullptr;
        s->output.clear(); s->diagnostics.clear(); s->snapshot.clear();
        if (!source || !pipeline || (options & ~3) ||
            std::memchr(source, 0, source_size) || std::memchr(pipeline, 0, pipeline_size)) {
            s->diagnostics = "Invalid bridge argument (including embedded NUL).";
            return TSNET_MLIR_INVALID_ARGUMENT;
        }
        mlir::ScopedDiagnosticHandler handler(&s->context, [&](mlir::Diagnostic &diag) {
            llvm::raw_string_ostream stream(s->diagnostics);
            diag.getLocation().print(stream); stream << ": ";
            diag.print(stream); stream << '\n'; return mlir::success();
        });
        s->context.allowUnregisteredDialects((options & 1) != 0);
        // The parser expects a sentinel beyond its StringRef. The public ABI
        // accepts sized buffers whose next byte need not be accessible or NUL.
        std::string owned_source(source, source_size);
        s->module = mlir::parseSourceString<mlir::ModuleOp>(
            llvm::StringRef(owned_source), &s->context);
        if (!s->module) return TSNET_MLIR_PARSE_FAILED;
        if (mlir::failed(mlir::verify(*s->module))) return TSNET_MLIR_VERIFY_FAILED;
        llvm::raw_string_ostream errors(s->diagnostics);
        auto parsed = mlir::parsePassPipeline(llvm::StringRef(pipeline, pipeline_size), errors);
        if (mlir::failed(parsed))
            return TSNET_MLIR_PIPELINE_FAILED;
        if (parsed->getOpAnchorName() != "builtin.module") {
            errors << "The pass pipeline must be rooted at builtin.module.\n";
            return TSNET_MLIR_PIPELINE_FAILED;
        }
        mlir::PassManager manager(&s->context, "builtin.module");
        static_cast<mlir::OpPassManager &>(manager) = std::move(*parsed);
        manager.enableVerifier(true);
        if (mlir::failed(manager.run(*s->module))) return TSNET_MLIR_PIPELINE_FAILED;
        if (mlir::failed(mlir::verify(*s->module))) return TSNET_MLIR_VERIFY_FAILED;
        if (!(options & 2)) {
            llvm::raw_string_ostream output(s->output);
            s->module->print(output); output << '\n';
        }
        s->verified = true;
        return TSNET_MLIR_OK;
    } catch (...) {
        // In particular, never expose partly printed output after an exception.
        s->output.clear();
        return TSNET_MLIR_EXCEPTION;
    }
}

int tsnet_mlir_snapshot(tsnet_mlir_session *s) {
    if (!s) return TSNET_MLIR_INVALID_ARGUMENT;
    try {
        s->snapshot.clear();
        if (!s->verified) return TSNET_MLIR_INVALID_ARGUMENT;
        s->snapshot = tsnetSnapshot(*s->module);
        return TSNET_MLIR_OK;
    } catch (const std::exception &error) {
        s->snapshot.clear();
        try { s->diagnostics = error.what(); } catch (...) { }
        return TSNET_MLIR_SNAPSHOT_FAILED;
    } catch (...) {
        s->snapshot.clear();
        return TSNET_MLIR_EXCEPTION;
    }
}

int tsnet_mlir_copy(tsnet_mlir_session *s, int field, char *buffer,
    size_t capacity, size_t *required) {
    try {
        if (!s || !required || (field < 0 || field > 2) || (!buffer && capacity))
            return TSNET_MLIR_INVALID_ARGUMENT;
        const auto &text = field == 0 ? s->output : field == 1 ? s->diagnostics : s->snapshot;
        *required = text.size();
        if (capacity < text.size()) return TSNET_MLIR_BUFFER_TOO_SMALL;
        if (!text.empty()) std::memcpy(buffer, text.data(), text.size());
        return TSNET_MLIR_OK;
    } catch (...) { return TSNET_MLIR_EXCEPTION; }
}
