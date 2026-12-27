#include "snapshot.h"
#include "tsnet_dialect.h"
#include "clr_records.h"
#include "mlir/Dialect/Arith/IR/Arith.h"
#include "mlir/Dialect/Func/IR/FuncOps.h"
#include "mlir/Interfaces/ControlFlowInterfaces.h"
#include "mlir/IR/BuiltinTypes.h"
#include "llvm/ADT/DenseMap.h"
#include "llvm/ADT/StringExtras.h"
#include "llvm/Support/JSON.h"
#include "llvm/Support/raw_ostream.h"
#include <stdexcept>
#include <algorithm>
#include <optional>

namespace {
using llvm::json::Array;
using llvm::json::Object;
using llvm::json::Value;

std::string hex(llvm::StringRef bytes) { return llvm::toHex(bytes, true); }
// A Portable PDB point describes one physical frame. Inlining retains the
// callee's source, but cannot create additional CLR frames. Conflicting fused
// locations have no single truthful point.
bool sourceLocation(mlir::Location loc, std::optional<mlir::FileLineColLoc> &point,
                    unsigned depth = 0) {
    if (depth > 128) return false;
    if (auto file = mlir::dyn_cast<mlir::FileLineColLoc>(loc)) {
        auto name = file.getFilename().getValue();
        if (file.getLine() == 0 || file.getLine() > 0xfeefed ||
            name.empty() || name == "-" || name.contains('\0') || !llvm::json::isUTF8(name)) return true;
        if (point && *point != file) return false;
        point = file;
    } else if (auto name = mlir::dyn_cast<mlir::NameLoc>(loc)) {
        return sourceLocation(name.getChildLoc(), point, depth + 1);
    } else if (auto call = mlir::dyn_cast<mlir::CallSiteLoc>(loc)) {
        return sourceLocation(call.getCallee(), point, depth + 1);
    } else if (auto fused = mlir::dyn_cast<mlir::FusedLoc>(loc)) {
        for (auto child : fused.getLocations())
            if (!sourceLocation(child, point, depth + 1)) return false;
    }
    return true;
}
template<class T> std::string display(T value) {
    std::string text; llvm::raw_string_ostream out(text); value.print(out); return text;
}
Object type(mlir::Type t);
Object clrRecordType(mlir::DictionaryAttr fields, const char *kind) {
    Array entries;
    for (auto field : fields) {
        auto marker = mlir::dyn_cast<mlir::StringAttr>(field.getValue());
        const char *markerKind = "clr_record_self";
        if (marker && marker.getValue() == "self_list") markerKind = "clr_record_self_list";
        if (marker && marker.getValue() == "self_ordered_map") markerKind = "clr_record_self_ordered_map";
        entries.push_back(Object{{"nameHex", hex(field.getName().strref())},
            {"type", marker ? Object{{"kind", markerKind}} :
                type(mlir::cast<mlir::TypeAttr>(field.getValue()).getValue())}});
    }
    return Object{{"kind", kind}, {"fields", std::move(entries)}};
}
Object type(mlir::Type t) {
    if (mlir::isa<tsnet::StringType>(t)) return Object{{"kind", "string"}};
    if (mlir::isa<tsnet::ValueType>(t)) return Object{{"kind", "value"}};
    if (mlir::isa<tsnet::NullType>(t)) return Object{{"kind", "null"}};
    if (mlir::isa<tsnet::Uint8ArrayType>(t)) return Object{{"kind", "uint8_array"}};
    if (mlir::isa<tsnet::ByteRecordType>(t)) return Object{{"kind", "byte_record"}};
    if (mlir::isa<tsnet::ByteViewType>(t)) return Object{{"kind", "byte_view"}};
    if (mlir::isa<tsnet::Uint16ViewType>(t)) return Object{{"kind", "uint16_view"}};
    if (mlir::isa<tsnet::TextDecoderType>(t)) return Object{{"kind", "text_decoder"}};
    if (auto error = mlir::dyn_cast<tsnet::ErrorType>(t)) return clrRecordType(error.getFields(), "error");
    if (mlir::isa<tsnet::Uint32ArrayType>(t)) return Object{{"kind", "uint32_array"}};
    if (mlir::isa<tsnet::Uint16ArrayType>(t)) return Object{{"kind", "uint16_array"}};
    if (mlir::isa<tsnet::Int32ArrayType>(t)) return Object{{"kind", "int32_array"}};
    if (mlir::isa<tsnet::NumericArrayType>(t)) return Object{{"kind", "numeric_array"}};
    if (mlir::isa<tsnet::BitArrayType>(t)) return Object{{"kind", "bit_array"}};
    if (mlir::isa<tsnet::NumberStringArrayType>(t)) return Object{{"kind", "number_string_array"}};
    if (mlir::isa<tsnet::StringArrayType>(t)) return Object{{"kind", "string_array"}};
    if (mlir::isa<tsnet::NumericMapType>(t)) return Object{{"kind", "numeric_map"}};
    if (mlir::isa<tsnet::NumericSetType>(t)) return Object{{"kind", "numeric_set"}};
    if (mlir::isa<tsnet::RegExpType>(t)) return Object{{"kind", "regexp"}};
    if (mlir::isa<tsnet::RegExpArrayType>(t)) return Object{{"kind", "regexp_array"}};
    if (mlir::isa<tsnet::RegExpMatchType>(t)) return Object{{"kind", "regexp_match"}};
    if (mlir::isa<tsnet::StringOrRegExpType>(t)) return Object{{"kind", "string_or_regexp"}};
    if (mlir::isa<tsnet::StringOrByteViewType>(t)) return Object{{"kind", "string_or_byte_view"}};
    if (mlir::isa<tsnet::PrimitiveValueType>(t)) return Object{{"kind", "primitive_value"}};
    if (mlir::isa<tsnet::NumberType>(t)) return Object{{"kind", "number"}};
    if (mlir::isa<tsnet::OptionalBooleanType>(t)) return Object{{"kind", "optional_boolean"}};
    if (mlir::isa<tsnet::OptionalStringType>(t)) return Object{{"kind", "optional_string"}};
    if (mlir::isa<tsnet::CollectionBlockType>(t)) return Object{{"kind", "collection_block"}};
    if (mlir::isa<tsnet::CollectionViewType>(t)) return Object{{"kind", "collection_view"}};
    if (auto delegate = mlir::dyn_cast<tsnet::ClrDelegateType>(t)) {
        Array inputs, outputs;
        for (auto input : delegate.getSignature().getInputs()) inputs.push_back(type(input));
        for (auto output : delegate.getSignature().getResults()) outputs.push_back(type(output));
        return Object{{"kind", "clr_delegate"}, {"inputs", std::move(inputs)}, {"outputs", std::move(outputs)}};
    }
    if (mlir::isa<tsnet::ClrNumberDelegateType>(t)) return Object{{"kind", "clr_number_delegate"}};
    if (mlir::isa<tsnet::ClrNumberDelegateListType>(t)) return Object{{"kind", "clr_number_delegate_list"}};
    if (mlir::isa<tsnet::ClrNumberUnaryDelegateType>(t)) return Object{{"kind", "clr_number_unary_delegate"}};
    if (mlir::isa<tsnet::ClrNumberPromiseType>(t)) return Object{{"kind", "clr_number_promise"}};
    if (mlir::isa<tsnet::ClrNumberResolverType>(t)) return Object{{"kind", "clr_number_resolver"}};
    if (mlir::isa<tsnet::ClrNumberExecutorType>(t)) return Object{{"kind", "clr_number_executor"}};
    if (mlir::isa<tsnet::ClrNumberPromiseListType>(t)) return Object{{"kind", "clr_number_promise_list"}};
    if (mlir::isa<tsnet::ClrStringArrayListType>(t)) return Object{{"kind", "clr_string_array_list"}};
    if (mlir::isa<tsnet::ClrNumberArrayPromiseType>(t)) return Object{{"kind", "clr_number_array_promise"}};
    if (mlir::isa<tsnet::ClrNumberArrayDelegateType>(t)) return Object{{"kind", "clr_number_array_delegate"}};
    if (auto klass = mlir::dyn_cast<tsnet::ClrClassType>(t))
        return Object{{"kind", "clr_class"}, {"dataHex", hex(klass.getClassName().getValue())}};
    if (auto record = mlir::dyn_cast<tsnet::ClrRecordType>(t)) return clrRecordType(record.getFields(), "clr_record");
    if (auto map = mlir::dyn_cast<tsnet::ClrRecordMapType>(t)) return clrRecordType(map.getFields(), "clr_record_map");
    if (auto map = mlir::dyn_cast<tsnet::ClrNumericRecordMapType>(t)) return clrRecordType(map.getFields(), "clr_numeric_record_map");
    if (auto map = mlir::dyn_cast<tsnet::ClrOrderedRecordMapType>(t)) return clrRecordType(map.getFields(), "clr_ordered_record_map");
    if (auto list = mlir::dyn_cast<tsnet::ClrRecordListType>(t)) return clrRecordType(list.getFields(), "clr_record_list");
    if (auto result = mlir::dyn_cast<tsnet::RecordListResultType>(t)) return clrRecordType(result.getFields(), "record_list_result");
    if (auto map = mlir::dyn_cast<tsnet::ClrWeakMapType>(t)) return Object{{"kind", "clr_weak_map"}, {"element", type(map.getElementType())}};
    if (auto list = mlir::dyn_cast<tsnet::ClrListType>(t)) return Object{{"kind", "clr_list"}, {"element", type(list.getElementType())}};
    if (t.isF32()) return Object{{"kind", "f32"}};
    if (t.isF64()) return Object{{"kind", "f64"}};
    if (t.isIndex()) return Object{{"kind", "index"}};
    if (auto integer = mlir::dyn_cast<mlir::IntegerType>(t))
        return Object{{"kind", "integer"}, {"width", integer.getWidth()},
            {"signedness", integer.isSignless() ? "signless" : integer.isSigned() ? "signed" : "unsigned"}};
    if (auto memref = mlir::dyn_cast<mlir::MemRefType>(t)) {
        Array shape;
        for (int64_t dim : memref.getShape()) shape.push_back(mlir::ShapedType::isDynamic(dim) ? -1 : dim);
        auto space = memref.getMemorySpace();
        auto reference = mlir::dyn_cast_or_null<mlir::StringAttr>(space);
        if (reference && reference.getValue() == "tsnet.byref")
            return Object{{"kind", "clr_array_ref"}, {"shape", std::move(shape)},
                {"element", type(memref.getElementType())}, {"identityLayout", memref.getLayout().isIdentity()}};
        auto integer = mlir::dyn_cast_or_null<mlir::IntegerAttr>(space);
        bool defaultSpace = !space || (integer && integer.getValue().isZero());
        return Object{{"kind", "memref"}, {"shape", std::move(shape)},
            {"element", type(memref.getElementType())}, {"identityLayout", memref.getLayout().isIdentity()},
            {"defaultMemorySpace", defaultSpace}};
    }
    if (auto opaque = mlir::dyn_cast<mlir::OpaqueType>(t))
        return Object{{"kind", "opaque"}, {"namespaceHex", hex(opaque.getDialectNamespace())},
            {"dataHex", hex(opaque.getTypeData())}};
    return Object{{"kind", "unsupported"}, {"displayHex", hex(display(t))}};
}
Object attribute(mlir::Attribute a) {
    if (auto str = mlir::dyn_cast<mlir::StringAttr>(a))
        return Object{{"kind", "string"}, {"hex", hex(str.getValue())}};
    if (auto symbol = mlir::dyn_cast<mlir::FlatSymbolRefAttr>(a))
        return Object{{"kind", "symbol"}, {"hex", hex(symbol.getValue())}};
    if (auto integer = mlir::dyn_cast<mlir::IntegerAttr>(a)) {
        const auto &bits = integer.getValue();
        if (bits.getBitWidth() <= 64)
            return Object{{"kind", "integer"}, {"width", bits.getBitWidth()},
                {"hex", llvm::utohexstr(bits.getZExtValue())}, {"type", type(integer.getType())}};
    }
    if (auto number = mlir::dyn_cast<mlir::FloatAttr>(a)) {
        if (number.getType().isF64() || number.getType().isF32())
            return Object{{"kind", "float"}, {"hex", llvm::utohexstr(number.getValue().bitcastToAPInt().getZExtValue())},
                {"type", type(number.getType())}};
    }
    if (auto flags = mlir::dyn_cast<mlir::arith::FastMathFlagsAttr>(a))
        return Object{{"kind", "flags"}, {"hex", llvm::utohexstr(static_cast<uint64_t>(flags.getValue()))}};
    if (auto flags = mlir::dyn_cast<mlir::arith::IntegerOverflowFlagsAttr>(a))
        return Object{{"kind", "flags"}, {"hex", llvm::utohexstr(static_cast<uint64_t>(flags.getValue()))}};
    if (auto integers = mlir::dyn_cast<mlir::DenseI32ArrayAttr>(a)) {
        Array values; for (auto v : integers.asArrayRef()) values.push_back(v);
        return Object{{"kind", "i32array"}, {"integers", std::move(values)}};
    }
    return Object{{"kind", "unsupported"}, {"displayHex", hex(display(a))}};
}
Array attributes(llvm::ArrayRef<mlir::NamedAttribute> attrs) {
    Array result;
    for (auto a : attrs)
        result.push_back(Object{{"nameHex", hex(a.getName().getValue())}, {"value", attribute(a.getValue())}});
    return result;
}

struct FunctionExporter {
    llvm::DenseMap<mlir::Value, int> values;
    llvm::DenseMap<mlir::Block *, int> blocks;
    Array definitions(mlir::ValueRange range) {
        Array result;
        for (auto v : range) result.push_back(Object{{"id", values.lookup(v)}, {"type", type(v.getType())}});
        return result;
    }
    Array operands(mlir::ValueRange range) {
        Array result;
        for (auto v : range) {
            auto found = values.find(v);
            if (found == values.end()) throw std::runtime_error("Value outside function CFG");
            result.push_back(found->second);
        }
        return result;
    }
    Object operation(mlir::Operation &op) {
        if (!llvm::json::isUTF8(op.getName().getStringRef()))
            throw std::runtime_error("Operation names must be valid UTF-8");
        // getAttrs includes inherent properties for registered operations, but
        // arbitrary property storage on an unregistered operation has no schema.
        if (!op.getRegisteredInfo() && op.getPropertiesAsAttribute())
            throw std::runtime_error("Opaque properties on unregistered operations are unsupported");
        Array successors;
        if (op.getNumSuccessors()) {
            auto branch = mlir::dyn_cast<mlir::BranchOpInterface>(&op);
            if (!branch) throw std::runtime_error("Successors without BranchOpInterface are unsupported");
            for (unsigned i = 0; i < op.getNumSuccessors(); i++) {
                auto forwarded = branch.getSuccessorOperands(i);
                if (forwarded.getProducedOperandCount()) throw std::runtime_error("Produced branch arguments are unsupported");
                auto found = blocks.find(op.getSuccessor(i));
                if (found == blocks.end() || op.getSuccessor(i)->getParent() != op.getParentRegion())
                    throw std::runtime_error("Branch leaves region CFG");
                successors.push_back(Object{{"block", found->second}, {"arguments", operands(forwarded.getForwardedOperands())}});
            }
        }
        Array regions;
        for (auto &nested : op.getRegions()) regions.push_back(Object{{"blocks", region(nested)}});
        Object result{{"name", op.getName().getStringRef()}, {"operands", operands(op.getOperands())},
            {"results", definitions(op.getResults())}, {"attributes", attributes(op.getAttrs())},
            {"successors", std::move(successors)}, {"regions", std::move(regions)}};
        std::optional<mlir::FileLineColLoc> point;
        if (sourceLocation(op.getLoc(), point) && point)
            result["source"] = Object{{"fileHex", hex(point->getFilename().getValue())},
                {"line", point->getLine()}, {"column", std::min(65533u, std::max(1u, point->getColumn()))}};
        return result;
    }
    void index(mlir::Region &region, int &next) {
        for (auto &block : region) {
            blocks[&block] = static_cast<int>(blocks.size());
            for (auto arg : block.getArguments()) values[arg] = next++;
            for (auto &op : block) {
                for (auto result : op.getResults()) values[result] = next++;
                for (auto &nested : op.getRegions()) index(nested, next);
            }
        }
    }
    Array region(mlir::Region &region) {
        Array body;
        for (auto &block : region) {
            Array operations;
            for (auto &op : block) operations.push_back(operation(op));
            body.push_back(Object{{"id", blocks.lookup(&block)}, {"arguments", definitions(block.getArguments())},
                {"operations", std::move(operations)}});
        }
        return body;
    }
    Object run(mlir::func::FuncOp function) {
        int next = 0;
        index(function.getBody(), next);
        auto body = region(function.getBody());
        Array inputs, outputs, extra;
        for (auto t : function.getArgumentTypes()) inputs.push_back(type(t));
        for (auto t : function.getResultTypes()) outputs.push_back(type(t));
        for (auto a : function->getAttrs()) {
            auto name = a.getName().getValue();
            if (name != "sym_name" && name != "function_type" && name != "sym_visibility")
                extra.push_back(Object{{"nameHex", hex(name)}, {"value", attribute(a.getValue())}});
        }
        auto visibility = function.getVisibility();
        return Object{{"nameHex", hex(function.getSymName())},
            {"visibility", visibility == mlir::SymbolTable::Visibility::Private ? "private" :
                visibility == mlir::SymbolTable::Visibility::Public ? "public" : "nested"},
            {"inputs", std::move(inputs)}, {"outputs", std::move(outputs)}, {"blocks", std::move(body)},
            {"attributes", std::move(extra)}};
    }
};
}

std::string tsnetSnapshot(mlir::ModuleOp module) {
    Array functions;
    for (auto &op : module.getBody()->getOperations()) {
        auto function = mlir::dyn_cast<mlir::func::FuncOp>(op);
        if (!function) throw std::runtime_error("Only func.func is supported at module scope by the IL snapshot");
        functions.push_back(FunctionExporter().run(function));
    }
    Array layouts;
    Array listBases;
    llvm::SmallVector<mlir::NamedAttribute> moduleAttrs;
    for (auto attr : module->getAttrs()) {
        bool listBase = attr.getName().strref() == tsnet::classListBasesAttr;
        if (!listBase && attr.getName().strref() != tsnet::classLayoutsAttr) {
            moduleAttrs.push_back(attr);
            continue;
        }
        auto declarations = mlir::dyn_cast<mlir::DictionaryAttr>(attr.getValue());
        if (!declarations) throw std::runtime_error("CLR class metadata requires a dictionary");
        for (auto declaration : declarations) {
            auto value = mlir::dyn_cast<mlir::TypeAttr>(declaration.getValue());
            auto name = declaration.getName().strref();
            if (!value || name.empty() || name.contains('\0'))
                throw std::runtime_error("CLR class metadata requires names and types");
            auto declaredType = value.getValue();
            if (listBase ? !mlir::isa<tsnet::ClrListType, tsnet::ClrRecordListType>(declaredType)
                         : !mlir::isa<tsnet::ClrRecordType>(declaredType))
                throw std::runtime_error("CLR classes require record layouts and CLR list bases");
            (listBase ? listBases : layouts).push_back(Object{{"nameHex", hex(name)}, {"type", type(declaredType)}});
        }
    }
    Object snapshot{{"version", 3}, {"indexBits", 64}, {"attributes", attributes(moduleAttrs)},
        {"functions", std::move(functions)}};
    if (!layouts.empty()) snapshot["classLayouts"] = std::move(layouts);
    if (!listBases.empty()) snapshot["classListBases"] = std::move(listBases);
    std::string text; llvm::raw_string_ostream out(text); out << Value(std::move(snapshot));
    return text;
}
