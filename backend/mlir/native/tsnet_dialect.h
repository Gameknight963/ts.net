#pragma once
#include "mlir/IR/BuiltinTypeInterfaces.h"
#include "mlir/IR/BuiltinTypes.h"
#include "mlir/IR/Dialect.h"
#include "mlir/IR/OpDefinition.h"
#include "mlir/IR/PatternMatch.h"
#include "mlir/Interfaces/SideEffectInterfaces.h"
#include "mlir/Interfaces/MemorySlotInterfaces.h"

namespace tsnet {
class MakeNumericCaptureOp : public mlir::Op<MakeNumericCaptureOp, mlir::OpTrait::OneOperand,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(MakeNumericCaptureOp)
    static llvm::StringRef getOperationName() { return "tsnet.make_numeric_capture"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"callee", "name", "source"}; return names;
    }
    mlir::LogicalResult verify();
};
class CollectionBlockType : public mlir::Type::TypeBase<CollectionBlockType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(CollectionBlockType)
    static constexpr llvm::StringLiteral name = "tsnet.collection_block";
};
class CollectionViewType : public mlir::Type::TypeBase<CollectionViewType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(CollectionViewType)
    static constexpr llvm::StringLiteral name = "tsnet.collection_view";
};
class CollectionReadOp : public mlir::Op<CollectionReadOp, mlir::OpTrait::NOperands<2>::Impl,
    mlir::OpTrait::NResults<3>::Impl, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(CollectionReadOp)
    static llvm::StringRef getOperationName() { return "tsnet.collection_read"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"set"}; return names;
    }
    mlir::LogicalResult verify();
};
// A protected CFG with explicit normal/abrupt completion. Implicit exception
// edges are deliberately opaque to promotion and code motion in this slice.
class TryOp : public mlir::Op<TryOp, mlir::OpTrait::ZeroOperands,
    mlir::OpTrait::NResults<2>::Impl, mlir::OpTrait::OneRegion, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(TryOp)
    static llvm::StringRef getOperationName() { return "tsnet.try"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class TryCatchOp : public mlir::Op<TryCatchOp, mlir::OpTrait::VariadicOperands,
    mlir::OpTrait::VariadicResults, mlir::OpTrait::NRegions<2>::Impl, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(TryCatchOp)
    static llvm::StringRef getOperationName() { return "tsnet.try_catch"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class TryFinallyOp : public mlir::Op<TryFinallyOp, mlir::OpTrait::ZeroOperands,
    mlir::OpTrait::VariadicResults, mlir::OpTrait::NRegions<2>::Impl, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(TryFinallyOp)
    static llvm::StringRef getOperationName() { return "tsnet.try_finally"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class EndFinallyOp : public mlir::Op<EndFinallyOp, mlir::OpTrait::ZeroOperands,
    mlir::OpTrait::ZeroResults, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::OpTrait::IsTerminator> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(EndFinallyOp)
    static llvm::StringRef getOperationName() { return "tsnet.end_finally"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class LeaveProtectedOp : public mlir::Op<LeaveProtectedOp, mlir::OpTrait::VariadicOperands,
    mlir::OpTrait::ZeroResults, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::OpTrait::IsTerminator> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(LeaveProtectedOp)
    static llvm::StringRef getOperationName() { return "tsnet.leave_protected"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class YieldOp : public mlir::Op<YieldOp, mlir::OpTrait::NOperands<2>::Impl,
    mlir::OpTrait::ZeroResults, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::OpTrait::IsTerminator> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(YieldOp)
    static llvm::StringRef getOperationName() { return "tsnet.yield"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
class ThrowOp : public mlir::Op<ThrowOp, mlir::OpTrait::VariadicOperands,
    mlir::OpTrait::ZeroResults, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::OpTrait::IsTerminator> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ThrowOp)
    static llvm::StringRef getOperationName() { return "tsnet.throw"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
};
// Creating a function allocates a fresh, observable identity. Keep unknown
// effects and do not implement folding or speculation for this operation.
class MakeFunctionOp : public mlir::Op<MakeFunctionOp, mlir::OpTrait::OneOperand,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(MakeFunctionOp)
    static llvm::StringRef getOperationName() { return "tsnet.make_function"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"callee", "length", "name", "number1_array", "number1_callee", "number_pair_callee", "ordinary", "source", "value1_callee", "value_number2_callee"}; return names;
    }
    mlir::LogicalResult verify();
};
// The adapter takes environment/receiver only and returns a number. All actual
// arguments are evaluated by the caller and ignored by this callable shape.
class MakeNumber0FunctionOp : public mlir::Op<MakeNumber0FunctionOp, mlir::OpTrait::OneOperand,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(MakeNumber0FunctionOp)
    static llvm::StringRef getOperationName() { return "tsnet.make_number0_function"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"callee", "field", "length", "name", "ordinary", "source"}; return names;
    }
    mlir::LogicalResult verify();
};
// Probe a private callable wrapper against a specific static adapter.
// The result is its environment or a null miss marker.
class KnownClosureEnvironmentOp : public mlir::Op<KnownClosureEnvironmentOp, mlir::OpTrait::OneOperand,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(KnownClosureEnvironmentOp)
    static llvm::StringRef getOperationName() { return "tsnet.known_closure_environment"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"adapter"}; return names;
    }
    mlir::LogicalResult verify();
};
class InvokeNumber1Op : public mlir::Op<InvokeNumber1Op, mlir::OpTrait::NOperands<2>::Impl,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(InvokeNumber1Op)
    static llvm::StringRef getOperationName() { return "tsnet.invoke_number1"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    static void getCanonicalizationPatterns(mlir::RewritePatternSet &, mlir::MLIRContext *);
    mlir::LogicalResult verify();
};
class ValueType : public mlir::Type::TypeBase<ValueType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ValueType)
    static constexpr llvm::StringLiteral name = "tsnet.value";
};
class NullType : public mlir::Type::TypeBase<NullType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NullType)
    static constexpr llvm::StringLiteral name = "tsnet.null";
};
class Uint8ArrayType : public mlir::Type::TypeBase<Uint8ArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(Uint8ArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.uint8_array";
};
class ByteRecordType : public mlir::Type::TypeBase<ByteRecordType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ByteRecordType)
    static constexpr llvm::StringLiteral name = "tsnet.byte_record";
};
class ByteViewType : public mlir::Type::TypeBase<ByteViewType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ByteViewType)
    static constexpr llvm::StringLiteral name = "tsnet.byte_view";
};
class Uint16ViewType : public mlir::Type::TypeBase<Uint16ViewType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(Uint16ViewType)
    static constexpr llvm::StringLiteral name = "tsnet.uint16_view";
};
class TextDecoderType : public mlir::Type::TypeBase<TextDecoderType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(TextDecoderType)
    static constexpr llvm::StringLiteral name = "tsnet.text_decoder";
};
class Uint32ArrayType : public mlir::Type::TypeBase<Uint32ArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(Uint32ArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.uint32_array";
};
class Uint16ArrayType : public mlir::Type::TypeBase<Uint16ArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(Uint16ArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.uint16_array";
};
class Int32ArrayType : public mlir::Type::TypeBase<Int32ArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(Int32ArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.int32_array";
};
class NumericArrayType : public mlir::Type::TypeBase<NumericArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumericArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.numeric_array";
};
class BitArrayType : public mlir::Type::TypeBase<BitArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(BitArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.bit_array";
};
class NumberStringArrayType : public mlir::Type::TypeBase<NumberStringArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumberStringArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.number_string_array";
};
class NumericMapType : public mlir::Type::TypeBase<NumericMapType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumericMapType)
    static constexpr llvm::StringLiteral name = "tsnet.numeric_map";
};
class NumericSetType : public mlir::Type::TypeBase<NumericSetType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumericSetType)
    static constexpr llvm::StringLiteral name = "tsnet.numeric_set";
};
class RegExpType : public mlir::Type::TypeBase<RegExpType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RegExpType)
    static constexpr llvm::StringLiteral name = "tsnet.regexp";
};
class RegExpArrayType : public mlir::Type::TypeBase<RegExpArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    static constexpr llvm::StringLiteral name = "tsnet.regexp_array";
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RegExpArrayType)
};

class RegExpMatchType : public mlir::Type::TypeBase<RegExpMatchType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RegExpMatchType)
    static constexpr llvm::StringLiteral name = "tsnet.regexp_match";
};
class StringOrRegExpType : public mlir::Type::TypeBase<StringOrRegExpType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringOrRegExpType)
    static constexpr llvm::StringLiteral name = "tsnet.string_or_regexp";
};
class StringOrByteViewType : public mlir::Type::TypeBase<StringOrByteViewType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringOrByteViewType)
    static constexpr llvm::StringLiteral name = "tsnet.string_or_byte_view";
};
class PrimitiveValueType : public mlir::Type::TypeBase<PrimitiveValueType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(PrimitiveValueType)
    static constexpr llvm::StringLiteral name = "tsnet.primitive_value";
};

class StringArrayType : public mlir::Type::TypeBase<StringArrayType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringArrayType)
    static constexpr llvm::StringLiteral name = "tsnet.string_array";
};
class NumberType : public mlir::Type::TypeBase<NumberType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumberType)
    static constexpr llvm::StringLiteral name = "tsnet.number";
};
class OptionalBooleanType : public mlir::Type::TypeBase<OptionalBooleanType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(OptionalBooleanType)
    static constexpr llvm::StringLiteral name = "tsnet.optional_boolean";
};
class OptionalStringType : public mlir::Type::TypeBase<OptionalStringType, mlir::Type, mlir::TypeStorage> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(OptionalStringType)
    static constexpr llvm::StringLiteral name = "tsnet.optional_string";
};
// Optional scalar ABI operations. Missing payloads are deterministic:
// zero, false, or the empty (non-null) string.
template<typename Concrete>
class ScalarAbiOp : public mlir::Op<Concrete, mlir::OpTrait::VariadicOperands,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::MemoryEffectOpInterface::Trait,
    mlir::ConditionallySpeculatable::Trait, mlir::OpTrait::AlwaysSpeculatableImplTrait> {
public:
    using mlir::Op<Concrete, mlir::OpTrait::VariadicOperands,
        mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
        mlir::MemoryEffectOpInterface::Trait,
        mlir::ConditionallySpeculatable::Trait, mlir::OpTrait::AlwaysSpeculatableImplTrait>::Op;
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
    void getEffects(llvm::SmallVectorImpl<mlir::MemoryEffects::EffectInstance> &) {}
};
class NumberPackOp : public ScalarAbiOp<NumberPackOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumberPackOp)
    static llvm::StringRef getOperationName() { return "tsnet.number_pack"; }
};
class NumberPayloadOp : public ScalarAbiOp<NumberPayloadOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumberPayloadOp)
    static llvm::StringRef getOperationName() { return "tsnet.number_payload"; }
    static void getCanonicalizationPatterns(mlir::RewritePatternSet &, mlir::MLIRContext *);
};
class NumberDefinedOp : public ScalarAbiOp<NumberDefinedOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(NumberDefinedOp)
    static llvm::StringRef getOperationName() { return "tsnet.number_defined"; }
    static void getCanonicalizationPatterns(mlir::RewritePatternSet &, mlir::MLIRContext *);
};
class BooleanPackOp : public ScalarAbiOp<BooleanPackOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(BooleanPackOp)
    static llvm::StringRef getOperationName() { return "tsnet.boolean_pack"; }
};
class BooleanPayloadOp : public ScalarAbiOp<BooleanPayloadOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(BooleanPayloadOp)
    static llvm::StringRef getOperationName() { return "tsnet.boolean_payload"; }
    static void getCanonicalizationPatterns(mlir::RewritePatternSet &, mlir::MLIRContext *);
};
class BooleanDefinedOp : public ScalarAbiOp<BooleanDefinedOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(BooleanDefinedOp)
    static llvm::StringRef getOperationName() { return "tsnet.boolean_defined"; }
    static void getCanonicalizationPatterns(mlir::RewritePatternSet &, mlir::MLIRContext *);
};
class StringPackOp : public ScalarAbiOp<StringPackOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringPackOp)
    static llvm::StringRef getOperationName() { return "tsnet.string_pack"; }
};
class StringPayloadOp : public ScalarAbiOp<StringPayloadOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringPayloadOp)
    static llvm::StringRef getOperationName() { return "tsnet.string_payload"; }
    static void getCanonicalizationPatterns(mlir::RewritePatternSet &, mlir::MLIRContext *);
};
class StringDefinedOp : public ScalarAbiOp<StringDefinedOp> {
public:
    using ScalarAbiOp::ScalarAbiOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringDefinedOp)
    static llvm::StringRef getOperationName() { return "tsnet.string_defined"; }
    static void getCanonicalizationPatterns(mlir::RewritePatternSet &, mlir::MLIRContext *);
};
class StringType : public mlir::Type::TypeBase<StringType, mlir::Type,
    mlir::TypeStorage, mlir::MemRefElementTypeInterface::Trait> {
public:
    using Base::Base;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringType)
    static constexpr llvm::StringLiteral name = "tsnet.string";
};

// A compiler obligation, not a runtime assertion. It must survive DCE until
// the defined flag is proved true; the CLR emitter rejects unresolved proofs.
class ProvenStringOp : public mlir::Op<ProvenStringOp, mlir::OpTrait::VariadicOperands,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ProvenStringOp)
    static llvm::StringRef getOperationName() { return "tsnet.proven_string"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
    mlir::OpFoldResult fold(llvm::ArrayRef<mlir::Attribute>);
};
class ProvenNumberOp : public mlir::Op<ProvenNumberOp, mlir::OpTrait::NOperands<2>::Impl,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(ProvenNumberOp)
    static llvm::StringRef getOperationName() { return "tsnet.proven_number"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
    mlir::OpFoldResult fold(llvm::ArrayRef<mlir::Attribute>);
};

class StringConstantOp : public mlir::Op<StringConstantOp,
    mlir::OpTrait::ZeroOperands, mlir::OpTrait::OneResult,
    mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::OpTrait::ConstantLike, mlir::MemoryEffectOpInterface::Trait,
    mlir::ConditionallySpeculatable::Trait, mlir::OpTrait::AlwaysSpeculatableImplTrait> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringConstantOp)
    static llvm::StringRef getOperationName() { return "tsnet.string_constant"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() {
        static const llvm::StringRef names[] = {"value"}; return names;
    }
    static void build(mlir::OpBuilder &builder, mlir::OperationState &state, mlir::StringAttr value);
    mlir::LogicalResult verify();
    mlir::OpFoldResult fold(llvm::ArrayRef<mlir::Attribute>);
    void getEffects(llvm::SmallVectorImpl<mlir::MemoryEffects::EffectInstance> &) {}
};

// Fresh scalar storage. Unlike memref.alloca's MLIR 19 interface, promotion
// does not require an arithmetic zero attribute for the element type.
class LocalOp : public mlir::Op<LocalOp, mlir::OpTrait::ZeroOperands,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::MemoryEffectOpInterface::Trait, mlir::PromotableAllocationOpInterface::Trait> {
public:
    using Op::Op;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(LocalOp)
    static llvm::StringRef getOperationName() { return "tsnet.local"; }
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify();
    void getEffects(llvm::SmallVectorImpl<mlir::MemoryEffects::EffectInstance> &effects);
    llvm::SmallVector<mlir::MemorySlot> getPromotableSlots();
    mlir::Value getDefaultValue(const mlir::MemorySlot &slot, mlir::OpBuilder &builder);
    void handleBlockArgument(const mlir::MemorySlot &, mlir::BlockArgument, mlir::OpBuilder &) {}
    std::optional<mlir::PromotableAllocationOpInterface> handlePromotionComplete(
        const mlir::MemorySlot &, mlir::Value defaultValue, mlir::OpBuilder &);
};

// StringType denotes a defined, non-null primitive value. Queries have no
// observable memory effects. They are deliberately not speculatable: equality
// and ordering can scan long strings, so keep them on their original paths.
template<typename Concrete, unsigned Arity>
class StringQueryOp : public mlir::Op<Concrete, mlir::OpTrait::VariadicOperands,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
    mlir::MemoryEffectOpInterface::Trait> {
public:
    using mlir::Op<Concrete, mlir::OpTrait::VariadicOperands,
        mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors,
        mlir::MemoryEffectOpInterface::Trait>::Op;
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify() {
        auto *op = this->getOperation();
        if (op->getNumOperands() != Arity) return this->emitOpError("wrong string query operand count");
        for (auto value : op->getOperands())
            if (!mlir::isa<StringType>(value.getType())) return this->emitOpError("requires non-null primitive strings");
        if (op->getResult(0).getType() != Concrete::resultType(op->getContext()))
            return this->emitOpError("wrong string query result type");
        if (!op->getAttrs().empty()) return this->emitOpError("does not support attributes");
        return mlir::success();
    }
    void getEffects(llvm::SmallVectorImpl<mlir::MemoryEffects::EffectInstance> &) {}
};
class StringEqualOp : public StringQueryOp<StringEqualOp, 2> {
public:
    using StringQueryOp::StringQueryOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringEqualOp)
    static llvm::StringRef getOperationName() { return "tsnet.string_equal"; }
    static mlir::Type resultType(mlir::MLIRContext *context) { return mlir::IntegerType::get(context, 1); }
};
class StringCompareOp : public StringQueryOp<StringCompareOp, 2> {
public:
    using StringQueryOp::StringQueryOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringCompareOp)
    static llvm::StringRef getOperationName() { return "tsnet.string_compare"; }
    static mlir::Type resultType(mlir::MLIRContext *context) { return mlir::IntegerType::get(context, 32); }
};
class StringLengthOp : public StringQueryOp<StringLengthOp, 1> {
public:
    using StringQueryOp::StringQueryOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(StringLengthOp)
    static llvm::StringRef getOperationName() { return "tsnet.string_length"; }
    static mlir::Type resultType(mlir::MLIRContext *context) { return mlir::Float64Type::get(context); }
};

template<typename Concrete>
class RecordNumberOp : public mlir::Op<Concrete, mlir::OpTrait::NOperands<2>::Impl,
    mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors> {
public:
    using mlir::Op<Concrete, mlir::OpTrait::NOperands<2>::Impl,
        mlir::OpTrait::OneResult, mlir::OpTrait::ZeroRegions, mlir::OpTrait::ZeroSuccessors>::Op;
    static llvm::ArrayRef<llvm::StringRef> getAttributeNames() { return {}; }
    mlir::LogicalResult verify() {
        auto *op = this->getOperation();
        if (!mlir::isa<ValueType>(op->getOperand(0).getType()) ||
            !mlir::isa<StringType>(op->getOperand(1).getType()) ||
            !mlir::isa<NumberType>(op->getResult(0).getType()) || !op->getAttrs().empty())
            return this->emitOpError("requires a value receiver, a string key and a number result");
        return mlir::success();
    }
};
class RecordNumberReadOp : public RecordNumberOp<RecordNumberReadOp> {
public:
    using RecordNumberOp::RecordNumberOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RecordNumberReadOp)
    static llvm::StringRef getOperationName() { return "tsnet.record_number_read"; }
};
class RecordNumberProbeOp : public RecordNumberOp<RecordNumberProbeOp> {
public:
    using RecordNumberOp::RecordNumberOp;
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(RecordNumberProbeOp)
    static llvm::StringRef getOperationName() { return "tsnet.record_number_probe"; }
};

class Dialect : public mlir::Dialect {
public:
    explicit Dialect(mlir::MLIRContext *context);
    MLIR_DEFINE_EXPLICIT_INTERNAL_INLINE_TYPE_ID(Dialect)
    static llvm::StringRef getDialectNamespace() { return "tsnet"; }
    mlir::Type parseType(mlir::DialectAsmParser &parser) const override;
    void printType(mlir::Type type, mlir::DialectAsmPrinter &printer) const override;
    mlir::Operation *materializeConstant(mlir::OpBuilder &builder, mlir::Attribute value,
        mlir::Type type, mlir::Location location) override;
};
}
