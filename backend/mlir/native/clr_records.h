#pragma once

#include "mlir/IR/BuiltinAttributes.h"
#include "mlir/IR/OpDefinition.h"
#include "mlir/IR/TypeSupport.h"

namespace tsnet {
struct RecordStorage final : mlir::TypeStorage {
    using KeyTy = mlir::DictionaryAttr;
    explicit RecordStorage(KeyTy fields) : fields(fields) {}
    bool operator==(const KeyTy &key) const { return fields == key; }
    static RecordStorage *construct(mlir::TypeStorageAllocator &allocator, const KeyTy &key) {
        return new (allocator.allocate<RecordStorage>()) RecordStorage(key);
    }
    KeyTy fields;
};

class ClrRecordType : public mlir::Type::TypeBase<ClrRecordType, mlir::Type, RecordStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_record";
    mlir::DictionaryAttr getFields() const { return getImpl()->fields; }
};
class ClrRecordListType : public mlir::Type::TypeBase<ClrRecordListType, mlir::Type, RecordStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordListType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_record_list";
    mlir::DictionaryAttr getFields() const { return getImpl()->fields; }
    ClrRecordType getElementType() const { return ClrRecordType::get(getContext(), getFields()); }
};

template<typename Concrete, template<typename> class Operands, template<typename> class Results>
using RecordOp = mlir::Op<Concrete, Operands, Results, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors>;

class ClrRecordCastOp : public RecordOp<ClrRecordCastOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordCastOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_cast"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};

class ClrRecordNewOp : public RecordOp<ClrRecordNewOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordNewOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_new"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordReadOp : public RecordOp<ClrRecordReadOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordReadOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_read"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { static const llvm::StringRef names[] = {"field"}; return names; }
    mlir::LogicalResult verify();
};
class ClrRecordWriteOp : public RecordOp<ClrRecordWriteOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordWriteOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_write"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return ClrRecordReadOp::getAttributeNames(); }
    mlir::LogicalResult verify();
};
class ClrRecordListNewOp : public RecordOp<ClrRecordListNewOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordListNewOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_list_new"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordListAppendOp : public RecordOp<ClrRecordListAppendOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordListAppendOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_list_append"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordListReadOp : public RecordOp<ClrRecordListReadOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordListReadOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_list_read"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordListCountOp : public RecordOp<ClrRecordListCountOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordListCountOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_list_count"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
}
