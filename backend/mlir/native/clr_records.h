#pragma once

#include "mlir/IR/BuiltinAttributes.h"
#include "mlir/IR/BuiltinTypes.h"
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

struct ClassStorage final : mlir::TypeStorage {
    using KeyTy = mlir::StringAttr;
    explicit ClassStorage(KeyTy name) : name(name) {}
    bool operator==(const KeyTy &key) const { return name == key; }
    static ClassStorage *construct(mlir::TypeStorageAllocator &allocator, const KeyTy &key) {
        return new (allocator.allocate<ClassStorage>()) ClassStorage(key);
    }
    KeyTy name;
};

class ClrClassType : public mlir::Type::TypeBase<ClrClassType, mlir::Type, ClassStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrClassType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_class";
    mlir::StringAttr getClassName() const { return getImpl()->name; }
};

inline constexpr llvm::StringLiteral classLayoutsAttr = "tsnet.class_layouts";
inline constexpr llvm::StringLiteral classListBasesAttr = "tsnet.class_list_bases";

class ErrorType : public mlir::Type::TypeBase<ErrorType, mlir::Type, RecordStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ErrorType)
    static constexpr llvm::StringLiteral name = "tsnet.error";
    mlir::DictionaryAttr getFields() const { return getImpl()->fields; }
    bool hasOwnFields() const { return !getFields().empty(); }
};

class ErrorNewOp : public mlir::Op<ErrorNewOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ErrorNewOp)
    static llvm::StringRef getOperationName() { return "tsnet.error_new"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};

class ErrorBaseOp : public mlir::Op<ErrorBaseOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ErrorBaseOp)
    static llvm::StringRef getOperationName() { return "tsnet.error_base"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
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
class RecordListResultType : public mlir::Type::TypeBase<RecordListResultType, mlir::Type, RecordStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RecordListResultType)
    static constexpr llvm::StringLiteral name = "tsnet.record_list_result";
    mlir::DictionaryAttr getFields() const { return getImpl()->fields; }
    ClrRecordListType getListType() const { return ClrRecordListType::get(getContext(), getFields()); }
};
struct ClrListStorage final : mlir::TypeStorage {
    using KeyTy = mlir::Type;
    explicit ClrListStorage(KeyTy element) : element(element) {}
    bool operator==(const KeyTy &key) const { return element == key; }
    static ClrListStorage *construct(mlir::TypeStorageAllocator &allocator, const KeyTy &key) {
        return new (allocator.allocate<ClrListStorage>()) ClrListStorage(key);
    }
    KeyTy element;
};
class ClrRecordMapType : public mlir::Type::TypeBase<ClrRecordMapType, mlir::Type, RecordStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordMapType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_record_map";
    mlir::DictionaryAttr getFields() const { return getImpl()->fields; }
    ClrRecordType getElementType() const { return ClrRecordType::get(getContext(), getFields()); }
};
class ClrNumericRecordMapType : public mlir::Type::TypeBase<ClrNumericRecordMapType, mlir::Type, RecordStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumericRecordMapType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_numeric_record_map";
    mlir::DictionaryAttr getFields() const { return getImpl()->fields; }
    ClrRecordType getElementType() const { return ClrRecordType::get(getContext(), getFields()); }
};
class ClrOrderedRecordMapType : public mlir::Type::TypeBase<ClrOrderedRecordMapType, mlir::Type, RecordStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrOrderedRecordMapType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_ordered_record_map";
    mlir::DictionaryAttr getFields() const { return getImpl()->fields; }
    ClrRecordType getElementType() const { return ClrRecordType::get(getContext(), getFields()); }
};
class ClrListType : public mlir::Type::TypeBase<ClrListType, mlir::Type, ClrListStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_list";
    mlir::Type getElementType() const { return getImpl()->element; }
};
class ClrWeakMapType : public mlir::Type::TypeBase<ClrWeakMapType, mlir::Type, ClrListStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrWeakMapType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_weak_map";
    mlir::Type getElementType() const { return getImpl()->element; }
};
class ClrNumberDelegateType : public mlir::Type::TypeBase<ClrNumberDelegateType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberDelegateType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_delegate";
};
class ClrNumberUnaryDelegateType : public mlir::Type::TypeBase<ClrNumberUnaryDelegateType, mlir::Type, mlir::TypeStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberUnaryDelegateType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_unary_delegate";
};
class ClrNumberPromiseType : public mlir::Type::TypeBase<ClrNumberPromiseType, mlir::Type, mlir::TypeStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberPromiseType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_promise";
};
class ClrNumberResolverType : public mlir::Type::TypeBase<ClrNumberResolverType, mlir::Type, mlir::TypeStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberResolverType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_resolver";
};
class ClrNumberExecutorType : public mlir::Type::TypeBase<ClrNumberExecutorType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberExecutorType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_executor";
};
class ClrNumberPromiseListType : public mlir::Type::TypeBase<ClrNumberPromiseListType, mlir::Type, mlir::TypeStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberPromiseListType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_promise_list";
};
class ClrStringArrayListType : public mlir::Type::TypeBase<ClrStringArrayListType, mlir::Type, mlir::TypeStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrStringArrayListType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_string_array_list";
};
class ClrNumberArrayPromiseType : public mlir::Type::TypeBase<ClrNumberArrayPromiseType, mlir::Type, mlir::TypeStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberArrayPromiseType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_array_promise";
};
class ClrNumberArrayDelegateType : public mlir::Type::TypeBase<ClrNumberArrayDelegateType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberArrayDelegateType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_array_delegate";
};
class ClrNumberDelegateListType : public mlir::Type::TypeBase<ClrNumberDelegateListType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberDelegateListType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_number_delegate_list";
};

struct DelegateStorage final : mlir::TypeStorage {
    using KeyTy = mlir::FunctionType;
    explicit DelegateStorage(KeyTy signature) : signature(signature) {}
    bool operator==(const KeyTy &key) const { return signature == key; }
    static DelegateStorage *construct(mlir::TypeStorageAllocator &allocator, const KeyTy &key) {
        return new (allocator.allocate<DelegateStorage>()) DelegateStorage(key);
    }
    mlir::FunctionType signature;
};
class ClrDelegateType : public mlir::Type::TypeBase<ClrDelegateType, mlir::Type, DelegateStorage,
    mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrDelegateType)
    static constexpr llvm::StringLiteral name = "tsnet.clr_delegate";
    mlir::FunctionType getSignature() const { return getImpl()->signature; }
};

template<typename Concrete, template<typename> class Operands, template<typename> class Results>
using RecordOp = mlir::Op<Concrete, Operands, Results, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors>;

class ClrDelegateOp : public RecordOp<ClrDelegateOp, mlir::OpTrait::VariadicOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrDelegateOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_delegate"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { static const llvm::StringRef names[] = {"callee"}; return names; }
    mlir::LogicalResult verify();
};
class ClrDelegateCallOp : public RecordOp<ClrDelegateCallOp, mlir::OpTrait::VariadicOperands, mlir::OpTrait::VariadicResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrDelegateCallOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_delegate_call"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};

class ClrDelegateNullOp : public RecordOp<ClrDelegateNullOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrDelegateNullOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_delegate_null"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};

class ClrDelegatePresentOp : public RecordOp<ClrDelegatePresentOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrDelegatePresentOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_delegate_present"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};

class ClrNumberDelegateOp : public RecordOp<ClrNumberDelegateOp, mlir::OpTrait::VariadicOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberDelegateOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_number_delegate"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { static const llvm::StringRef names[] = {"callee"}; return names; }
    mlir::LogicalResult verify();
};
class ClrNumberDelegateCallOp : public RecordOp<ClrNumberDelegateCallOp, mlir::OpTrait::VariadicOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberDelegateCallOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_number_delegate_call"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrNumberResolveOp : public RecordOp<ClrNumberResolveOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrNumberResolveOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_number_resolve"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};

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
class ClrRecordMissingOp : public RecordOp<ClrRecordMissingOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordMissingOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_missing"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordEqualOp : public RecordOp<ClrRecordEqualOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordEqualOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_equal"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
    mlir::OpFoldResult fold(llvm::ArrayRef<mlir::Attribute> operands);
};
class RecordListResultPackOp : public RecordOp<RecordListResultPackOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RecordListResultPackOp)
    static llvm::StringRef getOperationName() { return "tsnet.record_list_result_pack"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class RecordListResultListOp : public RecordOp<RecordListResultListOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RecordListResultListOp)
    static llvm::StringRef getOperationName() { return "tsnet.record_list_result_list"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class RecordListResultFlagOp : public RecordOp<RecordListResultFlagOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RecordListResultFlagOp)
    static llvm::StringRef getOperationName() { return "tsnet.record_list_result_flag"; }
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
class ClrListNewOp : public RecordOp<ClrListNewOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListNewOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_new"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { static const llvm::StringRef names[] = {"capacity"}; return names; }
    mlir::LogicalResult verify();
};
class ClrListUpcastOp : public RecordOp<ClrListUpcastOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListUpcastOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_upcast"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrWeakMapNewOp : public RecordOp<ClrWeakMapNewOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrWeakMapNewOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_weak_map_new"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrWeakMapCallOp : public RecordOp<ClrWeakMapCallOp, mlir::OpTrait::VariadicOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrWeakMapCallOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_weak_map_call"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { static const llvm::StringRef names[] = {"method"}; return names; }
    mlir::LogicalResult verify();
};
class ClrRecordMapNewOp : public RecordOp<ClrRecordMapNewOp, mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordMapNewOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_map_new"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordMapReadOp : public RecordOp<ClrRecordMapReadOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordMapReadOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_map_read"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordMapKeysOp : public RecordOp<ClrRecordMapKeysOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordMapKeysOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_map_keys"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrRecordMapWriteOp : public RecordOp<ClrRecordMapWriteOp, mlir::OpTrait::NOperands<3>::Impl, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrRecordMapWriteOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_record_map_write"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListAppendOp : public RecordOp<ClrListAppendOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListAppendOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_append"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListReadOp : public RecordOp<ClrListReadOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListReadOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_read"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"null_on_missing"};
        return names;
    }
    mlir::LogicalResult verify();
};
class ClrListIndexOfOp : public RecordOp<ClrListIndexOfOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListIndexOfOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_index_of"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListCountOp : public RecordOp<ClrListCountOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListCountOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_count"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListWriteOp : public RecordOp<ClrListWriteOp, mlir::OpTrait::NOperands<3>::Impl, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListWriteOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_write"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListCopyOp : public RecordOp<ClrListCopyOp, mlir::OpTrait::OneOperand, mlir::OpTrait::OneResult> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListCopyOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_copy"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListSortOp : public RecordOp<ClrListSortOp, mlir::OpTrait::NOperands<2>::Impl, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListSortOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_sort"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListReverseOp : public RecordOp<ClrListReverseOp, mlir::OpTrait::OneOperand, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListReverseOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_reverse"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ClrListRemoveLastOp : public RecordOp<ClrListRemoveLastOp, mlir::OpTrait::OneOperand, mlir::OpTrait::ZeroResults> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ClrListRemoveLastOp)
    static llvm::StringRef getOperationName() { return "tsnet.clr_list_remove_last"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
}
