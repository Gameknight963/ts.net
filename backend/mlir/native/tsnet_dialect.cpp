#include "tsnet_dialect.h"
#include "clr_records.h"
#include "static_storage.h"
#include "inline_typed.h"
#include "mlir/IR/Builders.h"
#include "mlir/IR/BuiltinOps.h"
#include "mlir/IR/DialectImplementation.h"
#include "mlir/IR/MLIRContext.h"
#include "mlir/IR/Matchers.h"
#include "mlir/Transforms/InliningUtils.h"
#include "mlir/Dialect/UB/IR/UBOps.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/IR/SymbolTable.h"

namespace tsnet {
namespace {
struct Inliner : mlir::DialectInlinerInterface {
    using DialectInlinerInterface::DialectInlinerInterface;
    bool isLegalToInline(mlir::Operation *op, mlir::Region *, bool, mlir::IRMapping &) const override {
        if (auto function = op->getParentOfType<mlir::func::FuncOp>(); function && function->hasAttr(keepCallAttr))
            return false;
        return mlir::isa<MakeFunctionOp, MakeNumber0FunctionOp, MakeNumericCaptureOp, KnownClosureEnvironmentOp, InvokeNumber1Op, StringConstantOp, LocalOp, StringEqualOp, StringCompareOp, StringLengthOp,
            NumberPackOp, NumberPayloadOp, NumberDefinedOp, RecordNumberReadOp, RecordNumberProbeOp,
            BooleanPackOp, BooleanPayloadOp, BooleanDefinedOp, StringPackOp, StringPayloadOp, StringDefinedOp, ProvenStringOp, ProvenNumberOp,
            ErrorNewOp, ErrorBaseOp, ClrRecordCastOp, ClrRecordNewOp, ClrRecordMissingOp, ClrRecordEqualOp, ClrRecordReadOp, ClrRecordWriteOp, ClrListNewOp,
            ClrListUpcastOp, ClrListAppendOp, ClrListReadOp, ClrListWriteOp, ClrListIndexOfOp, ClrListCountOp, ClrListCopyOp, ClrListSortOp, ClrListReverseOp, ClrListRemoveLastOp,
            RecordListResultPackOp, RecordListResultListOp, RecordListResultFlagOp,
            ClrRecordMapNewOp, ClrRecordMapReadOp, ClrRecordMapWriteOp, ClrRecordMapKeysOp, ClrWeakMapNewOp, ClrWeakMapCallOp,
            ClrDelegateOp, ClrDelegateCallOp, ClrDelegateNullOp, ClrDelegatePresentOp,
            ClrNumberDelegateOp, ClrNumberDelegateCallOp, ClrNumberResolveOp,
            StaticResetOp, StaticMarkOp, StaticCheckOp, StaticInitializeOp, StaticReadOp, StaticWriteOp>(op);
    }
};
}
Dialect::Dialect(mlir::MLIRContext *context)
    : mlir::Dialect(getDialectNamespace(), context, mlir::TypeID::get<Dialect>()) {
    // Promotion creates ub.poison even when the input has no UB operations.
    context->getOrLoadDialect<mlir::ub::UBDialect>();
    addTypes<StringType, ValueType, NullType, NumberType, OptionalBooleanType, OptionalStringType, CollectionBlockType, CollectionViewType>();
    addTypes<ClrClassType, ClrRecordType, ClrRecordListType, ClrListType, ClrRecordMapType, ClrNumericRecordMapType, ClrOrderedRecordMapType,
        ClrDelegateType, ClrNumberDelegateType, ClrNumberDelegateListType>();
    addTypes<RecordListResultType>();
    addTypes<ClrWeakMapType>();
    addTypes<ClrNumberUnaryDelegateType, ClrNumberPromiseType, ClrNumberResolverType, ClrNumberExecutorType>();
    addTypes<ClrNumberPromiseListType, ClrNumberArrayPromiseType, ClrNumberArrayDelegateType, ClrStringArrayListType>();
    addTypes<Uint8ArrayType, Uint32ArrayType, NumericArrayType, BitArrayType, NumberStringArrayType, NumericMapType, NumericSetType, RegExpType, RegExpArrayType, RegExpMatchType, StringOrRegExpType, PrimitiveValueType, StringArrayType>();
    addTypes<Uint16ArrayType, Int32ArrayType, ByteRecordType, ByteViewType, Uint16ViewType, StringOrByteViewType, TextDecoderType, ErrorType>();
    addOperations<StaticResetOp, StaticMarkOp, StaticCheckOp, StaticInitializeOp, StaticReadOp, StaticWriteOp>();
    addOperations<TryCatchOp, TryFinallyOp, EndFinallyOp, LeaveProtectedOp>();
    addOperations<ErrorNewOp, ErrorBaseOp>();
    addOperations<ClrRecordCastOp, ClrRecordNewOp, ClrRecordMissingOp, ClrRecordEqualOp, ClrRecordReadOp, ClrRecordWriteOp, ClrListNewOp,
        ClrListUpcastOp, ClrListAppendOp, ClrListReadOp, ClrListWriteOp, ClrListIndexOfOp, ClrListCountOp, ClrListCopyOp, ClrListSortOp, ClrListReverseOp, ClrListRemoveLastOp>();
    addOperations<ClrDelegateOp, ClrDelegateCallOp, ClrDelegateNullOp, ClrDelegatePresentOp,
        ClrNumberDelegateOp, ClrNumberDelegateCallOp, ClrNumberResolveOp>();
    addOperations<ClrRecordMapNewOp, ClrRecordMapReadOp, ClrRecordMapWriteOp, ClrRecordMapKeysOp>();
    addOperations<ClrWeakMapNewOp, ClrWeakMapCallOp>();
    addOperations<RecordListResultPackOp, RecordListResultListOp, RecordListResultFlagOp>();
    addOperations<TryOp, YieldOp, ThrowOp, MakeFunctionOp, MakeNumber0FunctionOp, MakeNumericCaptureOp, KnownClosureEnvironmentOp, InvokeNumber1Op, StringConstantOp, LocalOp, StringEqualOp, StringCompareOp, StringLengthOp, CollectionReadOp,
        NumberPackOp, NumberPayloadOp, NumberDefinedOp, RecordNumberReadOp, RecordNumberProbeOp,
        BooleanPackOp, BooleanPayloadOp, BooleanDefinedOp, StringPackOp, StringPayloadOp, StringDefinedOp, ProvenStringOp, ProvenNumberOp>();
    addInterfaces<Inliner>();
}
mlir::LogicalResult MakeNumericCaptureOp::verify() {
    auto *op = getOperation();
    auto callee = op->getAttrOfType<mlir::FlatSymbolRefAttr>("callee");
    if (!op->getOperand(0).getType().isF64() || !mlir::isa<ValueType>(op->getResult(0).getType()) ||
        op->getAttrs().size() != 3 || !callee || !op->getAttrOfType<mlir::StringAttr>("name") || !op->getAttrOfType<mlir::StringAttr>("source"))
        return emitOpError("requires a numeric capture, value result, callee and source metadata");
    auto function = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, callee);
    if (!function || function.isExternal() || function.getNumArguments() != 2 || function.getNumResults() != 1 ||
        !function.getArgumentTypes()[0].isF64() || !mlir::isa<NumberType>(function.getArgumentTypes()[1]) ||
        !mlir::isa<NumberType>(function.getResultTypes()[0])) return emitOpError("requires a defined numeric capture body");
    return mlir::success();
}
mlir::LogicalResult CollectionReadOp::verify() {
    auto *op = getOperation();
    if (!mlir::isa<CollectionBlockType>(op->getOperand(0).getType()) ||
        !op->getOperand(1).getType().isSignlessInteger(32) || !op->getResult(0).getType().isSignlessInteger(1) ||
        !op->getResult(1).getType().isF64() || !op->getResult(2).getType().isF64() ||
        !op->getAttrOfType<mlir::BoolAttr>("set")) return emitOpError("requires block, index, set flag and i1/f64/f64 results");
    return mlir::success();
}
mlir::LogicalResult TryOp::verify() {
    auto *op = getOperation();
    auto &body = op->getRegion(0);
    if (!op->getAttrs().empty() || !op->getResult(0).getType().isSignlessInteger(32) ||
        !mlir::isa<ValueType>(op->getResult(1).getType()) || body.empty() || body.front().getNumArguments())
        return emitOpError("requires i32/value results and a nonempty region with zero entry arguments");
    for (auto &block : body) {
        if (block.empty() || !block.back().hasTrait<mlir::OpTrait::IsTerminator>())
            return emitOpError("protected blocks require terminators");
        auto *end = block.getTerminator();
        if (mlir::isa<YieldOp, ThrowOp>(end)) continue;
        if (end->getNumSuccessors() == 0) return emitOpError("protected exits must yield or throw");
        for (auto *successor : end->getSuccessors())
            if (successor->getParent() != &body) return emitOpError("branch leaves protected region");
    }
    return mlir::success();
}
mlir::LogicalResult YieldOp::verify() {
    auto *op = getOperation();
    if (!mlir::isa<TryOp>(op->getParentOp()) || !op->getAttrs().empty() ||
        !op->getOperand(0).getType().isSignlessInteger(32) || !mlir::isa<ValueType>(op->getOperand(1).getType()))
        return emitOpError("requires direct tsnet.try parent and i32/value completion operands");
    return mlir::success();
}
static bool isImportedClass(mlir::Type type) {
    ClrClassType imported = mlir::dyn_cast<ClrClassType>(type);
    if (!imported) return false;
    // Only the managed emitter has the metadata to check ancestry.
    llvm::StringRef name = imported.getClassName().getValue();
    int index = 0;
    return name.consume_front("import:") && !name.empty() && name.front() >= '1' && name.front() <= '9' &&
        !name.getAsInteger(10, index) && index > 0;
}

static mlir::LogicalResult verifyTypedProtected(mlir::Operation *op) {
    if (!op->getAttrs().empty()) return op->emitOpError("does not support attributes");
    auto results = op->getResultTypes();
    if (results.size() > 3 || (!results.empty() && !results[0].isSignlessInteger(1)) ||
        (results.size() == 3 && !results[2].isSignlessInteger(1)))
        return op->emitOpError("requires optional completion results (i1, payload, presence)");
    for (auto &region : op->getRegions()) {
        bool finalizer = mlir::isa<TryFinallyOp>(op) && &region == &op->getRegion(1);
        if (region.empty()) return op->emitOpError("requires nonempty protected regions");
        if (region.front().getNumArguments() &&
            (!mlir::isa<TryCatchOp>(op) || &region != &op->getRegion(1) || op->getNumOperands() ||
             region.front().getNumArguments() != 1 || !isImportedClass(region.front().getArgument(0).getType())))
            return op->emitOpError("only a catch handler can take a CLR exception argument");
        for (auto &block : region) {
            if (block.empty() || !block.back().hasTrait<mlir::OpTrait::IsTerminator>())
                return op->emitOpError("protected blocks require terminators");
            auto *end = block.getTerminator();
            if (mlir::isa<ThrowOp>(end) ||
                (finalizer ? mlir::isa<EndFinallyOp>(end) : mlir::isa<LeaveProtectedOp>(end))) continue;
            if (end->getNumSuccessors() == 0) return op->emitOpError("invalid protected exit");
            for (auto *successor : end->getSuccessors())
                if (successor->getParent() != &region) return op->emitOpError("branch leaves protected region");
        }
    }
    return mlir::success();
}
mlir::LogicalResult TryCatchOp::verify() {
    auto *op = getOperation();
    if (op->getNumOperands() > 1 || (op->getNumOperands() &&
        (!mlir::isa<ErrorType>(op->getOperand(0).getType()) ||
         mlir::cast<ErrorType>(op->getOperand(0).getType()).hasOwnFields())))
        return emitOpError("requires an optional typed Error to match");
    return verifyTypedProtected(op);
}
mlir::LogicalResult TryFinallyOp::verify() {
    return verifyTypedProtected(getOperation());
}
mlir::LogicalResult EndFinallyOp::verify() {
    auto *op = getOperation();
    auto *parent = op->getParentOp();
    if (!op->getAttrs().empty() || !parent || !mlir::isa<TryFinallyOp>(parent) || op->getParentRegion() != &parent->getRegion(1))
        return emitOpError("requires a direct finalizer region and no attributes");
    return mlir::success();
}
mlir::LogicalResult LeaveProtectedOp::verify() {
    auto *op = getOperation();
    auto *parent = op->getParentOp();
    if (!op->getAttrs().empty() || !parent || (!mlir::isa<TryCatchOp>(parent) &&
        (!mlir::isa<TryFinallyOp>(parent) || op->getParentRegion() != &parent->getRegion(0))))
        return emitOpError("requires a direct try or catch region and no attributes");
    if (op->getNumOperands() && !llvm::equal(op->getOperandTypes(), parent->getResultTypes()))
        return emitOpError("return operands must match the parent completion types");
    return mlir::success();
}
mlir::LogicalResult ThrowOp::verify() {
    auto *op = getOperation();
    if (op->getAttrs().empty()) {
        if (op->getNumOperands() == 0) {
            mlir::Operation *parent = op->getParentOp();
            if (mlir::isa_and_nonnull<TryCatchOp>(parent) && op->getParentRegion() == &parent->getRegion(1) &&
                parent->getNumOperands() == 0)
                return mlir::success();
            return emitOpError("rethrow requires a CLR catch handler");
        }
        if (op->getNumOperands() == 1) {
            mlir::Type type = op->getOperand(0).getType();
            if (mlir::isa<ValueType, ErrorType>(type) || isImportedClass(type)) return mlir::success();
        }
        if (op->getNumOperands() == 2 && mlir::isa<StringType>(op->getOperand(0).getType()) &&
            op->getOperand(1).getType().isSignlessInteger(1))
            return mlir::success();
    }
    return emitOpError("requires a value, an Error, an imported CLR exception or a message with a presence flag");
}
mlir::LogicalResult MakeFunctionOp::verify() {
    auto *op = getOperation();
    auto callee = op->getAttrOfType<mlir::FlatSymbolRefAttr>("callee");
    auto length = op->getAttrOfType<mlir::IntegerAttr>("length");
    auto ordinary = op->getAttrOfType<mlir::IntegerAttr>("ordinary");
    auto number1 = op->getAttrOfType<mlir::FlatSymbolRefAttr>("number1_callee");
    auto number1Array = op->getAttrOfType<mlir::IntegerAttr>("number1_array");
    auto number2 = op->getAttrOfType<mlir::FlatSymbolRefAttr>("value_number2_callee");
    auto numberPair = op->getAttrOfType<mlir::FlatSymbolRefAttr>("number_pair_callee");
    auto value1 = op->getAttrOfType<mlir::FlatSymbolRefAttr>("value1_callee");
    unsigned specializations = unsigned(bool(number1)) + unsigned(bool(number2)) + unsigned(bool(numberPair)) + unsigned(bool(value1));
    if (!mlir::isa<ValueType>(op->getOperand(0).getType()) || !mlir::isa<ValueType>(op->getResult(0).getType()) ||
        specializations > 1 || op->getAttrs().size() != 5 + specializations + unsigned(bool(number1Array)) ||
        (number1Array && (!number1 || !number1Array.getType().isSignlessInteger(1) || !number1Array.getValue().isOne())) ||
        !callee || !length || !length.getType().isSignlessInteger(32) || length.getInt() < 0 ||
        !ordinary || !ordinary.getType().isSignlessInteger(1) ||
        !op->getAttrOfType<mlir::StringAttr>("name") || !op->getAttrOfType<mlir::StringAttr>("source"))
        return emitOpError("requires a value environment/result and callee, nonnegative i32 length, i1 ordinary, name/source strings");
    auto function = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, callee);
    if (!function || function.isExternal() || function.getNumArguments() != 3 || function.getNumResults() != 1)
        return emitOpError("requires a defined callable adapter with three value arguments and one value result");
    for (auto type : function.getArgumentTypes())
        if (!mlir::isa<ValueType>(type)) return emitOpError("callable adapter arguments must be values");
    if (!mlir::isa<ValueType>(function.getResultTypes()[0])) return emitOpError("callable adapter result must be a value");
    if (number1) {
        auto typed = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, number1);
        if (!typed || typed.isExternal() || typed.getNumArguments() != 3 || typed.getNumResults() != 1 ||
            !mlir::isa<ValueType>(typed.getArgumentTypes()[0]) || !mlir::isa<ValueType>(typed.getArgumentTypes()[1]) ||
            !mlir::isa<NumberType>(typed.getArgumentTypes()[2]) ||
            !mlir::isa<ValueType, NumberType>(typed.getResultTypes()[0]))
            return emitOpError("numeric adapter requires value environment/receiver, number argument and value or number result");
    }
    if (number2 || numberPair) {
        auto typed = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, numberPair ? numberPair : number2);
        if (!typed || typed.isExternal() || typed.getNumArguments() != 4 || typed.getNumResults() != 1 ||
            !mlir::isa<ValueType>(typed.getArgumentTypes()[0]) || !mlir::isa<ValueType>(typed.getArgumentTypes()[1]) ||
            (numberPair ? !mlir::isa<NumberType>(typed.getArgumentTypes()[2]) : !mlir::isa<ValueType>(typed.getArgumentTypes()[2])) ||
            !mlir::isa<NumberType>(typed.getArgumentTypes()[3]) ||
            !mlir::isa<NumberType>(typed.getResultTypes()[0]))
            return emitOpError("two-argument adapter has an incompatible signature");
    }
    if (value1) {
        auto typed = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, value1);
        if (!typed || typed.isExternal() || typed.getNumArguments() != 3 || typed.getNumResults() != 1 ||
            !mlir::isa<ValueType>(typed.getArgumentTypes()[0]) || !mlir::isa<ValueType>(typed.getArgumentTypes()[1]) ||
            !mlir::isa<ValueType>(typed.getArgumentTypes()[2]) || !mlir::isa<ValueType>(typed.getResultTypes()[0]))
            return emitOpError("single-value adapter requires value environment/receiver/argument and value result");
    }
    return mlir::success();
}
mlir::LogicalResult MakeNumber0FunctionOp::verify() {
    auto *op = getOperation();
    auto callee = op->getAttrOfType<mlir::FlatSymbolRefAttr>("callee");
    auto length = op->getAttrOfType<mlir::IntegerAttr>("length");
    auto ordinary = op->getAttrOfType<mlir::IntegerAttr>("ordinary");
    auto field = op->getAttr("field");
    if (!mlir::isa<ValueType>(op->getOperand(0).getType()) || !mlir::isa<ValueType>(op->getResult(0).getType()) ||
        op->getAttrs().size() != (field ? 6 : 5) || !callee || !length || !length.getType().isSignlessInteger(32) || length.getInt() < 0 ||
        !ordinary || !ordinary.getType().isSignlessInteger(1) ||
        !op->getAttrOfType<mlir::StringAttr>("name") || !op->getAttrOfType<mlir::StringAttr>("source"))
        return emitOpError("requires a value environment/result and callee, nonnegative i32 length, i1 ordinary, name/source strings");
    if (field && (!mlir::isa<mlir::StringAttr>(field) || ordinary.getInt() != 0 || length.getInt() != 0))
        return emitOpError("a field reader must be a zero-parameter nonconstructible method");
    auto function = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, callee);
    if (!function || function.isExternal() || function.getNumArguments() != 2 || function.getNumResults() != 1 ||
        !mlir::isa<ValueType>(function.getArgumentTypes()[0]) || !mlir::isa<ValueType>(function.getArgumentTypes()[1]) ||
        !mlir::isa<NumberType>(function.getResultTypes()[0]))
        return emitOpError("requires a defined adapter with value environment/receiver and one number result");
    return mlir::success();
}
mlir::LogicalResult KnownClosureEnvironmentOp::verify() {
    auto *op = getOperation();
    auto adapter = op->getAttrOfType<mlir::FlatSymbolRefAttr>("adapter");
    if (!adapter || op->getAttrs().size() != 1 || !mlir::isa<ValueType>(op->getOperand(0).getType()) ||
        !mlir::isa<ValueType>(op->getResult(0).getType()))
        return emitOpError("requires a value target/result and one adapter symbol");
    auto function = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, adapter);
    if (!function || function.isExternal() || (function.getNumArguments() != 3 && function.getNumArguments() != 4) || function.getNumResults() != 1 ||
        !mlir::isa<ValueType>(function.getArgumentTypes()[0]) || !mlir::isa<ValueType>(function.getArgumentTypes()[1]) ||
        (function.getNumArguments() == 4 && !mlir::isa<ValueType>(function.getArgumentTypes()[2])))
        return emitOpError("requires a defined adapter with a value environment and receiver");
    auto argumentType = function.getArgumentTypes().back();
    auto resultType = function.getResultTypes()[0];
    if ((mlir::isa<NumberType>(argumentType) && mlir::isa<NumberType>(resultType)) ||
        (function.getNumArguments() == 3 && mlir::isa<ValueType>(argumentType) && mlir::isa<ValueType>(resultType)))
        return mlir::success();
    return emitOpError("requires a supported closure adapter signature");
}
mlir::LogicalResult InvokeNumber1Op::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !mlir::isa<ValueType>(op->getOperand(0).getType()) ||
        !mlir::isa<NumberType>(op->getOperand(1).getType()) || !mlir::isa<NumberType>(op->getResult(0).getType()))
        return emitOpError("requires a callable value and numeric argument and result");
    return mlir::success();
}

struct DirectNumericInvoke : mlir::OpRewritePattern<InvokeNumber1Op> {
    using OpRewritePattern::OpRewritePattern;
    mlir::LogicalResult matchAndRewrite(InvokeNumber1Op invoke, mlir::PatternRewriter &rewriter) const override {
        auto wrapper = invoke->getOperand(0).getDefiningOp<MakeFunctionOp>();
        if (!wrapper) return mlir::failure();
        auto symbol = wrapper->getAttrOfType<mlir::FlatSymbolRefAttr>("number1_callee");
        if (!symbol) return mlir::failure();
        auto adapter = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(wrapper, symbol);
        if (!adapter || adapter.isExternal() || adapter.getNumArguments() != 3 || adapter.getNumResults() != 1 ||
            adapter.getResultTypes()[0] != invoke->getResult(0).getType() || !adapter.getArgument(1).use_empty() ||
            adapter != mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(invoke, symbol))
            return mlir::failure();
        mlir::Value environment = wrapper->getOperand(0);
        // The adapter ignores its receiver, even if the source function object
        // later acquires a method home. Keep its original captured environment.
        rewriter.replaceOpWithNewOp<mlir::func::CallOp>(invoke, adapter,
            mlir::ValueRange{environment, environment, invoke->getOperand(1)});
        return mlir::success();
    }
};

void InvokeNumber1Op::getCanonicalizationPatterns(mlir::RewritePatternSet &patterns, mlir::MLIRContext *context) {
    patterns.add<DirectNumericInvoke>(context);
}

mlir::Type Dialect::parseType(mlir::DialectAsmParser &parser) const {
    llvm::StringRef tag;
    if (mlir::failed(parser.parseKeyword(&tag))) return {};
    if (tag == "string") return StringType::get(getContext());
    if (tag == "value") return ValueType::get(getContext());
    if (tag == "null") return NullType::get(getContext());
    if (tag == "uint8_array") return Uint8ArrayType::get(getContext());
    if (tag == "byte_record") return ByteRecordType::get(getContext());
    if (tag == "byte_view") return ByteViewType::get(getContext());
    if (tag == "uint16_view") return Uint16ViewType::get(getContext());
    if (tag == "text_decoder") return TextDecoderType::get(getContext());
    if (tag == "error") {
        if (mlir::failed(parser.parseOptionalLess()))
            return ErrorType::get(getContext(), mlir::DictionaryAttr::get(getContext()));
        mlir::DictionaryAttr fields;
        if (mlir::failed(parser.parseAttribute(fields)) || mlir::failed(parser.parseGreater())) return {};
        if (!llvm::all_of(fields, [](mlir::NamedAttribute field) {
            auto type = mlir::dyn_cast<mlir::TypeAttr>(field.getValue());
            return !field.getName().strref().empty() && !field.getName().strref().contains('\0') && type &&
                mlir::isa<NumberType, OptionalBooleanType, OptionalStringType>(type.getValue());
        })) {
            parser.emitError(parser.getNameLoc(), "Error layout requires named optional scalar fields");
            return {};
        }
        return ErrorType::get(getContext(), fields);
    }
    if (tag == "uint32_array") return Uint32ArrayType::get(getContext());
    if (tag == "uint16_array") return Uint16ArrayType::get(getContext());
    if (tag == "int32_array") return Int32ArrayType::get(getContext());
    if (tag == "numeric_array") return NumericArrayType::get(getContext());
    if (tag == "bit_array") return BitArrayType::get(getContext());
    if (tag == "number_string_array") return NumberStringArrayType::get(getContext());
    if (tag == "string_array") return StringArrayType::get(getContext());
    if (tag == "numeric_map") return NumericMapType::get(getContext());
    if (tag == "numeric_set") return NumericSetType::get(getContext());
    if (tag == "regexp") return RegExpType::get(getContext());
    if (tag == "regexp_array") return RegExpArrayType::get(getContext());
    if (tag == "regexp_match") return RegExpMatchType::get(getContext());
    if (tag == "string_or_regexp") return StringOrRegExpType::get(getContext());
    if (tag == "string_or_byte_view") return StringOrByteViewType::get(getContext());
    if (tag == "primitive_value") return PrimitiveValueType::get(getContext());
    if (tag == "number") return NumberType::get(getContext());
    if (tag == "optional_boolean") return OptionalBooleanType::get(getContext());
    if (tag == "optional_string") return OptionalStringType::get(getContext());
    if (tag == "collection_block") return CollectionBlockType::get(getContext());
    if (tag == "collection_view") return CollectionViewType::get(getContext());
    if (tag == "clr_delegate") {
        mlir::Type value;
        if (mlir::failed(parser.parseLess()) || mlir::failed(parser.parseType(value)) ||
            mlir::failed(parser.parseGreater())) return {};
        auto signature = mlir::dyn_cast<mlir::FunctionType>(value);
        if (!signature || signature.getNumInputs() > 16 || signature.getNumResults() > 1) {
            parser.emitError(parser.getNameLoc(), "CLR delegate requires a function signature with at most 16 arguments and one result");
            return {};
        }
        return ClrDelegateType::get(getContext(), signature);
    }
    if (tag == "clr_number_delegate") return ClrNumberDelegateType::get(getContext());
    if (tag == "clr_number_delegate_list") return ClrNumberDelegateListType::get(getContext());
    if (tag == "clr_number_unary_delegate") return ClrNumberUnaryDelegateType::get(getContext());
    if (tag == "clr_number_promise") return ClrNumberPromiseType::get(getContext());
    if (tag == "clr_number_resolver") return ClrNumberResolverType::get(getContext());
    if (tag == "clr_number_executor") return ClrNumberExecutorType::get(getContext());
    if (tag == "clr_number_promise_list") return ClrNumberPromiseListType::get(getContext());
    if (tag == "clr_string_array_list") return ClrStringArrayListType::get(getContext());
    if (tag == "clr_number_array_promise") return ClrNumberArrayPromiseType::get(getContext());
    if (tag == "clr_number_array_delegate") return ClrNumberArrayDelegateType::get(getContext());
    if (tag == "clr_weak_map") {
        mlir::Type element;
        if (mlir::failed(parser.parseLess()) || mlir::failed(parser.parseType(element)) ||
            mlir::failed(parser.parseGreater())) return {};
        if (!mlir::isa<NumberType, OptionalBooleanType, OptionalStringType, ClrRecordType,
                ClrRecordListType, ClrListType, StringArrayType>(element)) {
            parser.emitError(parser.getNameLoc(), "CLR weak map requires an optional or reference value type");
            return {};
        }
        return ClrWeakMapType::get(getContext(), element);
    }
    if (tag == "clr_list") {
        mlir::Type element;
        if (mlir::failed(parser.parseLess()) || mlir::failed(parser.parseType(element)) ||
            mlir::failed(parser.parseGreater())) return {};
        if (!mlir::isa<ClrClassType, ClrRecordType, ClrRecordListType, ClrListType, StringArrayType, OptionalStringType>(element)) {
            parser.emitError(parser.getNameLoc(), "CLR list requires a supported reference element type");
            return {};
        }
        return ClrListType::get(getContext(), element);
    }
    if (tag == "clr_class") {
        mlir::StringAttr name;
        if (mlir::failed(parser.parseLess()) || mlir::failed(parser.parseAttribute(name)) ||
            mlir::failed(parser.parseGreater())) return {};
        if (name.getValue().empty() || name.getValue().contains('\0')) {
            parser.emitError(parser.getNameLoc(), "CLR class requires a nonempty name");
            return {};
        }
        return ClrClassType::get(getContext(), mlir::StringAttr::get(getContext(), name.getValue()));
    }
    if (tag == "clr_record" || tag == "clr_record_list" || tag == "record_list_result" || tag == "clr_record_map" ||
        tag == "clr_ordered_record_map" || tag == "clr_numeric_record_map") {
        mlir::DictionaryAttr fields;
        if (mlir::failed(parser.parseLess()) || mlir::failed(parser.parseAttribute(fields)) ||
            mlir::failed(parser.parseGreater())) return {};
        if (!llvm::all_of(fields, [](mlir::NamedAttribute field) {
            if (field.getName().strref().empty() || field.getName().strref().contains('\0')) return false;
            if (auto marker = mlir::dyn_cast<mlir::StringAttr>(field.getValue()))
                return marker.getValue() == "self" || marker.getValue() == "self_list" ||
                    marker.getValue() == "self_ordered_map";
            auto type = mlir::dyn_cast<mlir::TypeAttr>(field.getValue());
            if (!type) return false;
            auto value = type.getValue();
            auto array = mlir::dyn_cast<mlir::MemRefType>(value);
            bool rawStrings = array && array.getRank() == 1 && array.isDynamicDim(0) &&
                mlir::isa<StringType>(array.getElementType()) && array.getLayout().isIdentity() &&
                !array.getMemorySpace();
            return value.isF64() || value.isSignlessInteger(1) || rawStrings ||
                mlir::isa<NumberType, StringType, OptionalBooleanType, OptionalStringType, ClrNumberResolverType,
                    RegExpType, RegExpArrayType, ClrDelegateType, ClrClassType, ClrRecordType, ClrRecordListType, ClrListType,
                    ClrRecordMapType, ClrNumericRecordMapType,
                    StringArrayType, NumericArrayType, BitArrayType, NumberStringArrayType, Uint8ArrayType, Uint16ArrayType, Int32ArrayType,
                    ByteRecordType, ByteViewType, Uint16ViewType, TextDecoderType, StringOrByteViewType, PrimitiveValueType,
                    ErrorType, ValueType>(value);
        })) {
            parser.emitError(parser.getNameLoc(), "CLR record requires supported named fields");
            return {};
        }
        if (tag == "clr_record") return ClrRecordType::get(getContext(), fields);
        if (tag == "record_list_result") return RecordListResultType::get(getContext(), fields);
        if (tag == "clr_record_map") return ClrRecordMapType::get(getContext(), fields);
        if (tag == "clr_numeric_record_map") return ClrNumericRecordMapType::get(getContext(), fields);
        if (tag == "clr_ordered_record_map") return ClrOrderedRecordMapType::get(getContext(), fields);
        return ClrRecordListType::get(getContext(), fields);
    }
    parser.emitError(parser.getNameLoc(), "unknown tsnet type: ") << tag;
    return {};
}
void Dialect::printType(mlir::Type type, mlir::DialectAsmPrinter &printer) const {
    if (mlir::isa<ValueType>(type)) { printer << "value"; return; }
    if (mlir::isa<NullType>(type)) { printer << "null"; return; }
    if (mlir::isa<Uint8ArrayType>(type)) { printer << "uint8_array"; return; }
    if (mlir::isa<ByteRecordType>(type)) { printer << "byte_record"; return; }
    if (mlir::isa<ByteViewType>(type)) { printer << "byte_view"; return; }
    if (mlir::isa<Uint16ViewType>(type)) { printer << "uint16_view"; return; }
    if (mlir::isa<TextDecoderType>(type)) { printer << "text_decoder"; return; }
    if (auto error = mlir::dyn_cast<ErrorType>(type)) {
        printer << "error";
        if (error.hasOwnFields()) printer << '<' << error.getFields() << '>';
        return;
    }
    if (mlir::isa<Uint32ArrayType>(type)) { printer << "uint32_array"; return; }
    if (mlir::isa<Uint16ArrayType>(type)) { printer << "uint16_array"; return; }
    if (mlir::isa<Int32ArrayType>(type)) { printer << "int32_array"; return; }
    if (mlir::isa<NumericArrayType>(type)) { printer << "numeric_array"; return; }
    if (mlir::isa<BitArrayType>(type)) { printer << "bit_array"; return; }
    if (mlir::isa<NumberStringArrayType>(type)) { printer << "number_string_array"; return; }
    if (mlir::isa<StringArrayType>(type)) { printer << "string_array"; return; }
    if (mlir::isa<NumericMapType>(type)) { printer << "numeric_map"; return; }
    if (mlir::isa<NumericSetType>(type)) { printer << "numeric_set"; return; }
    if (mlir::isa<RegExpType>(type)) { printer << "regexp"; return; }
    if (mlir::isa<RegExpArrayType>(type)) { printer << "regexp_array"; return; }
    if (mlir::isa<RegExpMatchType>(type)) { printer << "regexp_match"; return; }
    if (mlir::isa<StringOrRegExpType>(type)) { printer << "string_or_regexp"; return; }
    if (mlir::isa<StringOrByteViewType>(type)) { printer << "string_or_byte_view"; return; }
    if (mlir::isa<PrimitiveValueType>(type)) { printer << "primitive_value"; return; }
    if (mlir::isa<NumberType>(type)) { printer << "number"; return; }
    if (mlir::isa<OptionalBooleanType>(type)) { printer << "optional_boolean"; return; }
    if (mlir::isa<OptionalStringType>(type)) { printer << "optional_string"; return; }
    if (mlir::isa<CollectionBlockType>(type)) { printer << "collection_block"; return; }
    if (mlir::isa<CollectionViewType>(type)) { printer << "collection_view"; return; }
    if (auto delegate = mlir::dyn_cast<ClrDelegateType>(type)) {
        printer << "clr_delegate<" << delegate.getSignature() << '>';
        return;
    }
    if (mlir::isa<ClrNumberDelegateType>(type)) { printer << "clr_number_delegate"; return; }
    if (mlir::isa<ClrNumberDelegateListType>(type)) { printer << "clr_number_delegate_list"; return; }
    if (mlir::isa<ClrNumberUnaryDelegateType>(type)) { printer << "clr_number_unary_delegate"; return; }
    if (mlir::isa<ClrNumberPromiseType>(type)) { printer << "clr_number_promise"; return; }
    if (mlir::isa<ClrNumberResolverType>(type)) { printer << "clr_number_resolver"; return; }
    if (mlir::isa<ClrNumberExecutorType>(type)) { printer << "clr_number_executor"; return; }
    if (mlir::isa<ClrNumberPromiseListType>(type)) { printer << "clr_number_promise_list"; return; }
    if (mlir::isa<ClrStringArrayListType>(type)) { printer << "clr_string_array_list"; return; }
    if (mlir::isa<ClrNumberArrayPromiseType>(type)) { printer << "clr_number_array_promise"; return; }
    if (mlir::isa<ClrNumberArrayDelegateType>(type)) { printer << "clr_number_array_delegate"; return; }
    if (auto klass = mlir::dyn_cast<ClrClassType>(type)) {
        printer << "clr_class<" << klass.getClassName() << ">";
        return;
    }
    if (auto record = mlir::dyn_cast<ClrRecordType>(type)) {
        printer << "clr_record<" << record.getFields() << '>'; return;
    }
    if (auto map = mlir::dyn_cast<ClrRecordMapType>(type)) {
        printer << "clr_record_map<" << map.getFields() << '>'; return;
    }
    if (auto map = mlir::dyn_cast<ClrNumericRecordMapType>(type)) {
        printer << "clr_numeric_record_map<" << map.getFields() << '>'; return;
    }
    if (auto map = mlir::dyn_cast<ClrOrderedRecordMapType>(type)) {
        printer << "clr_ordered_record_map<" << map.getFields() << '>'; return;
    }
    if (auto map = mlir::dyn_cast<ClrWeakMapType>(type)) {
        printer << "clr_weak_map<" << map.getElementType() << '>'; return;
    }
    if (auto list = mlir::dyn_cast<ClrListType>(type)) {
        printer << "clr_list<" << list.getElementType() << '>'; return;
    }
    if (auto list = mlir::dyn_cast<ClrRecordListType>(type)) {
        printer << "clr_record_list<" << list.getFields() << '>'; return;
    }
    if (auto result = mlir::dyn_cast<RecordListResultType>(type)) {
        printer << "record_list_result<" << result.getFields() << '>'; return;
    }
    assert(mlir::isa<StringType>(type)); printer << "string";
}

namespace {
mlir::Type clrListElement(mlir::Type type) {
    if (auto list = mlir::dyn_cast<ClrListType>(type)) return list.getElementType();
    if (auto list = mlir::dyn_cast<ClrRecordListType>(type)) return list.getElementType();
    if (mlir::isa<ClrNumberDelegateListType>(type)) return ClrNumberDelegateType::get(type.getContext());
    if (mlir::isa<ClrNumberPromiseListType>(type)) return ClrNumberPromiseType::get(type.getContext());
    if (mlir::isa<ClrStringArrayListType>(type)) return StringArrayType::get(type.getContext());
    return {};
}
mlir::Type clrFieldType(mlir::Operation *operation) {
    auto receiver = operation->getOperand(0).getType();
    auto record = mlir::dyn_cast<ClrRecordType>(receiver);
    auto error = mlir::dyn_cast<ErrorType>(receiver);
    auto name = operation->getAttrOfType<mlir::StringAttr>("field");
    if (!name || operation->getAttrs().size() != 1) return {};
    mlir::DictionaryAttr fields;
    auto klass = mlir::dyn_cast<ClrClassType>(receiver);
    if (klass) {
        auto module = operation->getParentOfType<mlir::ModuleOp>();
        auto layouts = module ? module->getAttrOfType<mlir::DictionaryAttr>(classLayoutsAttr) : mlir::DictionaryAttr{};
        auto layout = layouts ? layouts.getAs<mlir::TypeAttr>(klass.getClassName().getValue()) : mlir::TypeAttr{};
        auto shape = layout ? mlir::dyn_cast<ClrRecordType>(layout.getValue()) : ClrRecordType{};
        if (!shape) return {};
        fields = shape.getFields();
    } else if (record) fields = record.getFields();
    else if (error) fields = error.getFields();
    else return {};
    if (auto marker = fields.getAs<mlir::StringAttr>(name.getValue())) {
        if (marker.getValue() == "self") return record;
        if (record && marker.getValue() == "self_list")
            return ClrRecordListType::get(record.getContext(), fields);
        if (record && marker.getValue() == "self_ordered_map")
            return ClrOrderedRecordMapType::get(record.getContext(), fields);
    }
    auto field = fields.getAs<mlir::TypeAttr>(name.getValue());
    return field ? field.getValue() : mlir::Type{};
}
}
mlir::LogicalResult ErrorNewOp::verify() {
    auto *op = getOperation();
    auto type = mlir::dyn_cast<ErrorType>(op->getResult(0).getType());
    if (!type || !type.hasOwnFields() || !op->getAttrs().empty() ||
        !mlir::isa<StringType>(op->getOperand(0).getType()) || !op->getOperand(1).getType().isSignlessInteger(1))
        return emitOpError("requires a string, presence flag, and Error result with own fields");
    return mlir::success();
}
mlir::LogicalResult ErrorBaseOp::verify() {
    auto *op = getOperation();
    auto from = mlir::dyn_cast<ErrorType>(op->getOperand(0).getType());
    auto to = mlir::dyn_cast<ErrorType>(op->getResult(0).getType());
    if (!from || !from.hasOwnFields() || !to || to.hasOwnFields() || !op->getAttrs().empty())
        return emitOpError("requires converting an Error with own fields to the base Error type");
    return mlir::success();
}
mlir::LogicalResult ClrDelegateOp::verify() {
    auto *op = getOperation();
    auto delegate = mlir::dyn_cast<ClrDelegateType>(op->getResult(0).getType());
    auto callee = op->getAttrOfType<mlir::FlatSymbolRefAttr>("callee");
    if (!delegate || !callee || op->getAttrs().size() != 1)
        return emitOpError("requires a delegate type and flat callee");
    auto target = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, callee);
    if (!target || target.isExternal())
        return emitOpError("requires a defined function with the matching signature");
    auto captures = op->getOperandTypes();
    auto signature = target.getFunctionType();
    if (captures.size() > 1 || (!captures.empty() &&
        (!mlir::isa<Uint8ArrayType, Uint16ArrayType, Int32ArrayType, ClrRecordType, ClrRecordListType>(captures.front()) ||
         signature.getNumInputs() == 0 || signature.getInput(0) != captures.front())) ||
        signature.getInputs().drop_front(captures.size()) != delegate.getSignature().getInputs() ||
        signature.getResults() != delegate.getSignature().getResults())
        return emitOpError("requires a matching signature with at most one bound array or record");
    return mlir::success();
}

mlir::LogicalResult ClrDelegateCallOp::verify() {
    auto *op = getOperation();
    if (op->getNumOperands() == 0 || !op->getAttrs().empty())
        return emitOpError("requires a delegate operand");
    auto delegate = mlir::dyn_cast<ClrDelegateType>(op->getOperand(0).getType());
    if (!delegate ||
        !llvm::equal(llvm::drop_begin(op->getOperandTypes()), delegate.getSignature().getInputs()) ||
        !llvm::equal(op->getResultTypes(), delegate.getSignature().getResults()))
        return emitOpError("requires arguments and results matching the delegate signature");
    return mlir::success();
}

mlir::LogicalResult ClrDelegateNullOp::verify() {
    auto *op = getOperation();
    if (!mlir::isa<ClrDelegateType>(op->getResult(0).getType()) || !op->getAttrs().empty())
        return emitOpError("requires a CLR delegate result");
    return mlir::success();
}

mlir::LogicalResult ClrDelegatePresentOp::verify() {
    auto *op = getOperation();
    if (!mlir::isa<ClrDelegateType>(op->getOperand(0).getType()) ||
        !op->getResult(0).getType().isInteger(1) || !op->getAttrs().empty())
        return emitOpError("requires a CLR delegate operand and i1 result");
    return mlir::success();
}

mlir::LogicalResult ClrNumberDelegateOp::verify() {
    auto *op = getOperation();
    auto callee = op->getAttrOfType<mlir::FlatSymbolRefAttr>("callee");
    auto type = op->getResult(0).getType();
    bool executor = mlir::isa<ClrNumberExecutorType>(type);
    bool action = mlir::isa<ClrNumberResolverType>(type);
    bool arrayInput = mlir::isa<ClrNumberArrayDelegateType>(type);
    bool unary = executor || action || arrayInput || mlir::isa<ClrNumberUnaryDelegateType>(type);
    auto context = type.getContext();
    mlir::Type parameter = executor ? mlir::Type(ClrNumberResolverType::get(context)) :
        arrayInput ? mlir::Type(NumericArrayType::get(context)) : mlir::Type(NumberType::get(context));
    unsigned captures = op->getNumOperands();
    if (!callee || op->getAttrs().size() != 1 || (!unary && !mlir::isa<ClrNumberDelegateType>(type)) ||
        captures > 1 || (captures == 1 && !mlir::isa<ClrRecordType>(op->getOperand(0).getType())))
        return emitOpError("requires a callee, an optional CLR capture record and a number delegate result");
    auto function = mlir::SymbolTable::lookupNearestSymbolFrom<mlir::func::FuncOp>(op, callee);
    if (!function || function.isExternal() || function.getNumArguments() != captures + unsigned(unary) ||
        !llvm::equal(function.getArgumentTypes().take_front(captures), op->getOperandTypes()) ||
        (unary && function.getArgumentTypes()[captures] != parameter) ||
        (executor || action ? function.getNumResults() != 0 :
            function.getNumResults() != 1 || !mlir::isa<NumberType>(function.getResultTypes()[0])))
        return emitOpError("callee signature must match the capture and the delegate");
    return mlir::success();
}
mlir::LogicalResult ClrNumberResolveOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !mlir::isa<ClrNumberResolverType>(op->getOperand(0).getType()) ||
        !mlir::isa<NumberType>(op->getOperand(1).getType()))
        return emitOpError("requires a number resolver and a number argument");
    return mlir::success();
}
mlir::LogicalResult ClrNumberDelegateCallOp::verify() {
    auto *op = getOperation();
    if (op->getAttrs().empty() && mlir::isa<NumberType>(op->getResult(0).getType())) {
        if (op->getNumOperands() == 1 && mlir::isa<ClrNumberDelegateType>(op->getOperand(0).getType()))
            return mlir::success();
        if (op->getNumOperands() == 2 && mlir::isa<ClrNumberUnaryDelegateType>(op->getOperand(0).getType()) &&
            mlir::isa<NumberType>(op->getOperand(1).getType())) return mlir::success();
    }
    return emitOpError("requires a number delegate and matching numeric arguments and result");
}
mlir::LogicalResult ClrRecordCastOp::verify() {
    auto *op = getOperation();
    auto from = op->getOperand(0).getType(), to = op->getResult(0).getType();
    if (!op->getAttrs().empty() ||
        !(mlir::isa<ValueType>(from) && mlir::isa<ClrRecordType>(to)) &&
        !(mlir::isa<ClrRecordType>(from) && mlir::isa<ValueType>(to)))
        return emitOpError("requires a CLR record and a value");
    return mlir::success();
}
mlir::LogicalResult ClrRecordNewOp::verify() {
    if (!getOperation()->getAttrs().empty() || !mlir::isa<ClrClassType, ClrRecordType>(getOperation()->getResult(0).getType()))
        return emitOpError("requires a CLR record result");
    return mlir::success();
}
static bool isClrReference(mlir::Type type) {
    // The IL writer checks the declaring type or method's class constraint.
    if (mlir::OpaqueType slot = mlir::dyn_cast<mlir::OpaqueType>(type)) {
        llvm::StringRef name = slot.getTypeData();
        unsigned index;
        return slot.getDialectNamespace() == "clr" &&
               (name.consume_front("m") || name.consume_front("t")) &&
               !name.getAsInteger(10, index);
    }
    if (mlir::isa<ClrClassType, ClrRecordType, ClrRecordListType, ClrListType, ByteRecordType>(type))
        return true;
    mlir::MemRefType array = mlir::dyn_cast<mlir::MemRefType>(type);
    if (!array)
        return false;
    do {
        if (!array.getLayout().isIdentity() || array.getMemorySpace() ||
            array.getRank() < 1 || array.getRank() > 32 || array.getNumDynamicDims() != array.getRank())
            return false;
        array = mlir::dyn_cast<mlir::MemRefType>(array.getElementType());
    } while (array);
    return true;
}
mlir::LogicalResult ClrRecordMissingOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !isClrReference(op->getResult(0).getType()))
        return emitOpError("requires a CLR reference result");
    return mlir::success();
}
mlir::LogicalResult RecordListResultPackOp::verify() {
    auto *op = getOperation();
    auto result = mlir::dyn_cast<RecordListResultType>(op->getResult(0).getType());
    if (!op->getAttrs().empty() || !result || result.getListType() != op->getOperand(0).getType() ||
        !op->getOperand(1).getType().isSignlessInteger(1))
        return emitOpError("requires a matching CLR record list and a boolean flag");
    return mlir::success();
}
mlir::LogicalResult RecordListResultListOp::verify() {
    auto *op = getOperation();
    auto input = mlir::dyn_cast<RecordListResultType>(op->getOperand(0).getType());
    if (!op->getAttrs().empty() || !input || input.getListType() != op->getResult(0).getType())
        return emitOpError("requires a result with the same CLR record list layout");
    return mlir::success();
}
mlir::LogicalResult RecordListResultFlagOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !mlir::isa<RecordListResultType>(op->getOperand(0).getType()) ||
        !op->getResult(0).getType().isSignlessInteger(1))
        return emitOpError("requires a CLR record list result and a boolean projection");
    return mlir::success();
}
mlir::LogicalResult ClrRecordEqualOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !isClrReference(op->getOperand(0).getType()) ||
        op->getOperand(0).getType() != op->getOperand(1).getType() ||
        !op->getResult(0).getType().isSignlessInteger(1))
        return emitOpError("requires matching CLR references and a boolean result");
    return mlir::success();
}
mlir::OpFoldResult ClrRecordEqualOp::fold(llvm::ArrayRef<mlir::Attribute>) {
    auto *op = getOperation();
    auto left = op->getOperand(0), right = op->getOperand(1);
    bool leftMissing = left.getDefiningOp<ClrRecordMissingOp>() != nullptr;
    bool rightMissing = right.getDefiningOp<ClrRecordMissingOp>() != nullptr;
    if ((leftMissing && rightMissing) || (left == right && !left.getDefiningOp<mlir::ub::PoisonOp>()))
        return mlir::BoolAttr::get(op->getContext(), true);
    if ((leftMissing && right.getDefiningOp<ClrRecordNewOp>()) ||
        (rightMissing && left.getDefiningOp<ClrRecordNewOp>()))
        return mlir::BoolAttr::get(op->getContext(), false);
    return {};
}
mlir::LogicalResult ClrRecordReadOp::verify() {
    if (clrFieldType(getOperation()) != getOperation()->getResult(0).getType())
        return emitOpError("result type must match a field of the CLR record");
    return mlir::success();
}
mlir::LogicalResult ClrRecordWriteOp::verify() {
    if (clrFieldType(getOperation()) != getOperation()->getOperand(1).getType())
        return emitOpError("value type must match a field of the CLR record");
    return mlir::success();
}
mlir::LogicalResult ClrListNewOp::verify() {
    auto *op = getOperation();
    if (!clrListElement(op->getResult(0).getType())) return emitOpError("requires a CLR list result");
    if (!op->getAttrs().empty()) {
        auto capacity = op->getAttrOfType<mlir::IntegerAttr>("capacity");
        if (op->getAttrs().size() != 1 || !capacity || !capacity.getType().isSignlessInteger(32) || capacity.getInt() < 0)
            return emitOpError("capacity must be a nonnegative i32 constant");
    }
    return mlir::success();
}
mlir::LogicalResult ClrListUpcastOp::verify() {
    auto *op = getOperation();
    auto source = mlir::dyn_cast<ClrClassType>(op->getOperand(0).getType());
    auto result = op->getResult(0).getType();
    auto module = op->getParentOfType<mlir::ModuleOp>();
    auto bases = module ? module->getAttrOfType<mlir::DictionaryAttr>(classListBasesAttr) : mlir::DictionaryAttr{};
    auto layouts = module ? module->getAttrOfType<mlir::DictionaryAttr>(classLayoutsAttr) : mlir::DictionaryAttr{};
    auto base = source && bases ? bases.getAs<mlir::TypeAttr>(source.getClassName().getValue()) : mlir::TypeAttr{};
    if (!op->getAttrs().empty() || !mlir::isa<ClrListType, ClrRecordListType>(result) ||
        !base || base.getValue() != result || !layouts || !layouts.get(source.getClassName().getValue()))
        return emitOpError("result must match the CLR class's declared list base");
    return mlir::success();
}
static ClrRecordType recordMapElement(mlir::Type type) {
    if (auto map = mlir::dyn_cast<ClrRecordMapType>(type)) return map.getElementType();
    if (auto map = mlir::dyn_cast<ClrNumericRecordMapType>(type)) return map.getElementType();
    if (auto map = mlir::dyn_cast<ClrOrderedRecordMapType>(type)) return map.getElementType();
    return {};
}

static bool recordMapKey(mlir::Type map, mlir::Type key) {
    return mlir::isa<ClrNumericRecordMapType>(map)
        ? key.isF64() || mlir::isa<NumberType>(key)
        : mlir::isa<StringType>(key);
}

mlir::LogicalResult ClrWeakMapNewOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !mlir::isa<ClrWeakMapType>(op->getResult(0).getType()))
        return emitOpError("requires a CLR weak map result");
    return mlir::success();
}

mlir::LogicalResult ClrWeakMapCallOp::verify() {
    auto *op = getOperation();
    auto method = op->getAttrOfType<mlir::StringAttr>("method");
    if (!method || op->getAttrs().size() != 1 || op->getNumOperands() < 2 ||
        !mlir::isa<ClrRecordType, ClrClassType>(op->getOperand(1).getType()))
        return emitOpError("requires a method, map and CLR object key");
    auto map = mlir::dyn_cast<ClrWeakMapType>(op->getOperand(0).getType());
    if (!map) return emitOpError("requires a CLR weak map receiver");
    auto result = op->getResult(0).getType();
    if (method.getValue() == "set" && op->getNumOperands() == 3 && result == map &&
        op->getOperand(2).getType() == map.getElementType()) return mlir::success();
    if (op->getNumOperands() == 2 &&
        ((method.getValue() == "get" && result == map.getElementType()) ||
         ((method.getValue() == "has" || method.getValue() == "delete") && result.isSignlessInteger(1))))
        return mlir::success();
    return emitOpError("weak map operation does not match its method and value type");
}

mlir::LogicalResult ClrRecordMapNewOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !recordMapElement(op->getResult(0).getType()))
        return emitOpError("requires a CLR record map result");
    return mlir::success();
}
mlir::LogicalResult ClrRecordMapReadOp::verify() {
    auto *op = getOperation();
    auto element = recordMapElement(op->getOperand(0).getType());
    if (!op->getAttrs().empty() || !recordMapKey(op->getOperand(0).getType(), op->getOperand(1).getType()) ||
        element != op->getResult(0).getType())
        return emitOpError("requires a matching key and record result");
    return mlir::success();
}
mlir::LogicalResult ClrRecordMapWriteOp::verify() {
    auto *op = getOperation();
    auto element = recordMapElement(op->getOperand(0).getType());
    if (!op->getAttrs().empty() || !recordMapKey(op->getOperand(0).getType(), op->getOperand(1).getType()) ||
        element != op->getOperand(2).getType())
        return emitOpError("requires a matching key and record value");
    return mlir::success();
}
mlir::LogicalResult ClrRecordMapKeysOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !mlir::isa<ClrOrderedRecordMapType>(op->getOperand(0).getType()) ||
        !mlir::isa<StringArrayType>(op->getResult(0).getType()))
        return emitOpError("requires an ordered CLR record map and a string array result");
    return mlir::success();
}
mlir::LogicalResult ClrListAppendOp::verify() {
    auto element = clrListElement(getOperation()->getOperand(0).getType());
    if (!element || getOperation()->getOperand(1).getType() != element || !getOperation()->getAttrs().empty())
        return emitOpError("value type must match the CLR list element type");
    return mlir::success();
}
mlir::LogicalResult ClrListReadOp::verify() {
    auto *op = getOperation();
    auto element = clrListElement(op->getOperand(0).getType());
    if (!element || !op->getOperand(1).getType().isSignlessInteger(32) ||
        op->getResult(0).getType() != element)
        return emitOpError("requires an i32 index and a matching CLR list element result");
    auto missing = op->getAttrOfType<mlir::BoolAttr>("null_on_missing");
    if (!op->getAttrs().empty() &&
        (op->getAttrs().size() != 1 || !missing || !missing.getValue() ||
            !mlir::isa<ClrRecordType, ClrRecordListType, ClrListType, StringArrayType, OptionalStringType>(element)))
        return emitOpError("null_on_missing requires a supported reference element");
    return mlir::success();
}
mlir::LogicalResult ClrListIndexOfOp::verify() {
    auto *op = getOperation();
    auto list = op->getOperand(0).getType();
    if (!mlir::isa<ClrRecordListType>(list) || op->getOperand(1).getType() != clrListElement(list) ||
        !op->getResult(0).getType().isSignlessInteger(32) || !op->getAttrs().empty())
        return emitOpError("requires a CLR record list, a matching element, and an i32 result");
    return mlir::success();
}
mlir::LogicalResult ClrListWriteOp::verify() {
    auto *op = getOperation();
    auto element = clrListElement(op->getOperand(0).getType());
    if (!element || !op->getOperand(1).getType().isSignlessInteger(32) ||
        op->getOperand(2).getType() != element || !op->getAttrs().empty())
        return emitOpError("requires an i32 index and a matching CLR list element");
    return mlir::success();
}
mlir::LogicalResult ClrListCountOp::verify() {
    if (!clrListElement(getOperation()->getOperand(0).getType()) ||
        !getOperation()->getResult(0).getType().isSignlessInteger(32) || !getOperation()->getAttrs().empty())
        return emitOpError("requires a CLR list and an i32 result");
    return mlir::success();
}
mlir::LogicalResult ClrListCopyOp::verify() {
    auto *op = getOperation();
    auto input = op->getOperand(0).getType();
    if (!mlir::isa<ClrRecordListType>(input) || op->getResult(0).getType() != input || !op->getAttrs().empty())
        return emitOpError("requires matching CLR record lists and no attributes");
    return mlir::success();
}
mlir::LogicalResult ClrListSortOp::verify() {
    auto *op = getOperation();
    auto list = op->getOperand(0).getType();
    auto delegate = mlir::dyn_cast<ClrDelegateType>(op->getOperand(1).getType());
    if (!mlir::isa<ClrRecordListType>(list) || !delegate || !op->getAttrs().empty())
        return emitOpError("requires a CLR record list and a comparator");
    auto element = clrListElement(list);
    auto signature = delegate.getSignature();
    if (signature.getNumInputs() != 2 || signature.getInput(0) != element || signature.getInput(1) != element ||
        signature.getNumResults() != 1 || !mlir::isa<NumberType>(signature.getResult(0)))
        return emitOpError("comparator must accept two list elements and return a number");
    return mlir::success();
}
mlir::LogicalResult ClrListReverseOp::verify() {
    auto *op = getOperation();
    if (!mlir::isa<ClrRecordListType>(op->getOperand(0).getType()) || !op->getAttrs().empty())
        return emitOpError("requires a CLR record list and no attributes");
    return mlir::success();
}
mlir::LogicalResult ClrListRemoveLastOp::verify() {
    auto *op = getOperation();
    if (!mlir::isa<ClrRecordListType>(op->getOperand(0).getType()) || !op->getAttrs().empty())
        return emitOpError("requires a CLR record list and no attributes");
    return mlir::success();
}
void StringConstantOp::build(mlir::OpBuilder &builder, mlir::OperationState &state, mlir::StringAttr value) {
    state.addTypes(StringType::get(builder.getContext())); state.addAttribute("value", value);
}
mlir::LogicalResult StringConstantOp::verify() {
    if (!mlir::isa<StringType>(getOperation()->getResult(0).getType())) return emitOpError("requires !tsnet.string result");
    if (!getOperation()->getAttrOfType<mlir::StringAttr>("value")) return emitOpError("requires a raw string 'value' attribute");
    if (getOperation()->getAttrs().size() != 1)
        return emitOpError("only the 'value' attribute is supported");
    // Byte validity is checked by the CLR backend using the shared WTF-8 decoder.
    return mlir::success();
}
mlir::OpFoldResult StringConstantOp::fold(llvm::ArrayRef<mlir::Attribute>) {
    return getOperation()->getAttrOfType<mlir::StringAttr>("value");
}
mlir::LogicalResult ProvenStringOp::verify() {
    auto *op = getOperation();
    if (op->getNumOperands() != 2 || !op->getAttrs().empty() ||
        !mlir::isa<StringType>(op->getOperand(0).getType()) ||
        !op->getOperand(1).getType().isSignlessInteger(1) ||
        !mlir::isa<StringType>(op->getResult(0).getType()))
        return emitOpError("requires (non-null string payload, i1 defined) -> string without attributes");
    return mlir::success();
}
static mlir::OpFoldResult foldDefinedPayload(mlir::Operation *op) {
    mlir::IntegerAttr flag;
    if (mlir::matchPattern(op->getOperand(1), mlir::m_Constant(&flag)) && !flag.getValue().isZero())
        return op->getOperand(0);
    return {};
}
mlir::OpFoldResult ProvenStringOp::fold(llvm::ArrayRef<mlir::Attribute>) {
    return foldDefinedPayload(getOperation());
}
mlir::LogicalResult ProvenNumberOp::verify() {
    auto *op = getOperation();
    if (!op->getAttrs().empty() || !op->getOperand(0).getType().isF64() ||
        !op->getOperand(1).getType().isSignlessInteger(1) || !op->getResult(0).getType().isF64())
        return emitOpError("requires (f64 payload, i1 defined) -> f64 without attributes");
    return mlir::success();
}
mlir::OpFoldResult ProvenNumberOp::fold(llvm::ArrayRef<mlir::Attribute>) {
    return foldDefinedPayload(getOperation());
}
template<typename Concrete>
mlir::LogicalResult ScalarAbiOp<Concrete>::verify() {
    auto *op = this->getOperation();
    bool pack = mlir::isa<NumberPackOp, BooleanPackOp, StringPackOp>(op);
    if (op->getNumOperands() != (pack ? 2u : 1u) || !op->getAttrs().empty())
        return this->emitOpError("invalid optional scalar operands or attributes");
    auto flag = mlir::IntegerType::get(op->getContext(), 1);
    bool number = mlir::isa<NumberPackOp, NumberPayloadOp, NumberDefinedOp>(op);
    bool boolean = mlir::isa<BooleanPackOp, BooleanPayloadOp, BooleanDefinedOp>(op);
    mlir::Type optional = number ? mlir::Type(NumberType::get(op->getContext())) : boolean ?
        mlir::Type(OptionalBooleanType::get(op->getContext())) : mlir::Type(OptionalStringType::get(op->getContext()));
    mlir::Type payload = number ? mlir::Type(mlir::Float64Type::get(op->getContext())) : boolean ?
        mlir::Type(flag) : mlir::Type(StringType::get(op->getContext()));
    if (pack) {
        if (op->getOperand(0).getType() != payload || op->getOperand(1).getType() != flag || op->getResult(0).getType() != optional)
            return this->emitOpError("invalid optional scalar packing types");
    } else if (op->getOperand(0).getType() != optional ||
        op->getResult(0).getType() != (mlir::isa<NumberPayloadOp, BooleanPayloadOp, StringPayloadOp>(op) ? payload : mlir::Type(flag)))
        return this->emitOpError("invalid optional scalar projection");
    return mlir::success();
}
template class ScalarAbiOp<NumberPackOp>;
template class ScalarAbiOp<NumberPayloadOp>;
template class ScalarAbiOp<NumberDefinedOp>;
template class ScalarAbiOp<BooleanPackOp>;
template class ScalarAbiOp<BooleanPayloadOp>;
template class ScalarAbiOp<BooleanDefinedOp>;
template class ScalarAbiOp<StringPackOp>;
template class ScalarAbiOp<StringPayloadOp>;
template class ScalarAbiOp<StringDefinedOp>;
static mlir::Operation *packedOperand(mlir::Operation *op) {
    auto *source = op->getOperand(0).getDefiningOp();
    return source && mlir::isa<NumberPackOp, BooleanPackOp, StringPackOp>(source) ? source : nullptr;
}
// LLVM 19 SCCP does not subscribe to changes in a folded value that is not
// an operation operand. Projection folds returning a pack's operand can thus
// freeze a loop value at its first iteration. Rewrite actual SSA uses instead.
template<typename Projection>
struct DefinedProjection : mlir::OpRewritePattern<Projection> {
    using mlir::OpRewritePattern<Projection>::OpRewritePattern;
    mlir::LogicalResult matchAndRewrite(Projection projection, mlir::PatternRewriter &rewriter) const override {
        auto *pack = packedOperand(projection.getOperation());
        if (!pack) return mlir::failure();
        rewriter.replaceOp(projection, pack->getOperand(1));
        return mlir::success();
    }
};
template<typename Projection>
struct PayloadProjection : mlir::OpRewritePattern<Projection> {
    using mlir::OpRewritePattern<Projection>::OpRewritePattern;
    mlir::LogicalResult matchAndRewrite(Projection projection, mlir::PatternRewriter &rewriter) const override {
        auto *op = projection.getOperation();
        auto *pack = packedOperand(op);
        mlir::IntegerAttr flag;
        if (!pack || !mlir::matchPattern(pack->getOperand(1), mlir::m_Constant(&flag))) return mlir::failure();
        if (!flag.getValue().isZero()) rewriter.replaceOp(projection, pack->getOperand(0));
        else {
            auto type = op->getResult(0).getType();
            mlir::Attribute zero = type.isF64() ? mlir::Attribute(mlir::FloatAttr::get(type, 0.0)) :
                type.isSignlessInteger(1) ? mlir::Attribute(mlir::IntegerAttr::get(type, 0)) :
                mlir::Attribute(mlir::StringAttr::get(op->getContext(), ""));
            auto *constant = op->getDialect()->materializeConstant(rewriter, zero, type, op->getLoc());
            rewriter.replaceOp(projection, constant->getResult(0));
        }
        return mlir::success();
    }
};
void NumberDefinedOp::getCanonicalizationPatterns(mlir::RewritePatternSet &patterns, mlir::MLIRContext *context) { patterns.add<DefinedProjection<NumberDefinedOp>>(context); }
void BooleanDefinedOp::getCanonicalizationPatterns(mlir::RewritePatternSet &patterns, mlir::MLIRContext *context) { patterns.add<DefinedProjection<BooleanDefinedOp>>(context); }
void StringDefinedOp::getCanonicalizationPatterns(mlir::RewritePatternSet &patterns, mlir::MLIRContext *context) { patterns.add<DefinedProjection<StringDefinedOp>>(context); }
void NumberPayloadOp::getCanonicalizationPatterns(mlir::RewritePatternSet &patterns, mlir::MLIRContext *context) { patterns.add<PayloadProjection<NumberPayloadOp>>(context); }
void BooleanPayloadOp::getCanonicalizationPatterns(mlir::RewritePatternSet &patterns, mlir::MLIRContext *context) { patterns.add<PayloadProjection<BooleanPayloadOp>>(context); }
void StringPayloadOp::getCanonicalizationPatterns(mlir::RewritePatternSet &patterns, mlir::MLIRContext *context) { patterns.add<PayloadProjection<StringPayloadOp>>(context); }
mlir::Operation *Dialect::materializeConstant(mlir::OpBuilder &builder, mlir::Attribute value,
    mlir::Type type, mlir::Location location) {
    if (type.isF64() && mlir::isa<mlir::FloatAttr>(value))
        return builder.create<mlir::arith::ConstantOp>(location, type, mlir::cast<mlir::FloatAttr>(value));
    if (type.isSignlessInteger(1) && mlir::isa<mlir::IntegerAttr>(value))
        return builder.create<mlir::arith::ConstantOp>(location, type, mlir::cast<mlir::IntegerAttr>(value));
    auto string = mlir::dyn_cast<mlir::StringAttr>(value);
    if (!string || !mlir::isa<StringType>(type)) return nullptr;
    return builder.create<StringConstantOp>(location, string);
}

mlir::LogicalResult LocalOp::verify() {
    auto type = mlir::dyn_cast<mlir::MemRefType>(getOperation()->getResult(0).getType());
    if (!type || type.getRank() != 1 || type.getDimSize(0) != 1 || !type.getLayout().isIdentity())
        return emitOpError("requires an identity-layout memref<1xT>");
    auto space = type.getMemorySpace();
    auto integer = mlir::dyn_cast_or_null<mlir::IntegerAttr>(space);
    auto element = type.getElementType();
    auto reference = mlir::dyn_cast_or_null<mlir::StringAttr>(space);
    if (reference && reference.getValue() == "tsnet.byref") {
        if (element.isF32() || element.isF64() || element.isSignlessInteger(1) ||
            element.isInteger(8) || element.isInteger(16) || element.isInteger(32) || element.isInteger(64) ||
            mlir::isa<StringType, Uint8ArrayType, Uint16ArrayType, Int32ArrayType, ClrClassType, mlir::MemRefType>(element))
            return getOperation()->getAttrs().empty() ? mlir::success() : emitOpError("does not support attributes");
        return emitOpError("unsupported managed reference element");
    }
    if (space && (!integer || !integer.getValue().isZero()))
        return emitOpError("requires the default memory space or a managed reference");
    if (!element.isF64() && !element.isSignlessInteger(1) && !element.isSignlessInteger(32) &&
        !mlir::isa<StringType, ValueType, NullType, PrimitiveValueType, Uint8ArrayType, ByteRecordType, ByteViewType, Uint16ViewType, TextDecoderType, ErrorType, Uint16ArrayType, Int32ArrayType, Uint32ArrayType, NumericArrayType, BitArrayType, NumberStringArrayType, NumericMapType, NumericSetType, RegExpType, RegExpArrayType, RegExpMatchType, StringArrayType, ClrClassType, ClrRecordType, ClrRecordListType, ClrRecordMapType, ClrNumericRecordMapType, ClrOrderedRecordMapType,
            StringOrByteViewType, ClrListType, ClrDelegateType, ClrNumberDelegateListType, ClrNumberUnaryDelegateType, ClrNumberPromiseType, ClrNumberResolverType,
            ClrNumberPromiseListType, ClrNumberArrayPromiseType, ClrStringArrayListType, RecordListResultType, ClrWeakMapType>(element))
        return emitOpError("requires a supported local element type");
    if (!getOperation()->getAttrs().empty()) return emitOpError("does not support attributes");
    return mlir::success();
}
void LocalOp::getEffects(llvm::SmallVectorImpl<mlir::MemoryEffects::EffectInstance> &effects) {
    effects.emplace_back(mlir::MemoryEffects::Allocate::get(), getOperation()->getResult(0));
}
llvm::SmallVector<mlir::MemorySlot> LocalOp::getPromotableSlots() {
    auto result = getOperation()->getResult(0);
    return {{result, mlir::cast<mlir::MemRefType>(result.getType()).getElementType()}};
}
mlir::Value LocalOp::getDefaultValue(const mlir::MemorySlot &slot, mlir::OpBuilder &builder) {
    return builder.create<mlir::ub::PoisonOp>(getLoc(), slot.elemType);
}
std::optional<mlir::PromotableAllocationOpInterface> LocalOp::handlePromotionComplete(
    const mlir::MemorySlot &, mlir::Value defaultValue, mlir::OpBuilder &) {
    if (defaultValue.use_empty()) defaultValue.getDefiningOp()->erase();
    getOperation()->erase();
    return std::nullopt;
}
}
