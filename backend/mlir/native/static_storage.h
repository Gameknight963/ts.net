#pragma once

#include "clr_records.h"

namespace tsnet {
template<typename Concrete, template<typename> class Operands, template<typename> class Results>
class StaticStorageOp : public RecordOp<Concrete, Operands, Results> {
public:
    using RecordOp<Concrete, Operands, Results>::RecordOp;
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"slot"};
        return names;
    }
    mlir::LogicalResult verify() {
        auto slot = this->getOperation()->template getAttrOfType<mlir::StringAttr>("slot");
        if (!slot || slot.getValue().empty())
            return this->emitOpError("requires a slot name");
        return mlir::success();
    }
};

class StaticResetOp : public StaticStorageOp<StaticResetOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::ZeroResults> {
public:
    using StaticStorageOp::StaticStorageOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StaticResetOp)
    static llvm::StringRef getOperationName() { return "tsnet.static_reset"; }
};
class StaticMarkOp : public StaticStorageOp<StaticMarkOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::ZeroResults> {
public:
    using StaticStorageOp::StaticStorageOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StaticMarkOp)
    static llvm::StringRef getOperationName() { return "tsnet.static_mark"; }
};
class StaticCheckOp : public StaticStorageOp<StaticCheckOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::ZeroResults> {
public:
    using StaticStorageOp::StaticStorageOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StaticCheckOp)
    static llvm::StringRef getOperationName() { return "tsnet.static_check"; }
};

class StaticInitializeOp : public StaticStorageOp<StaticInitializeOp, mlir::OpTrait::OneOperand, mlir::OpTrait::ZeroResults> {
public:
    using StaticStorageOp::StaticStorageOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StaticInitializeOp)
    static llvm::StringRef getOperationName() { return "tsnet.static_initialize"; }
};

class StaticWriteOp : public StaticStorageOp<StaticWriteOp, mlir::OpTrait::OneOperand, mlir::OpTrait::ZeroResults> {
public:
    using StaticStorageOp::StaticStorageOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StaticWriteOp)
    static llvm::StringRef getOperationName() { return "tsnet.static_write"; }
};

class StaticReadOp : public StaticStorageOp<StaticReadOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using StaticStorageOp::StaticStorageOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StaticReadOp)
    static llvm::StringRef getOperationName() { return "tsnet.static_read"; }
};
}
