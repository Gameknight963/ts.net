package main

import (
	"bytes"
	"context"
	"encoding/binary"
	"fmt"
	"math/big"
	"strconv"
	"strings"
	"unicode"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
	"github.com/microsoft/typescript-go/internal/core"
	"github.com/microsoft/typescript-go/internal/evaluator"
	"github.com/microsoft/typescript-go/internal/scanner"
)

// Versioned, pointer-free typed IR. Display strings are never used as types.
type irType struct{ kind, name, fields, element, numberElement, numberElementArrayFamily, numberIndexFlags, flags int }

const irNullableStringFlag = 2
const irOptionalStringFlag = 4
const irTypedErrorFlag = 8
const irRegExpTypeKind = 8

const (
	irNumberIndexMayBeUndefined = 1
	irNumberIndexMayBeNull      = 2
)

type irField struct{ name, typ, next, optional, arrayFamily, callbackSignature, mayBeCallable int }
type irToken struct{ text, line, column, file int }
type irNode struct{ kind, token, name, typ, left, right, third, fourth, children, next, symbol, constant, receiverTypeHint, arrayParameterHint int }
type irSymbol struct{ name, typ, function int }
type irControl struct {
	id   int
	loop bool
}
type irLabel struct {
	id        int
	statement *ast.Node
}
type irBuilder struct {
	dotnetTypes            map[int]dotnetBindingType
	dotnetArrays           []dotnetArrayType
	dotnetInstances        map[*checker.Type]int
	dotnetTypeArguments    map[int][]int
	dotnetArrayIDs         map[dotnetArrayType]int
	dotnetExports          map[*ast.Node]string
	dotnetOwners           map[int]int
	dotnetTupleNames       map[int][]string
	dotnetAttributes       map[int][]string
	dotnetGenerics         map[int][]int
	dotnetBounds           map[int][][]int
	dotnetFactories        map[*ast.Node]string
	dotnetGlobalAttributes map[string][]string
	dotnetAnnotations      map[*ast.Node]*dotnetAnnotations
	dotnetReturnAttributes map[int][]string
	dotnetPropertyTags     map[int][]string
	dotnetAttributeTypes   []*ast.Node
	dotnetImports          map[*ast.Node]int
	dotnetBindings         map[*ast.Symbol]bool
	dotnetExtensions       map[*ast.Node][]int
	dotnetProviders        map[int]string
	dotnetClasses          map[*ast.Node]int
	dotnetEnums            []dotnetEnum
	dotnetContracts        []dotnetContract
	dotnetConstructor      *ast.Node
	dotnetBodyClass        *ast.Node
	dotnetSuperCall        *ast.Node
	dotnetAssignments      []int
	dotnetAsync            map[*ast.Node]taskExport
	dotnetCalls            []dotnetCall
	dotnetCallerInfo       bool
	dotnetArgumentTypes    []int
	jsxCalls               map[*ast.Node]*ast.CallExpression
	calleeSummaries        *calleeSummaries
	mutableNumberMethods   bool
	mutableArrayMethods    bool
	mutableObjectMethods   bool
	mutableConsoleLog      bool
	mutablePerformanceNow  bool

	moduleObjectInitializers map[*ast.Node][]moduleObjectInitializer
	moduleObjectReads        map[*ast.Node]int
	omittedClassMembers      map[*ast.Node]bool

	nativeShapeViews      map[*checker.Type]bool
	sourceTexts           map[int]int
	legacyDecorators      bool
	assignClassFields     bool
	nativeClassFields     bool
	jsonModules           map[*ast.SourceFile]int
	jsonExports           map[*ast.SourceFile]*ast.Symbol
	classDecorations      map[*ast.Node]*classDecoration
	moduleAsync           map[*ast.SourceFile]bool
	moduleLoader          bool
	moduleDependencies    map[*ast.SourceFile][]*ast.SourceFile
	moduleAliases         map[*ast.SourceFile]map[string]*ast.SourceFile
	moduleRecords         map[*ast.SourceFile]int
	moduleRegistry        int
	typedErrorType        int
	usingFor              *ast.Node
	managedUsing          *ast.Node
	matchedCatchType      *ast.Node
	usingAsync            map[int]bool
	usingStack            int
	dynamicNumericReturns map[*ast.Node]bool
	awaitReturnOwner      *ast.Node
	generatorOwner        *ast.Node
	c                     *checker.Checker
	file                  *ast.SourceFile
	texts                 []string
	textIDs               map[string]int
	types                 []irType
	typeIDs               map[*checker.Type]int
	callbackSignatures    map[string]int
	primitives            map[int]int
	contextualShapes      map[string]int
	fields                []irField
	tokens                []irToken
	nodes                 []irNode
	symbols               []irSymbol
	symbolIDs             map[*ast.Symbol]int
	forInKeyTypes         map[int]int
	functions, statements int
	controls              []irControl
	controlIDs            map[*ast.Node]int
	labels                map[string]irLabel
	deletedNames          map[string]bool
	deleteAnyName         bool
	dynamicWriteLiterals  map[*ast.Node]bool
	reflectionSources     map[*ast.Node][]*ast.Node
	reflectionIterations  map[*ast.Node][]*ast.Node
	reflectionMapValues   []*ast.Node
	reflectionMapEntries  []*ast.Node
	enumValues            map[*ast.Node]evaluator.Result
	enumDeclared          map[*ast.Symbol]bool
	namespaceExports      map[*ast.Symbol]*ast.Node
	importAliases         map[*ast.Node]bool
	namespaceOwners       map[*ast.Symbol]int
	flatNamespaces        map[*ast.Node]bool
	flatNamespaceReads    map[*ast.Node]int
	moduleNamespaces      map[*ast.Node]int
	directNamespaceCalls  map[*ast.Node]bool
	moduleNamespaceOrder  []*ast.Symbol
	moduleAssignments     map[*ast.SourceFile]int
	typeOnlyAssignments   map[*ast.Node]bool
	thisSymbol            int
	thisScope             bool
	newTargetUsed         bool
	argumentsUsed         bool
	superSymbol           int
	superStatic           bool
	classIDs              map[*ast.Symbol]int
	classFieldKeys        map[*ast.Node]int
	classAutoSlots        map[*ast.Node]int
	privateMembers        map[*ast.Symbol]int
	classKeySuper         int
	classKeyStatic        bool
}

func (b *irBuilder) beginControl(n *ast.Node, id int, loop bool) {
	b.controlIDs[n] = id
	b.controls = append(b.controls, irControl{id, loop})
}
func (b *irBuilder) endControl() { b.controls = b.controls[:len(b.controls)-1] }

func (b *irBuilder) text(s string) int {
	if id := b.textIDs[s]; id != 0 {
		return id
	}
	b.texts = append(b.texts, s)
	id := len(b.texts)
	b.textIDs[s] = id
	return id
}
func numericOperand(t *checker.Type) bool {
	if t.Flags()&checker.TypeFlagsIntersection != 0 {
		for _, part := range t.Types() {
			if part.Flags()&checker.TypeFlagsBigIntLike != 0 {
				return true
			}
		}
	}
	return numericType(t) || t.Flags()&(checker.TypeFlagsBigIntLike|checker.TypeFlagsAny) != 0
}

func numericType(t *checker.Type) bool {
	if t.Flags()&checker.TypeFlagsIntersection != 0 {
		for _, part := range t.Types() {
			if part.Flags()&checker.TypeFlagsNumberLike != 0 {
				return true
			}
		}
	}
	return t.Flags()&checker.TypeFlagsNumberLike != 0
}

func (b *irBuilder) typ(t *checker.Type) int {
	if t != nil && t.Symbol() != nil && t.Symbol().Name == "globalThis" && len(t.Symbol().Declarations) == 0 {
		return b.typ(b.c.GetAnyType())
	}

	if t == nil {
		t = b.c.GetAnyType()
	}
	if t.Flags()&checker.TypeFlagsIntersection != 0 && numericType(t) {
		t = b.c.GetNumberType()
	}
	if b.typedErrorReference(t) {
		id := b.typedErrorTypeID()
		b.typeIDs[t] = id
		return id
	}
	recordUnionView := b.recordUnionView(t)
	if t.Flags()&(checker.TypeFlagsESSymbolLike|checker.TypeFlagsBigIntLike) != 0 {
		t = b.c.GetAnyType()
	}
	// Enum literals retain their nominal identity in the checker, but their
	// representation is still a number or string. Mixed enum variables stay boxed.
	if t.Flags()&checker.TypeFlagsEnumLike != 0 {
		parts := []*checker.Type{t}
		if t.Flags()&checker.TypeFlagsUnion != 0 {
			parts = t.Types()
		}
		number, text := true, true
		for _, part := range parts {
			number = number && part.Flags()&checker.TypeFlagsNumberLike != 0
			text = text && part.Flags()&checker.TypeFlagsStringLike != 0
		}
		if number {
			t = b.c.GetNumberType()
		} else if text {
			t = b.c.GetStringType()
		}
	}
	if symbol := t.Symbol(); symbol != nil && strings.HasSuffix(symbol.Name, "DecoratorContext") {
		for _, declaration := range symbol.Declarations {
			if file := ast.GetSourceFileOfNode(declaration); file != nil && strings.HasPrefix(file.FileName(), "bundled:///libs/") {
				if access := b.c.GetTypeOfPropertyOfType(t, "access"); access != nil {
					b.typeIDs[access] = b.typ(b.c.GetAnyType())
				}
				break
			}
		}
	}
	regexpType := nativeRegExpType(t)
	if !regexpType && (b.nativeShapeViews[t] || b.nativeMappedStorageType(t, map[*checker.Type]bool{}) || b.arrayLikeType(t) || b.thenableType(t) || b.collectionInterfaceType(t)) {
		recordUnionView = false
		t = b.c.GetAnyType()
	}
	if nativeObjectType(t) && !regexpType {
		recordUnionView = false
		t = b.c.GetAnyType()
	}
	if len(b.c.GetConstructSignatures(t)) != 0 {
		recordUnionView = false
		t = b.c.GetAnyType()
	}
	t = b.c.GetBaseTypeOfLiteralType(t)
	if id := b.typeIDs[t]; id != 0 {
		return id
	}
	flags := t.Flags()
	// Preserve this closed scalar union separately from any. Its storage is
	// selected by the backend only after checking writes and escapes.
	stringOrNull := false
	stringOrUndefined := false
	if flags&checker.TypeFlagsUnion != 0 {
		seenString, seenNull, seenUndefined, onlyStringOrNull, onlyStringOrUndefined := false, false, false, true, true
		for _, part := range t.Types() {
			partFlags := part.Flags()
			switch {
			case partFlags&checker.TypeFlagsStringLike != 0:
				seenString = true
			case partFlags&checker.TypeFlagsNull != 0:
				seenNull = true
				onlyStringOrUndefined = false
			case partFlags&checker.TypeFlagsUndefined != 0:
				seenUndefined = true
				onlyStringOrNull = false
			default:
				onlyStringOrNull = false
				onlyStringOrUndefined = false
			}
		}
		stringOrNull = seenString && seenNull && onlyStringOrNull
		stringOrUndefined = seenString && seenUndefined && onlyStringOrUndefined
	}
	kind := 4
	switch {
	case recordUnionView:
		kind = 9
	case regexpType:
		// Keep the built-in identity without exporting lib.d.ts members as a CLR shape.
		kind = 8
	case flags&checker.TypeFlagsNumberLike != 0:
		kind = 0
	case flags&checker.TypeFlagsStringLike != 0:
		kind = 1
	case flags&checker.TypeFlagsBooleanLike != 0:
		kind = 2
	case flags&checker.TypeFlagsNull != 0:
		kind = 11
	case flags&checker.TypeFlagsVoid != 0:
		// A void annotation does not erase a JavaScript return value.
		kind = 4
	case flags&checker.TypeFlagsUnknown != 0:
		kind = 5
	case flags&checker.TypeFlagsObject != 0:
		kind = 6
	}
	if len(b.c.GetSignaturesOfType(t, checker.SignatureKindCall)) != 0 {
		kind = 4
	}
	if b.c.IsArrayType(t) || checker.IsTupleType(t) {
		kind = 7
	}
	// Scalar unions containing only undefined use the same nullable ABI as scalars.
	// A union also containing JS null deliberately remains object-backed.
	if flags&checker.TypeFlagsUnion != 0 && kind == 4 {
		number, boolean, undefined := true, true, false
		for _, part := range t.Types() {
			f := part.Flags()
			if f&checker.TypeFlagsUndefined != 0 {
				undefined = true
				continue
			}
			number = number && numericType(part)
			boolean = boolean && f&checker.TypeFlagsBooleanLike != 0
		}
		if undefined && number {
			kind = 0
		} else if undefined && boolean {
			kind = 2
		}
	}
	numberIndexType, numberIndexFlags := b.numericIndexValueType(t)
	if kind != 6 && kind != 7 && !stringOrNull && !stringOrUndefined && numberIndexType == nil {
		if id := b.primitives[kind]; id != 0 {
			b.typeIDs[t] = id
			return id
		}
	}
	typeFlags := 0
	if stringOrNull && kind == 4 {
		typeFlags = irNullableStringFlag
	} else if stringOrUndefined && kind == 4 {
		typeFlags = irOptionalStringFlag
	}
	b.types = append(b.types, irType{kind: kind, flags: typeFlags})
	id := len(b.types)
	b.typeIDs[t] = id
	if kind == 7 {
		element := b.typ(b.c.GetElementTypeOfArrayType(t))
		b.types[id-1].element = element
		return id
	}
	if kind != 6 && kind != 9 && !stringOrNull && !stringOrUndefined && numberIndexType == nil {
		b.primitives[kind] = id
		return id
	}
	index := b.c.GetIndexInfoOfType(t, b.c.GetStringType())
	if index == nil {
		index = b.c.GetIndexInfoOfType(t, b.c.GetNumberType())
	}
	if index != nil {
		b.types[id-1].element = b.typ(index.ValueType())
	} else {
		infos := b.c.GetIndexInfosOfType(t)
		if len(infos) == 1 {
			b.types[id-1].element = b.typ(infos[0].ValueType())
		} else if len(infos) > 1 {
			b.types[id-1].element = b.typ(b.c.GetAnyType())
		}
	}
	if numberIndexType != nil {
		b.types[id-1].numberElement = b.typ(numberIndexType)
		b.types[id-1].numberElementArrayFamily = ownedArrayParameterHint(numberIndexType)
		b.types[id-1].numberIndexFlags = numberIndexFlags
	}
	if symbol := t.Symbol(); symbol != nil && symbol.Flags&ast.SymbolFlagsClass != 0 {
		if b.classIDs == nil {
			b.classIDs = map[*ast.Symbol]int{}
		}
		classID := b.classIDs[symbol]
		if classID == 0 {
			classID = len(b.classIDs) + 1
			b.classIDs[symbol] = classID
		}
		b.types[id-1].name = b.text("class:" + strconv.Itoa(classID))
		// CLR fields are bound through the nominal contract. Expanding their
		// structural shape here can recurse forever for C<T> containing C<C<T>>.
		for _, decl := range symbol.Declarations {
			if b.dotnetClasses[decl] != 0 {
				return id
			}
		}
	}
	last := 0
	for _, property := range b.c.GetPropertiesOfType(t) {
		// Symbol keys cannot be represented by the string-keyed runtime yet.
		if checker.IsKnownSymbol(property) {
			continue
		}
		name := b.text(ast.SymbolName(property))
		checkedType := b.c.GetTypeOfSymbol(property)
		typ := b.typ(checkedType)
		// Non-finite numeric reverse keys can overwrite these named members.
		// Keep their storage boxed even when the checker calls them numbers.
		if symbol := t.Symbol(); symbol != nil && symbol.Flags&ast.SymbolFlagsEnum != 0 {
			switch ast.SymbolName(property) {
			case "Infinity", "-Infinity", "NaN", "__proto__":
				typ = b.typ(b.c.GetAnyType())
			}
		}
		optional, arrayFamily := 0, 0
		if property.Flags&ast.SymbolFlagsOptional != 0 {
			optional = 1
			arrayFamily = ownedArrayParameterHint(checkedType)
		}
		callbackSignature := b.callbackSignature(checkedType)
		mayBeCallable := boolInt(b.typeMayBeCallable(checkedType, map[*checker.Type]bool{}))
		b.fields = append(b.fields, irField{name: name, typ: typ, optional: optional, arrayFamily: arrayFamily,
			callbackSignature: callbackSignature, mayBeCallable: mayBeCallable})
		fid := len(b.fields)
		if last == 0 {
			b.types[id-1].fields = fid
		} else {
			b.fields[last-1].next = fid
		}
		last = fid
	}
	return id
}

// numericIndexValueType keeps a homogeneous numeric index signature visible
// through nullish unions. Other unions stay on their existing general path.
func (b *irBuilder) numericIndexValueType(t *checker.Type) (*checker.Type, int) {
	if t == nil {
		return nil, 0
	}
	if t.Flags()&checker.TypeFlagsUnion == 0 {
		if t.Flags()&(checker.TypeFlagsObject|checker.TypeFlagsIntersection) == 0 {
			return nil, 0
		}
		if ownedArrayParameterHint(t) != 0 {
			return nil, 0
		}
		for _, index := range b.c.GetIndexInfosOfType(t) {
			if index.KeyType().Flags()&checker.TypeFlagsNumberLike != 0 {
				return index.ValueType(), 0
			}
		}
		return nil, 0
	}
	var element *checker.Type
	flags := 0
	for _, part := range t.Types() {
		partFlags := part.Flags()
		if partFlags&checker.TypeFlagsUndefined != 0 {
			flags |= irNumberIndexMayBeUndefined
			continue
		}
		if partFlags&checker.TypeFlagsNull != 0 {
			flags |= irNumberIndexMayBeNull
			continue
		}
		if partFlags&(checker.TypeFlagsObject|checker.TypeFlagsIntersection) == 0 {
			return nil, 0
		}
		if ownedArrayParameterHint(part) != 0 {
			return nil, 0
		}
		var indexed *checker.Type
		for _, index := range b.c.GetIndexInfosOfType(part) {
			if index.KeyType().Flags()&checker.TypeFlagsNumberLike != 0 {
				indexed = index.ValueType()
				break
			}
		}
		if indexed == nil || element != nil && element != indexed {
			return nil, 0
		}
		element = indexed
	}
	return element, flags
}

func (b *irBuilder) typedErrorReference(t *checker.Type) bool {
	if t == nil {
		return false
	}
	if t.Flags()&checker.TypeFlagsUnion != 0 {
		parts := t.Types()
		if len(parts) != 2 {
			return false
		}
		var errorType *checker.Type
		nullCount := 0
		for _, part := range parts {
			if part.Flags()&checker.TypeFlagsNull != 0 {
				nullCount++
			} else if errorType == nil {
				errorType = part
			} else {
				return false
			}
		}
		return nullCount == 1 && b.nativeErrorType(errorType)
	}
	return b.nativeErrorType(t)
}

func (b *irBuilder) nativeErrorType(t *checker.Type) bool {
	if t == nil || t.Symbol() == nil || !errorKind(t.Symbol().Name) {
		return false
	}
	for _, declaration := range t.Symbol().Declarations {
		if file := ast.GetSourceFileOfNode(declaration); file != nil && strings.HasPrefix(file.FileName(), "bundled:///libs/") {
			return true
		}
	}
	return false
}

func (b *irBuilder) typedErrorTypeID() int {
	if b.typedErrorType == 0 {
		b.types = append(b.types, irType{kind: 4, flags: irTypedErrorFlag})
		b.typedErrorType = len(b.types)
	}
	return b.typedErrorType
}

// callbackErrorReference normalizes an explicit interface that extends the
// bundled Error type only for callback ABI metadata. Ordinary FlateError
// values keep their structural type and fields in the IR.
func (b *irBuilder) callbackErrorReference(t *checker.Type) bool {
	if b.typedErrorReference(t) {
		return true
	}
	if t == nil || t.Flags()&checker.TypeFlagsUnion == 0 {
		return b.nativeErrorInterfaceSubtype(t, map[*checker.Type]bool{})
	}
	parts := t.Types()
	if len(parts) != 2 {
		return false
	}
	var errorType *checker.Type
	nullCount := 0
	for _, part := range parts {
		if part.Flags()&checker.TypeFlagsNull != 0 {
			nullCount++
		} else if errorType == nil {
			errorType = part
		} else {
			return false
		}
	}
	return nullCount == 1 && b.nativeErrorInterfaceSubtype(errorType, map[*checker.Type]bool{})
}

func (b *irBuilder) nativeErrorInterfaceSubtype(t *checker.Type, seen map[*checker.Type]bool) bool {
	if t == nil || seen[t] {
		return false
	}
	seen[t] = true
	if b.nativeErrorType(t) {
		return true
	}
	symbol := t.Symbol()
	if symbol == nil || symbol.Flags&ast.SymbolFlagsInterface == 0 {
		return false
	}
	for _, base := range b.c.GetBaseTypes(t) {
		if b.nativeErrorInterfaceSubtype(base, seen) {
			return true
		}
	}
	return false
}

func (b *irBuilder) typeMayBeCallable(t *checker.Type, seen map[*checker.Type]bool) bool {
	if t == nil || seen[t] {
		return false
	}
	seen[t] = true
	if t.Flags()&(checker.TypeFlagsAny|checker.TypeFlagsUnknown|checker.TypeFlagsTypeParameter) != 0 ||
		len(b.c.GetSignaturesOfType(t, checker.SignatureKindCall)) != 0 {
		return true
	}
	if t.Flags()&(checker.TypeFlagsUnion|checker.TypeFlagsIntersection) != 0 {
		for _, part := range t.Types() {
			if b.typeMayBeCallable(part, seen) {
				return true
			}
		}
	}
	return false
}

// callbackSignature exports the small, fixed-arity delegate signatures that
// the typed backend can represent. Unsupported TypeScript call signatures
// remain erased to Any and use the existing compatibility path.
func (b *irBuilder) callbackSignature(t *checker.Type) int {
	if t == nil {
		return 0
	}
	if t.Flags()&checker.TypeFlagsUnion != 0 {
		var callable *checker.Type
		nullish := 0
		for _, part := range t.Types() {
			if part.Flags()&checker.TypeFlagsUndefined != 0 {
				nullish |= 1
				continue
			}
			if part.Flags()&checker.TypeFlagsNull != 0 {
				nullish |= 2
				continue
			}
			if callable != nil {
				return 0
			}
			callable = part
		}
		// A nullable delegate represents either null or undefined when that is
		// the only absent state. It cannot represent both distinctly.
		if nullish == 3 {
			return 0
		}
		t = callable
	}
	if t == nil || len(b.c.GetConstructSignatures(t)) != 0 {
		return 0
	}
	signatures := b.c.GetSignaturesOfType(t, checker.SignatureKindCall)
	if len(signatures) != 1 {
		return 0
	}
	signature := signatures[0]
	if len(signature.TypeParameters()) != 0 || signature.ThisParameter() != nil || signature.HasRestParameter() {
		return 0
	}
	parameters := signature.Parameters()
	if len(parameters) > 16 {
		return 0
	}
	types := make([]int, len(parameters))
	arrayFamilies := make([]int, len(parameters))
	for index, parameter := range parameters {
		if parameter.Flags&ast.SymbolFlagsOptional != 0 {
			return 0
		}
		if declaration := parameter.ValueDeclaration; declaration != nil && declaration.Kind == ast.KindParameter && declaration.Initializer() != nil {
			return 0
		}
		parameterType := b.c.GetTypeOfSymbol(parameter)
		typeID := 0
		if b.callbackErrorReference(parameterType) {
			typeID = b.typedErrorTypeID()
		} else {
			typeID = b.typ(parameterType)
		}
		arrayFamily := ownedArrayParameterHint(parameterType)
		if arrayFamily != 0 && arrayFamily != 1 {
			return 0
		}
		typedError := typeID != 0 && b.types[typeID-1].kind == 4 && b.types[typeID-1].flags&irTypedErrorFlag != 0
		anyValue := parameterType.Flags()&checker.TypeFlagsAny != 0
		if typeID == 0 || b.types[typeID-1].kind > 2 && !anyValue && !typedError && arrayFamily == 0 {
			return 0
		}
		types[index] = typeID
		arrayFamilies[index] = arrayFamily
	}
	result := b.c.GetReturnTypeOfSignature(signature)
	voidResult := result.Flags()&checker.TypeFlagsVoid != 0
	resultType := b.typ(result)
	if !voidResult && (resultType == 0 ||
		b.types[resultType-1].kind > 2 && b.types[resultType-1].kind != irRegExpTypeKind) {
		return 0
	}
	keyParts := make([]string, 0, len(types)+2)
	keyParts = append(keyParts, strconv.Itoa(boolInt(voidResult)))
	for _, typeID := range types {
		keyParts = append(keyParts, strconv.Itoa(typeID))
	}
	for _, family := range arrayFamilies {
		keyParts = append(keyParts, strconv.Itoa(family))
	}
	keyParts = append(keyParts, strconv.Itoa(resultType))
	key := strings.Join(keyParts, ":")
	if id := b.callbackSignatures[key]; id != 0 {
		return id
	}
	b.types = append(b.types, irType{kind: 10, element: resultType, flags: boolInt(voidResult)})
	id := len(b.types)
	last := 0
	for index, parameter := range parameters {
		b.fields = append(b.fields, irField{name: b.text(ast.SymbolName(parameter)), typ: types[index], arrayFamily: arrayFamilies[index]})
		field := len(b.fields)
		if last == 0 {
			b.types[id-1].fields = field
		} else {
			b.fields[last-1].next = field
		}
		last = field
	}
	if b.callbackSignatures == nil {
		b.callbackSignatures = map[string]int{}
	}
	b.callbackSignatures[key] = id
	return id
}

func boolInt(value bool) int {
	if value {
		return 1
	}
	return 0
}
func (b *irBuilder) symbol(n *ast.Node) int {
	s := b.c.GetSymbolAtLocation(n)
	// A parameter property has a class property symbol and a constructor-local
	// parameter symbol. Its declaration and bare reads must use the local binding.
	if s != nil && s.ValueDeclaration != nil && ast.IsParameterPropertyDeclaration(s.ValueDeclaration, s.ValueDeclaration.Parent) {
		if local := s.ValueDeclaration.Parent.Locals()[s.Name]; local != nil {
			s = local
		}
	}
	if n.Parent != nil && n.Parent.Kind == ast.KindShorthandPropertyAssignment {
		s = b.c.GetShorthandAssignmentValueSymbol(n.Parent)
	}
	return b.symbolFor(s, n.Text())
}

func (b *irBuilder) symbolFor(s *ast.Symbol, name string) int {
	if s == nil {
		return 0
	}
	if id := b.symbolIDs[s]; id != 0 {
		if id < 0 {
			panic("cyclic runtime value alias")
		}
		return id
	}
	if s.Flags&ast.SymbolFlagsAlias != 0 && !defaultSnapshot(s) {
		b.symbolIDs[s] = -1
		id := b.symbolFor(b.c.GetImmediateAliasedSymbol(s), name)
		b.symbolIDs[s] = id
		return id
	}
	b.symbols = append(b.symbols, irSymbol{name: b.text(name), typ: b.typ(b.c.GetTypeOfSymbol(s))})
	id := len(b.symbols)
	b.symbolIDs[s] = id
	return id
}

func (b *irBuilder) token(n *ast.Node, text string) int {
	pos := n.Pos()
	file := ast.GetSourceFileOfNode(n)
	if file == nil {
		file = b.file
	}
	source := file.Text()
	if pos < 0 {
		pos = 0
	}
	if pos > len(source) {
		pos = len(source)
	}
	pos += len(source[pos:]) - len(strings.TrimLeftFunc(source[pos:], unicode.IsSpace))
	prefix := source[:pos]
	line := strings.Count(prefix, "\n") + 1
	column := 1
	for _, character := range source[strings.LastIndex(prefix, "\n")+1 : pos] {
		column++
		if character > 0xffff {
			column++
		}
	}
	b.tokens = append(b.tokens, irToken{b.text(text), line, column, b.text(file.FileName())})
	return len(b.tokens)
}
func (b *irBuilder) node(kind int, n *ast.Node, text string) int {
	b.nodes = append(b.nodes, irNode{kind: kind, token: b.token(n, text)})
	id := len(b.nodes)
	if kind == 19 && ast.IsFunctionLike(n) || kind == 55 && (n.Kind == ast.KindClassDeclaration || n.Kind == ast.KindClassExpression) {
		if file := ast.GetSourceFileOfNode(n); file != nil && n.Pos() >= 0 && n.End() <= len(file.Text()) {
			if b.sourceTexts == nil {
				b.sourceTexts = map[int]int{}
			}
			source := scanner.GetSourceTextOfNodeFromSourceFile(file, n, false)
			flags := ast.GetCombinedModifierFlags(n)
			if flags&ast.ModifierFlagsExport != 0 && strings.HasPrefix(source, "export") {
				source = source[scanner.SkipTrivia(source, len("export")):]
			}
			if flags&ast.ModifierFlagsDefault != 0 && strings.HasPrefix(source, "default") {
				source = source[scanner.SkipTrivia(source, len("default")):]
			}
			b.sourceTexts[id] = b.text(source)
		}
	}
	return id
}
func (b *irBuilder) unsupported(n *ast.Node) {
	id := b.token(n, n.Kind.String())
	location := b.tokens[id-1]
	panic(fmt.Sprintf("%s(%d,%d): unsupported lowering for %s", b.file.FileName(), location.line, location.column, n.Kind.String()))
}
func (b *irBuilder) list(nodes []*ast.Node) int {
	return b.lowerList(nodes, b.lower)
}

func (b *irBuilder) lowerList(nodes []*ast.Node, lower func(*ast.Node) int) int {
	first, last := 0, 0
	for _, n := range nodes {
		id := lower(n)
		if id == 0 {
			continue
		}
		if first == 0 {
			first = id
		} else {
			b.nodes[last-1].next = id
		}
		last = id
	}
	return first
}

var operators = map[ast.Kind]string{
	ast.KindInstanceOfKeyword: "instanceof",
	ast.KindEqualsEqualsToken: "==", ast.KindExclamationEqualsToken: "!=",
	ast.KindAsteriskAsteriskToken: "**", ast.KindAsteriskAsteriskEqualsToken: "**=",
	ast.KindPlusToken: "+", ast.KindMinusToken: "-", ast.KindAsteriskToken: "*", ast.KindSlashToken: "/", ast.KindPercentToken: "%",
	ast.KindEqualsToken: "=", ast.KindPlusEqualsToken: "+=", ast.KindMinusEqualsToken: "-=", ast.KindAsteriskEqualsToken: "*=", ast.KindSlashEqualsToken: "/=", ast.KindPercentEqualsToken: "%=",
	ast.KindAmpersandAmpersandEqualsToken: "&&=", ast.KindBarBarEqualsToken: "||=", ast.KindQuestionQuestionEqualsToken: "??=",
	ast.KindEqualsEqualsEqualsToken: "===", ast.KindExclamationEqualsEqualsToken: "!==", ast.KindLessThanToken: "<", ast.KindGreaterThanToken: ">",
	ast.KindLessThanEqualsToken: "<=", ast.KindGreaterThanEqualsToken: ">=", ast.KindAmpersandAmpersandToken: "&&", ast.KindBarBarToken: "||",
	ast.KindExclamationToken: "!", ast.KindPlusPlusToken: "++", ast.KindMinusMinusToken: "--",
	ast.KindAmpersandToken: "&", ast.KindBarToken: "|", ast.KindCaretToken: "^", ast.KindTildeToken: "~",
	ast.KindLessThanLessThanToken: "<<", ast.KindGreaterThanGreaterThanToken: ">>", ast.KindGreaterThanGreaterThanGreaterThanToken: ">>>",
	ast.KindAmpersandEqualsToken: "&=", ast.KindBarEqualsToken: "|=", ast.KindCaretEqualsToken: "^=",
	ast.KindLessThanLessThanEqualsToken: "<<=", ast.KindGreaterThanGreaterThanEqualsToken: ">>=", ast.KindGreaterThanGreaterThanGreaterThanEqualsToken: ">>>=",
}

func (b *irBuilder) constForInKey(initializer *ast.Node, id int) int {
	if id == 0 || initializer.Kind != ast.KindVariableDeclarationList ||
		ast.GetCombinedNodeFlags(initializer)&ast.NodeFlagsConst == 0 {
		return 0
	}
	declarations := initializer.AsVariableDeclarationList().Declarations.Nodes
	if len(declarations) != 1 || declarations[0].Name().Kind != ast.KindIdentifier || declarations[0].Initializer() != nil {
		return 0
	}
	key := &b.nodes[id-1]
	if key.kind != 13 || key.symbol == 0 || (key.typ != 0 && b.types[key.typ-1].kind == 1) {
		return 0
	}
	// An instantiated generic key may have no scalar checker representation.
	// The key produced by for-in is still a string.
	key.typ = b.typ(b.c.GetStringType())
	b.symbols[key.symbol-1].typ = key.typ
	if b.forInKeyTypes == nil {
		b.forInKeyTypes = make(map[int]int)
	}
	b.forInKeyTypes[key.symbol] = key.typ
	return key.symbol
}

func (b *irBuilder) lower(n *ast.Node) int {
	if n == nil {
		return 0
	}
	if n.Kind == ast.KindForStatement && b.usingFor != n {
		initializer := n.AsForStatement().Initializer
		if initializer != nil && initializer.Kind == ast.KindVariableDeclarationList && needsUsingStack(initializer) {
			return b.lowerUsingFor(n)
		}
	}
	if chainNode(n) {
		if n.Kind == ast.KindPropertyAccessExpression || n.Kind == ast.KindElementAccessExpression {
			symbol := b.c.GetSymbolAtLocation(n.Expression())
			if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
				symbol = b.c.GetAliasedSymbol(symbol)
			}
			if symbol != nil && symbol.Flags&ast.SymbolFlagsConstEnum != 0 {
				if value := b.c.GetConstantValue(n); value != nil {
					if id := b.enumLiteral(n, value); id != 0 {
						return id
					}
				}
			}
		}
		return b.optionalChain(n)
	}
	if n.Kind == ast.KindPropertyAccessExpression || n.Kind == ast.KindElementAccessExpression {
		if value := b.c.GetConstantValue(n); value != nil {
			if id := b.enumLiteral(n, value); id != 0 {
				return id
			}
		}
	}
	var row irNode
	id := 0
	switch n.Kind {
	case ast.KindJsxElement, ast.KindJsxSelfClosingElement, ast.KindJsxFragment:
		return b.lowerJSX(n)
	case ast.KindInterfaceDeclaration, ast.KindTypeAliasDeclaration, ast.KindImportDeclaration, ast.KindExportDeclaration:
		return 0
	case ast.KindModuleDeclaration:
		if b.flatNamespaces[n] {
			block := b.node(12, n, "literal namespace")
			children := b.list(enumNamespaceBody(n))
			b.nodes[block-1].children = children
			return block
		}
		return b.enumNamespace(n)
	case ast.KindImportEqualsDeclaration:
		return b.importEquals(n)
	case ast.KindEnumDeclaration:
		return b.enumDeclaration(n)
	case ast.KindExportAssignment:
		name := "default"
		symbol := n.Symbol()
		if n.AsExportAssignment().IsExportEquals {
			name = "export="
			symbol = b.file.AsNode().Symbol().Exports[ast.InternalSymbolNameExportEquals]
		}
		id = b.node(13, n, name)
		row = b.nodes[id-1]
		row.name = b.text(name)
		row.symbol = b.symbolFor(symbol, name)
		row.typ = b.symbols[row.symbol-1].typ
		row.constant = 1
		row.left = b.lower(n.Expression())
	case ast.KindClassDeclaration, ast.KindClassExpression:
		if b.dotnetClasses[n] >= dotnetLocal {
			contract := b.dotnetContract(b.dotnetClasses[n])
			if contract.initializer != 0 {
				call := b.dotnetCallNode(n, "(", dotnetCall{method: contract.initializer})
				b.nodes[call-1].typ = b.typ(b.c.GetVoidType())
				return b.expressionStatement(n, call)
			}
			return 0
		}
		return b.classValue(n)
	case ast.KindArrowFunction, ast.KindFunctionExpression:
		return b.functionValue(n)
	case ast.KindMetaProperty:
		if n.AsMetaProperty().KeywordToken == ast.KindImportKeyword {
			return b.importMeta(n)
		}
		if n.AsMetaProperty().KeywordToken != ast.KindNewKeyword || n.Name().Text() != "target" || !b.thisScope {
			b.unsupported(n)
		}
		b.newTargetUsed = true
		id = b.node(58, n, "new.target")
		row = b.nodes[id-1]
		row.left = b.rawThis(n)
		row.constant = 1
		row.typ = b.typ(b.c.GetAnyType())
	case ast.KindThisKeyword:
		if b.dotnetTypes[b.thisSymbol].kind >= dotnetLocal {
			id := b.classReference(n, b.thisSymbol)
			b.nodes[id-1].typ = b.symbols[b.thisSymbol-1].typ
			return id
		}
		if !b.thisScope {
			if b.file.ExternalModuleIndicator == nil {
				id = b.node(66, n, "globalThis")
				b.nodes[id-1].name = b.text("globalThis")
				b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
				break
			}
			id = b.node(20, n, "undefined")
			b.nodes[id-1].typ = b.typ(b.c.GetUndefinedType())
			break
		}
		id = b.node(58, n, "this")
		row = b.nodes[id-1]
		row.left = b.rawThis(n)
		row.typ = b.typ(b.c.GetAnyType())
	case ast.KindSuperKeyword:
		if b.dotnetBodyClass != nil && b.thisSymbol != 0 {
			id = b.classReference(n, b.thisSymbol)
			b.nodes[id-1].typ = b.symbols[b.thisSymbol-1].typ
			return id
		}
		if b.superSymbol == 0 {
			b.unsupported(n)
		}
		id = b.node(59, n, "super")
		row = b.nodes[id-1]
		if b.superSymbol == -1 {
			row.left = b.rawThis(n)
		} else {
			row.left = b.classReference(n, b.superSymbol)
		}
		row.right = b.rawThis(n)
		row.typ = b.typ(b.c.GetAnyType())
		if b.superStatic {
			row.constant = 1
		}
	case ast.KindEmptyStatement:
		id = b.node(12, n, ";")
	case ast.KindExpressionWithTypeArguments:
		return b.lower(n.Expression())
	case ast.KindParenthesizedExpression:
		return b.lower(n.Expression())
	case ast.KindBigIntLiteral:
		callee := b.node(66, n, "BigInt")
		b.nodes[callee-1].typ = b.typ(b.c.GetAnyType())
		literal := b.node(1, n, strings.ReplaceAll(strings.TrimSuffix(n.Text(), "n"), "_", ""))
		b.nodes[literal-1].typ = b.typ(b.c.GetStringType())
		id = b.node(6, n, "(")
		row = b.nodes[id-1]
		row.left = callee
		row.children = literal
		row.typ = b.typ(b.c.GetAnyType())
		// Literal values are immutable and do not call a user-visible constructor.
		row.constant = 1
	case ast.KindNumericLiteral:
		text := strings.ReplaceAll(n.Text(), "_", "")
		if len(text) > 2 && text[0] == '0' && strings.ContainsAny(text[1:2], "xXbBoO") {
			integer, ok := new(big.Int).SetString(text, 0)
			if !ok {
				b.unsupported(n)
			}
			value, _ := new(big.Float).SetInt(integer).Float64()
			text = strconv.FormatFloat(value, 'g', -1, 64)
		}
		id = b.node(0, n, text)
		b.nodes[id-1].typ = b.typ(b.c.GetNumberType())
	case ast.KindRegularExpressionLiteral:
		text := n.Text()
		split := strings.LastIndex(text, "/")
		callee := b.node(66, n, "RegExp")
		b.nodes[callee-1].typ = b.typ(b.c.GetAnyType())
		pattern := b.node(1, n, text[1:split])
		b.nodes[pattern-1].typ = b.typ(b.c.GetStringType())
		flags := b.node(1, n, text[split+1:])
		b.nodes[flags-1].typ = b.typ(b.c.GetStringType())
		b.nodes[pattern-1].next = flags
		id = b.node(54, n, "new")
		row = b.nodes[id-1]
		row.left = callee
		row.children = pattern
		row.typ = b.typ(b.c.GetAnyType())
		row.constant |= 32 // Source regex literal, distinct from new RegExp(...).
	case ast.KindStringLiteral, ast.KindNoSubstitutionTemplateLiteral:
		id = b.node(1, n, n.Text())
	case ast.KindTaggedTemplateExpression:
		return b.taggedTemplate(n)
	case ast.KindTemplateExpression:
		t := n.AsTemplateExpression()
		result := b.node(1, t.Head, t.Head.Text())
		b.nodes[result-1].typ = b.typ(b.c.GetStringType())
		for _, part := range t.TemplateSpans.Nodes {
			span := part.AsTemplateSpan()
			value := b.lower(span.Expression)
			// Primitive scalar additions already perform the right string conversion.
			// Objects need the string hint, rather than addition's default hint.
			if b.types[b.nodes[value-1].typ-1].kind >= 4 {
				helper := b.node(66, part, "__templateText")
				b.nodes[helper-1].typ = b.typ(b.c.GetAnyType())
				call := b.node(6, part, "(")
				b.nodes[call-1].left = helper
				b.nodes[call-1].children = value
				b.nodes[call-1].typ = b.typ(b.c.GetStringType())
				value = call
			}
			add := b.node(7, part, "+")
			b.nodes[add-1].typ = b.typ(b.c.GetStringType())
			b.nodes[add-1].left = result
			b.nodes[add-1].right = value
			result = add
			literal := b.node(1, span.Literal, span.Literal.Text())
			b.nodes[literal-1].typ = b.typ(b.c.GetStringType())
			add = b.node(7, part, "+")
			b.nodes[add-1].typ = b.typ(b.c.GetStringType())
			b.nodes[add-1].left = result
			b.nodes[add-1].right = literal
			result = add
		}
		return result
	case ast.KindTrueKeyword, ast.KindFalseKeyword:
		id = b.node(2, n, map[bool]string{true: "true", false: "false"}[n.Kind == ast.KindTrueKeyword])
		b.nodes[id-1].typ = b.typ(b.c.GetBooleanType())
	case ast.KindIdentifier:
		if symbol := b.c.GetSymbolAtLocation(n); n.Text() == "globalThis" && symbol != nil && len(symbol.Declarations) == 0 {
			id = b.node(66, n, "globalThis")
			b.nodes[id-1].name = b.text("globalThis")
			b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
			break
		}
		if b.c.GetSymbolAtLocation(n) == b.c.GetArgumentsSymbol() {
			b.argumentsUsed = true
			id = b.node(69, n, "arguments")
			row = b.nodes[id-1]
			row.left = b.rawThis(n)
			row.typ = b.typ(b.c.GetAnyType())
			break
		}
		if symbol := b.c.GetSymbolAtLocation(n); symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
			if b.dotnetBindings[symbol] {
				if target := b.c.GetAliasedSymbol(symbol); target != nil {
					for _, decl := range target.Declarations {
						if method := b.dotnetImports[decl]; method != 0 && decl.Kind == ast.KindVariableDeclaration {
							return b.emitDotnetCall(n, dotnetCall{method: method}, nil, nil)
						}
					}
				}
				panic("imported .NET methods must be called directly")
			}
			if reference := b.exportAssignmentReference(n, symbol); reference != 0 {
				return reference
			}
			if module := b.jsonNamespaceAlias(symbol); module != nil {
				return b.moduleNamespaceReference(n, module.AsNode().Symbol())
			}
			target := b.c.GetAliasedSymbol(symbol)
			if target.IsExternalModule() {
				return b.moduleNamespaceReference(n, target)
			}
		}
		// Enum and namespace bodies capture their object like TypeScript's IIFE
		// parameter. References inside nested closures must use that same object.
		if binding := b.namespaceOwners[b.c.GetSymbolAtLocation(n)]; binding != 0 {
			id = b.node(3, n, n.Text())
			b.nodes[id-1].symbol = binding
			b.nodes[id-1].typ = b.symbols[binding-1].typ
			return id
		}
		if owner := b.namespaceExports[b.c.GetSymbolAtLocation(n)]; owner != nil && !namespaceLocalFunction(n, owner, b.c.GetSymbolAtLocation(n)) {
			return b.namespaceReference(n, owner)
		}
		if (n.Text() == "ReadableStreamBYOBReader" || n.Text() == "ReadableStreamBYOBRequest" || n.Text() == "ReadableByteStreamController" || n.Text() == "ReadableStreamDefaultController" || n.Text() == "CountQueuingStrategy" || n.Text() == "ByteLengthQueuingStrategy" || n.Text() == "WritableStream" || n.Text() == "WritableStreamDefaultWriter" || n.Text() == "WritableStreamDefaultController" || n.Text() == "TransformStream" || n.Text() == "TransformStreamDefaultController" || n.Text() == "TextEncoderStream" || n.Text() == "TextDecoderStream" || n.Text() == "CompressionStream" || n.Text() == "DecompressionStream" || n.Text() == "ReadableStream" || n.Text() == "ReadableStreamDefaultReader" || n.Text() == "Function" || n.Text() == "BigInt" || n.Text() == "Symbol" || n.Text() == "Iterator" || n.Text() == "DisposableStack" || n.Text() == "AsyncDisposableStack" || binaryBuiltinName(n.Text()) || n.Text() == "setTimeout" || n.Text() == "clearTimeout" || n.Text() == "setInterval" || n.Text() == "clearInterval" || n.Text() == "structuredClone" || n.Text() == "fetch" || n.Text() == "crypto" || n.Text() == "Crypto" || n.Text() == "CryptoKey" || n.Text() == "SubtleCrypto" || n.Text() == "DOMException" || n.Text() == "Event" || n.Text() == "CustomEvent" || n.Text() == "EventTarget" || n.Text() == "AbortController" || n.Text() == "AbortSignal" || n.Text() == "File" || n.Text() == "Blob" || n.Text() == "URL" || n.Text() == "URLSearchParams" || n.Text() == "Headers" || n.Text() == "FormData" || n.Text() == "Response" || n.Text() == "Request" || n.Text() == "TextEncoder" || n.Text() == "TextDecoder" || n.Text() == "SharedArrayBuffer" || n.Text() == "ArrayBuffer" || n.Text() == "DataView" || n.Text() == "FinalizationRegistry" || n.Text() == "WeakRef" || n.Text() == "Date" || n.Text() == "RegExp" || n.Text() == "Intl" || n.Text() == "Proxy" || n.Text() == "Reflect" || n.Text() == "JSON" || n.Text() == "escape" || n.Text() == "unescape" || n.Text() == "atob" || n.Text() == "btoa" || n.Text() == "encodeURI" || n.Text() == "encodeURIComponent" || n.Text() == "decodeURI" || n.Text() == "decodeURIComponent" || n.Text() == "isNaN" || n.Text() == "isFinite" || n.Text() == "parseInt" || n.Text() == "parseFloat" || n.Text() == "WeakMap" || n.Text() == "WeakSet" || n.Text() == "Map" || n.Text() == "Set" || n.Text() == "Promise" || n.Text() == "queueMicrotask" || n.Text() == "Array" || n.Text() == "Atomics" || n.Text() == "Math" || n.Text() == "console" || n.Text() == "performance" || n.Text() == "Object" || n.Text() == "Number" || n.Text() == "String" || n.Text() == "Boolean") && b.isBuiltinIdentifier(n) {
			id = b.node(66, n, n.Text())
			b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
			return id
		}
		if errorKind(n.Text()) && b.isBuiltinIdentifier(n) {
			id = b.node(53, n, n.Text())
			b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
			return id
		}
		if symbol := b.c.GetSymbolAtLocation(n); symbol != nil && symbol.Flags&ast.SymbolFlagsEnumMember != 0 {
			if id := b.enumMemberReference(n, symbol); id != 0 {
				return id
			}
		}
		if (n.Text() == "NaN" || n.Text() == "Infinity") && b.isBuiltinIdentifier(n) {
			// These globals are numbers, not uninitialized program bindings.
			// The numeric ABI accepts C's NaN/Infinity spellings unchanged.
			if identifierWrite(n) {
				b.unsupported(n)
			}
			id = b.node(0, n, n.Text())
			break
		}
		if b.c.GetSymbolAtLocation(n) == b.c.GetUndefinedSymbol() {
			id = b.node(20, n, "undefined")
			break
		}
		if b.ambientGlobal(n) {
			return b.ambientGlobalReference(n)
		}
		id = b.node(3, n, n.Text())
		row = b.nodes[id-1]
		row.name = b.text(n.Text())
		row.symbol = b.symbol(n)
	case ast.KindNullKeyword:
		id = b.node(21, n, "null")
	case ast.KindConditionalExpression:
		expr := n.AsConditionalExpression()
		id = b.node(22, n, "?")
		row = b.nodes[id-1]
		row.left = b.lower(expr.Condition)
		row.right = b.lower(expr.WhenTrue)
		row.third = b.lower(expr.WhenFalse)
	case ast.KindDeleteExpression:
		operand := n.Expression()
		for operand.Kind == ast.KindParenthesizedExpression || operand.Kind == ast.KindAsExpression || operand.Kind == ast.KindTypeAssertionExpression || operand.Kind == ast.KindSatisfiesExpression || operand.Kind == ast.KindNonNullExpression {
			operand = operand.Expression()
		}
		if chainNode(operand) {
			id = b.optionalChain(operand)
			row = b.nodes[id-1]
			row.constant = 1
			row.typ = b.typ(b.c.GetBooleanType())
		} else {
			id = b.node(8, n, "delete")
			row = b.nodes[id-1]
			row.left = b.lower(operand)
			if (operand.Kind == ast.KindPropertyAccessExpression || operand.Kind == ast.KindElementAccessExpression) && operand.Expression().Kind == ast.KindSuperKeyword {
				row.constant = 1
			}
		}
	case ast.KindTypeOfExpression:
		id = b.node(23, n, "typeof")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
	case ast.KindVoidExpression:
		id = b.node(20, n, "void")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
	case ast.KindObjectLiteralExpression:
		id = b.node(4, n, "{")
		row = b.nodes[id-1]
		row.children = b.list(n.AsObjectLiteralExpression().Properties.Nodes)
		for _, property := range n.AsObjectLiteralExpression().Properties.Nodes {
			if objectMethodHasSuper(property) || property.Kind == ast.KindGetAccessor || property.Kind == ast.KindSetAccessor || property.Kind == ast.KindPropertyAssignment && property.Name().Kind != ast.KindComputedPropertyName && property.Name().Text() == "__proto__" && !ast.IsInJsonFile(property) {
				// Keep the checked type separate from the generic representation.
				// Conversions of this literal can still use the compiler's proof.
				row.right = b.objectTypeHint(n, b.typ(b.c.GetTypeAtLocation(n)))
				row.typ = b.typ(b.c.GetAnyType())
				break
			}
		}
	case ast.KindArrayLiteralExpression:
		id = b.node(32, n, "[")
		row = b.nodes[id-1]
		elements := n.AsArrayLiteralExpression().Elements.Nodes
		row.children = b.list(elements)
		if len(elements) == 0 && n.Parent != nil && n.Parent.Kind == ast.KindPropertyAssignment {
			context := b.c.GetContextualType(n, checker.ContextFlagsNone)
			if context != nil && b.c.IsArrayType(context) && b.c.GetElementTypeOfArrayType(context) == b.c.GetStringType() {
				row.typ = b.typ(context)
			}
		}
		if n.Parent != nil && n.Parent.Kind == ast.KindReturnStatement {
			if context := b.c.GetContextualType(n, checker.ContextFlagsNone); context != nil && b.isNumberStringArray(context) {
				row.arrayParameterHint = 6
			}
		}
	case ast.KindOmittedExpression:
		id = b.node(20, n, "hole")
		row = b.nodes[id-1]
		row.constant = 1
		row.typ = b.typ(b.c.GetUndefinedType())
	case ast.KindSpreadElement, ast.KindSpreadAssignment:
		id = b.node(35, n, "...")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
		if n.Kind == ast.KindSpreadElement && len(b.dotnetImports) != 0 {
			if element := b.c.GetElementTypeOfArrayType(b.c.GetTypeAtLocation(n.Expression())); element != nil {
				if kind := numericAlias(element.Alias().Symbol()); kind != 0 {
					b.dotnetArgumentTypes = append(b.dotnetArgumentTypes, id, kind)
				}
			}
		}
	case ast.KindElementAccessExpression:
		if len(b.dotnetImports) != 0 && n.AsElementAccessExpression().ArgumentExpression.Kind == ast.KindStringLiteral {
			if getter, receiver := b.dotnetAccessor(n, ast.KindGetAccessor); getter != 0 {
				return b.emitDotnetCall(n, dotnetCall{method: getter}, receiver, nil)
			}
		}
		if getter := b.dotnetIndexer(n, false); getter != 0 {
			expr := n.AsElementAccessExpression()
			return b.emitDotnetCall(n, dotnetCall{method: getter}, expr.Expression, []*ast.Node{expr.ArgumentExpression})
		}
		if enumeration := b.objectEnumeration(n); enumeration >= 0 {
			if identifierWrite(n) {
				b.unsupported(n)
			}
			id = b.node(enumeration, n, "Object enumeration")
			row = b.nodes[id-1]
			row.typ = b.typ(b.c.GetTypeAtLocation(n))
			break
		}
		if mode := b.numberPredicate(n); mode >= 0 {
			if identifierWrite(n) {
				b.unsupported(n)
			}
			id = b.node(43+mode, n, "number predicate function")
			row = b.nodes[id-1]
			row.typ = b.typ(b.c.GetTypeAtLocation(n))
			break
		}
		expr := n.AsElementAccessExpression()
		if expr.QuestionDotToken != nil {
			b.unsupported(n)
		}
		id = b.node(33, n, "[]")
		row = b.nodes[id-1]
		row.left = b.lower(expr.Expression)
		row.right = b.lower(expr.ArgumentExpression)
	case ast.KindPropertyAssignment, ast.KindShorthandPropertyAssignment, ast.KindMethodDeclaration, ast.KindGetAccessor, ast.KindSetAccessor:
		if (n.Kind == ast.KindMethodDeclaration || n.Kind == ast.KindGetAccessor || n.Kind == ast.KindSetAccessor) && n.Body() == nil {
			return 0
		}
		name := n.Name()
		key := name
		computed := name.Kind == ast.KindComputedPropertyName
		if computed {
			key = name.Expression()
		}
		staticName, known := b.literalPropertyName(name)
		dynamic := !known
		id = b.node(5, n, "property")
		row = b.nodes[id-1]
		if n.Kind == ast.KindPropertyAssignment && !computed && staticName == "__proto__" && !ast.IsInJsonFile(n) {
			// A marker distinguishes prototype setters from ordinary named data.
			row.fourth = b.node(20, n, "prototype setter")
		} else if objectMethodHasSuper(n) {
			row.fourth = b.node(21, n, "object method home")
		}
		if dynamic {
			previousSuper, previousStatic := b.superSymbol, b.superStatic
			if n.Parent.Kind == ast.KindClassDeclaration || n.Parent.Kind == ast.KindClassExpression {
				b.superSymbol, b.superStatic = b.classKeySuper, b.classKeyStatic
			}
			row.right = b.lower(key)
			b.superSymbol, b.superStatic = previousSuper, previousStatic
			if !computed && name.Kind == ast.KindNumericLiteral {
				b.nodes[row.right-1].typ = b.typ(b.c.GetNumberType())
			}
		} else {
			row.name = b.text(staticName)
		}
		if n.Kind == ast.KindMethodDeclaration || n.Kind == ast.KindGetAccessor || n.Kind == ast.KindSetAccessor {
			row.left = b.functionValue(n)
			if n.Kind == ast.KindGetAccessor || n.Kind == ast.KindSetAccessor {
				marker := b.node(20, n, "accessor")
				b.nodes[marker-1].typ = b.typ(b.c.GetUndefinedType())
				if n.Kind == ast.KindGetAccessor {
					b.nodes[marker-1].constant = 1
				}
				row.third = marker
			}
			row.typ = b.typ(b.c.GetAnyType())
			if dynamic {
				row.constant = 1
			}
		} else if n.Kind == ast.KindPropertyAssignment {
			if dynamic && anonymousPropertyFunction(n.Initializer()) {
				row.constant = 1
			}
			row.left = b.lower(n.Initializer())
		} else {
			row.left = b.lower(n.Name())
		}
	case ast.KindPropertyAccessExpression:
		if len(b.dotnetImports) != 0 {
			if getter, receiver := b.dotnetAccessor(n, ast.KindGetAccessor); getter != 0 {
				return b.emitDotnetCall(n, dotnetCall{method: getter}, receiver, nil)
			}
		}
		symbol := b.moduleObjectReads[n]
		if symbol == 0 {
			symbol = b.flatNamespaceReads[n]
		}
		if symbol != 0 {
			id = b.node(3, n, n.Name().Text())
			row = b.nodes[id-1]
			row.name = b.symbols[symbol-1].name
			row.symbol = symbol
			row.typ = b.typ(b.c.GetTypeAtLocation(n))
			break
		}
		if n.Name().Kind == ast.KindPrivateIdentifier {
			return b.privateProperty(n)
		}
		if enumeration := b.objectEnumeration(n); enumeration >= 0 {
			if identifierWrite(n) {
				b.unsupported(n)
			}
			id = b.node(enumeration, n, "Object enumeration")
			row = b.nodes[id-1]
			row.typ = b.typ(b.c.GetTypeAtLocation(n))
			break
		}
		if mode := b.numberPredicate(n); mode >= 0 {
			if identifierWrite(n) {
				b.unsupported(n)
			}
			id = b.node(43+mode, n, "number predicate function")
			row = b.nodes[id-1]
			row.typ = b.typ(b.c.GetTypeAtLocation(n))
			break
		}
		if n.AsPropertyAccessExpression().QuestionDotToken != nil {
			b.unsupported(n)
		}

		if direct, planned := b.directNamespaceCalls[n]; planned {
			if direct {
				return b.lower(n.Name())
			}
		} else if symbol := b.c.GetSymbolAtLocation(n.Expression()); symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 && b.c.GetAliasedSymbol(symbol).IsExternalModule() {
			member := b.symbol(n.Name())
			function := b.symbols[member-1].function
			// Primitive exports and functions that never read this need no
			// namespace receiver. Retain their direct binding access.
			if function != 0 {
				if b.nodes[function-1].left != 0 && b.nodes[function-1].fourth == 0 {
					return b.lower(n.Name())
				}
			} else {
				kind := b.types[b.typ(b.c.GetTypeAtLocation(n))-1].kind
				if kind == 0 || kind == 1 || kind == 2 {
					return b.lower(n.Name())
				}
			}
		}
		id = b.node(5, n, n.Name().Text())
		row = b.nodes[id-1]
		row.name = b.text(n.Name().Text())
		row.left = b.lower(n.Expression())
	case ast.KindNewExpression:
		if len(b.dotnetClasses) != 0 {
			if id := b.lowerDotnetCall(n); id != 0 {
				return id
			}
		}
		expression := n.AsNewExpression()
		id = b.node(54, n, "new")
		row = b.nodes[id-1]
		row.typ = b.typ(b.c.GetTypeAtLocation(n))
		row.left = b.lower(expression.Expression)
		if expression.Arguments != nil {
			row.children = b.list(expression.Arguments.Nodes)
		}
	case ast.KindCallExpression:
		call := n.AsCallExpression()
		if len(b.dotnetImports) != 0 && call.Expression.Kind == ast.KindElementAccessExpression &&
			len(call.Arguments.Nodes) == 0 && !ast.IsOptionalChain(n) {
			index := call.Expression.AsElementAccessExpression()
			if b.isWellKnownSymbol(index.ArgumentExpression, "dispose") {
				if dispose := b.dotnetDisposer(index.Expression); dispose.method != 0 {
					return b.emitDotnetCall(n, dispose, index.Expression, nil)
				}
			}
		}
		if call.Expression.Kind == ast.KindImportKeyword {
			return b.dynamicImport(n)
		}
		if call.Expression.Kind == ast.KindSuperKeyword {
			if b.dotnetBodyClass != nil {
				if n != b.dotnetSuperCall {
					panic("unexpected CLR base constructor call")
				}
				return b.dotnetBaseConstructor(n)
			}
			id = b.node(60, n, "super call")
			row = b.nodes[id-1]
			row.left = b.rawThis(n)
			row.children = b.list(call.Arguments.Nodes)
			row.typ = b.typ(b.c.GetAnyType())
			break
		}

		if mode := b.numberPredicate(call.Expression); mode >= 0 {
			id = b.node(39+mode, n, "number predicate")
			row = b.nodes[id-1]
			row.typ = b.typ(b.c.GetTypeAtLocation(n))
			row.children = b.list(call.Arguments.Nodes)
			break
		}
		if len(b.dotnetImports) != 0 || len(b.dotnetExports) != 0 || len(b.dotnetTypes) != 0 {
			if id := b.lowerDotnetCall(n); id != 0 {
				return id
			}
		}
		id = b.node(6, n, "(")
		row = b.nodes[id-1]
		own := b.isBuiltinHasOwn(call.Expression)
		if call.Expression.Kind == ast.KindPropertyAccessExpression && call.Expression.Expression().Kind == ast.KindIdentifier &&
			(own || b.isBuiltinIdentifier(call.Expression.Expression()) && (!b.mutableConsoleLog && call.Expression.Expression().Text() == "console" && call.Expression.Name().Text() == "log" || !b.mutablePerformanceNow && call.Expression.Expression().Text() == "performance" && call.Expression.Name().Text() == "now")) {
			owner := b.node(3, call.Expression.Expression(), call.Expression.Expression().Text())
			b.nodes[owner-1].name = b.text(call.Expression.Expression().Text())
			property := b.node(5, call.Expression, call.Expression.Name().Text())
			b.nodes[property-1].name = b.text(call.Expression.Name().Text())
			b.nodes[property-1].left = owner
			if own {
				b.nodes[property-1].constant = 1
			}
			row.left = property
		} else {
			row.left = b.lower(call.Expression)
		}
		if b.isBuiltinArrayTest(n) {
			b.nodes[row.left-1].constant |= arrayIsArrayProofFlag
		}
		row.children = b.list(call.Arguments.Nodes)
		if b.intrinsicVoidCall(row.left) {
			row.typ = b.intrinsicVoidType()
		}
	case ast.KindBinaryExpression:
		if b.matchedCatchType == n {
			id = b.node(2, n, "true")
			b.nodes[id-1].typ = b.typ(b.c.GetBooleanType())
			break
		}
		expr := n.AsBinaryExpression()
		if expr.OperatorToken.Kind == ast.KindEqualsToken {
			left := ast.SkipOuterExpressions(expr.Left, ast.OEKParentheses|ast.OEKAssertions)
			if setter := b.dotnetIndexer(left, true); setter != 0 {
				index := left.AsElementAccessExpression()
				return b.emitDotnetCall(n, dotnetCall{method: setter}, index.Expression, []*ast.Node{index.ArgumentExpression, expr.Right})
			}
			if len(b.dotnetClasses) != 0 && dotnetNamedAccess(left) {
				if setter, receiver := b.dotnetAccessor(left, ast.KindSetAccessor); setter != 0 {
					return b.emitDotnetCall(n, dotnetCall{method: setter}, receiver, []*ast.Node{expr.Right})
				}
			}
			pattern := assignmentPatternNode(expr.Left)
			if pattern.Kind == ast.KindArrayLiteralExpression || pattern.Kind == ast.KindObjectLiteralExpression {
				id = b.assignmentPattern(pattern)
				b.nodes[id-1].typ = b.typ(b.c.GetTypeAtLocation(n))
				return b.assignmentPatternValue(n, id, b.lower(expr.Right))
			}
		}
		if expr.OperatorToken.Kind == ast.KindInKeyword {
			id = b.node(67, n, "in")
			row = b.nodes[id-1]
			row.typ = b.typ(b.c.GetTypeAtLocation(n))
			if expr.Left.Kind == ast.KindPrivateIdentifier {
				row.left = b.privateReference(expr.Left)
				row.constant = 1
			} else {
				row.left = b.lower(expr.Left)
			}
			row.right = b.lower(expr.Right)
			break
		}
		if expr.OperatorToken.Kind == ast.KindCommaToken {
			id = b.node(31, n, ",")
			row = b.nodes[id-1]
			row.left = b.lower(expr.Left)
			row.right = b.lower(expr.Right)
			break
		}
		if expr.OperatorToken.Kind == ast.KindQuestionQuestionToken {
			id = b.node(30, n, "??")
			row = b.nodes[id-1]
			row.left = b.lower(expr.Left)
			row.right = b.lower(expr.Right)
			break
		}
		op := operators[expr.OperatorToken.Kind]
		if op == "" {
			b.unsupported(n)
		}
		kind := 7
		if expr.OperatorToken.Kind >= ast.KindFirstAssignment && expr.OperatorToken.Kind <= ast.KindLastAssignment {
			kind = 10
			left := b.c.GetBaseTypeOfLiteralType(b.c.GetTypeAtLocation(expr.Left))
			right := b.c.GetBaseTypeOfLiteralType(b.c.GetTypeAtLocation(expr.Right))
			addition := op == "+=" && (left.Flags()&checker.TypeFlagsStringLike != 0 || (left.Flags()|right.Flags())&checker.TypeFlagsAny != 0)
			logical := op == "&&=" || op == "||=" || op == "??="
			if op != "=" && !addition && !logical && (!numericOperand(left) || !numericOperand(right)) {
				b.unsupported(n)
			}
		}
		id = b.node(kind, n, op)
		row = b.nodes[id-1]
		if kind == 10 {
			row.left = b.lowerUpdateTarget(id, expr.Left)
		} else {
			row.left = b.lower(expr.Left)
		}
		row.right = b.lower(expr.Right)
	case ast.KindPrefixUnaryExpression:
		expr := n.AsPrefixUnaryExpression()
		op := operators[expr.Operator]
		if op == "" {
			b.unsupported(n)
		}
		if op == "++" || op == "--" {
			if !numericOperand(b.c.GetBaseTypeOfLiteralType(b.c.GetTypeAtLocation(expr.Operand))) {
				b.unsupported(n)
			}
			id = b.node(11, n, op)
			row = b.nodes[id-1]
			row.left = b.lowerUpdateTarget(id, expr.Operand)
			row.constant = 1
			break
		}
		id = b.node(8, n, op)
		row = b.nodes[id-1]
		row.left = b.lower(expr.Operand)
	case ast.KindPostfixUnaryExpression:
		expr := n.AsPostfixUnaryExpression()
		if !numericOperand(b.c.GetBaseTypeOfLiteralType(b.c.GetTypeAtLocation(expr.Operand))) {
			b.unsupported(n)
		}
		id = b.node(11, n, operators[expr.Operator])
		row = b.nodes[id-1]
		row.left = b.lowerUpdateTarget(id, expr.Operand)
	case ast.KindNonNullExpression:
		id = b.node(9, n, "non-null assertion")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
	case ast.KindAsExpression, ast.KindTypeAssertionExpression, ast.KindSatisfiesExpression:
		id = b.node(9, n, "as")
		if n.Kind != ast.KindSatisfiesExpression && (len(b.dotnetImports) != 0 || b.numericAnnotation(n.Type()) >= dotnetLong) {
			kind := b.numericAnnotation(n.Type())
			if kind == 0 {
				kind = b.clrArgument(b.c.GetTypeAtLocation(n))
			}
			if kind != 0 {
				b.dotnetArgumentTypes = append(b.dotnetArgumentTypes, id, kind)
			}
		}
		row = b.nodes[id-1]
		row.arrayParameterHint = ownedArrayParameterHint(b.c.GetTypeAtLocation(n))
		if ast.IsConstAssertion(n) && n.Expression().Kind == ast.KindArrayLiteralExpression {
			row.constant = 1
		}
		row.left = b.lower(n.Expression())
	case ast.KindFunctionDeclaration:
		return b.localFunction(n)
	case ast.KindDebuggerStatement:
		id = b.node(91, n, "debugger")
		row = b.nodes[id-1]
	case ast.KindBlock:
		id = b.node(12, n, "{")
		row = b.nodes[id-1]
		row.name = b.text("scope")
		row.children = b.blockStatements(n.AsBlock().Statements.Nodes)
	case ast.KindVariableStatement:
		if ast.HasAmbientModifier(n) {
			return 0
		}
		return b.lower(n.AsVariableStatement().DeclarationList)
	case ast.KindVariableDeclarationList:
		declarations := n.AsVariableDeclarationList().Declarations.Nodes
		if len(declarations) == 1 {
			return b.lower(declarations[0])
		}
		id = b.node(12, n, "{")
		row = b.nodes[id-1]
		row.children = b.list(declarations)
	case ast.KindVariableDeclaration, ast.KindParameter:
		if n.Kind == ast.KindParameter && n.Name().Kind == ast.KindThisKeyword {
			return 0
		}
		if n.Kind == ast.KindVariableDeclaration {
			if result, ok := b.numberPredicateBindings(n); ok {
				return result
			}
		}
		if n.Kind == ast.KindVariableDeclaration && (n.Name().Kind == ast.KindArrayBindingPattern || n.Name().Kind == ast.KindObjectBindingPattern) {
			id = b.lower(n.Name())
			initializer := b.lower(n.Initializer())
			b.nodes[id-1].left = initializer
			return id
		}
		if n.Kind == ast.KindParameter && n.Name().Kind == ast.KindIdentifier && n.Name().Text() == "this" {
			return 0
		}
		rest := n.Kind == ast.KindParameter && n.AsParameterDeclaration().DotDotDotToken != nil
		pattern := n.Name().Kind == ast.KindArrayBindingPattern || n.Name().Kind == ast.KindObjectBindingPattern
		if n.Name().Kind != ast.KindIdentifier && !(n.Kind == ast.KindParameter && pattern) {
			b.unsupported(n)
		}
		name := "$parameter"
		if !pattern {
			name = n.Name().Text()
		}
		id = b.node(13, n, name)
		row = b.nodes[id-1]
		row.name = b.text(name)
		if pattern {
			b.symbols = append(b.symbols, irSymbol{name: row.name})
			row.symbol = len(b.symbols)
			row.right = b.lower(n.Name())
		} else {
			row.symbol = b.symbol(n.Name())
		}
		checkedType := b.c.GetTypeAtLocation(n.Name())
		initializer := n.Initializer()
		if mode := b.refType(checkedType).mode; n.Kind == ast.KindVariableDeclaration && !pattern && mode != 0 && mode != dotnetPointer {
			// A ref local owns the element slot. Do not plan a separate object
			// for its initializer or promote that object to a module field.
			if ast.GetCombinedNodeFlags(n)&ast.NodeFlagsConst == 0 || initializer == nil {
				panic("a CLR reference local requires a const binding initialized with a reference or { value: ... }")
			}
			if initializer.Kind == ast.KindObjectLiteralExpression {
				if mode == dotnetIn {
					panic("use Ref for local storage")
				}
				properties := initializer.AsObjectLiteralExpression().Properties.Nodes
				if len(properties) != 1 || properties[0].Kind != ast.KindPropertyAssignment ||
					properties[0].Name().Kind == ast.KindComputedPropertyName || properties[0].Name().Text() != "value" {
					panic("a CLR reference initializer requires a single value property")
				}
				initializer = properties[0].Initializer()
			} else if b.refType(b.c.GetTypeAtLocation(initializer)).mode == 0 {
				panic("expected a CLR reference initializer")
			}
		}
		if initializer != nil && ast.IsConstAssertion(initializer) && n.Kind == ast.KindVariableDeclaration {
			if _, exported := b.dotnetExports[n.Parent.Parent]; exported {
				initializer = initializer.Expression()
			}
		}
		row.left = b.lower(initializer)
		row.typ = b.typ(checkedType)
		if n.Kind == ast.KindVariableDeclaration && !pattern && ast.GetCombinedNodeFlags(n)&ast.NodeFlagsConst != 0 &&
			n.Initializer() != nil && n.Initializer().Kind == ast.KindArrayLiteralExpression && b.isNumberStringArray(checkedType) {
			row.arrayParameterHint = 6 // (number | string)[] literal
		}
		if n.Kind == ast.KindParameter && n.Initializer() == nil && !pattern && !rest {
			row.arrayParameterHint = ownedArrayParameterHint(checkedType)
		}
		if rest {
			row.third = b.node(32, n, "rest")
			b.nodes[row.third-1].typ = row.typ
			row.constant = 1
		}
		if n.Kind == ast.KindVariableDeclaration && ast.GetCombinedNodeFlags(n)&ast.NodeFlagsBlockScoped == 0 {
			row.fourth = b.node(1, n, "var")
			b.nodes[row.fourth-1].typ = b.typ(b.c.GetStringType())
		}
		if n.Kind == ast.KindParameter && (n.Initializer() != nil || n.AsParameterDeclaration().QuestionToken != nil) {
			initializer := n.Initializer()
			emptyArrayDefault := initializer != nil && initializer.Kind == ast.KindArrayLiteralExpression &&
				len(initializer.AsArrayLiteralExpression().Elements.Nodes) == 0
			if initializer != nil && initializer.Kind == ast.KindArrayLiteralExpression {
				array := b.types[row.typ-1]
				if array.kind == 7 && array.element != 0 {
					switch b.types[array.element-1].kind {
					case 0:
						row.arrayParameterHint = 4 // number[]
					case 1:
						row.arrayParameterHint = 5 // string[]
					}
				}
			}
			arrayOfRecordUnion := emptyArrayDefault && b.types[row.typ-1].kind == 7 && b.types[row.typ-1].element != 0 &&
				b.types[b.types[row.typ-1].element-1].kind == 9
			arrayOfRecordShape := emptyArrayDefault && b.types[row.typ-1].kind == 7 && b.types[row.typ-1].element != 0 &&
				b.types[b.types[row.typ-1].element-1].kind == 6 &&
				b.types[b.types[row.typ-1].element-1].fields != 0 &&
				b.types[b.types[row.typ-1].element-1].name == 0
			_, exported := b.dotnetExports[n.Parent]
			if !exported && b.types[row.typ-1].kind != 0 && b.types[row.typ-1].kind != 2 && !arrayOfRecordUnion && !arrayOfRecordShape {
				row.typ = b.typ(b.c.GetAnyType())
			}
			row.constant = 1
		}
		if pattern {
			row.typ = b.typ(b.c.GetAnyType())
		}
		b.symbols[row.symbol-1].typ = row.typ
		if n.Initializer() == nil && n.Kind == ast.KindVariableDeclaration {
			if b.types[row.typ-1].kind == 3 {
				b.unsupported(n)
			}
			row.left = b.node(20, n, "undefined")
			b.nodes[row.left-1].typ = b.typ(b.c.GetUndefinedType())
			b.nodes[row.left-1].constant = 1
		}
		if ast.GetCombinedNodeFlags(n)&ast.NodeFlagsConst != 0 {
			row.constant = 1
		}
	case ast.KindArrayBindingPattern, ast.KindObjectBindingPattern:
		id = b.node(36, n, "[")
		row = b.nodes[id-1]
		row.typ = b.typ(b.c.GetTypeAtLocation(n))
		if n.Kind == ast.KindObjectBindingPattern {
			row.constant = 1
		}
		row.children = b.list(n.Elements())
	case ast.KindBindingElement:
		if n.Name() == nil {
			id = b.node(20, n, "hole")
			b.nodes[id-1].typ = b.typ(b.c.GetUndefinedType())
			b.nodes[id-1].constant = 1
			return id
		}
		id = b.node(37, n, "binding")
		row = b.nodes[id-1]
		row.typ = b.typ(b.c.GetTypeAtLocation(n.Name()))
		row.left = b.lower(n.Initializer())
		if ast.GetCombinedNodeFlags(n)&ast.NodeFlagsBlockScoped == 0 {
			row.name = b.text("var")
		} else if ast.GetCombinedNodeFlags(n)&ast.NodeFlagsConst != 0 {
			row.name = b.text("const")
		} else {
			row.name = b.text("let")
		}
		if n.Name().Kind == ast.KindIdentifier {
			row.symbol = b.symbol(n.Name())
			b.symbols[row.symbol-1].typ = row.typ
		} else if n.Name().Kind == ast.KindArrayBindingPattern || n.Name().Kind == ast.KindObjectBindingPattern {
			row.right = b.lower(n.Name())
		} else {
			b.unsupported(n)
		}
		if n.AsBindingElement().DotDotDotToken != nil {
			row.constant = 1
		}
		if n.Parent.Kind == ast.KindObjectBindingPattern && n.AsBindingElement().DotDotDotToken == nil {
			key := n.AsBindingElement().PropertyName
			if key == nil {
				key = n.Name()
			}
			if key.Kind == ast.KindComputedPropertyName {
				row.third = b.lower(key.Expression())
			} else {
				row.third = b.node(1, key, key.Text())
				b.nodes[row.third-1].typ = b.typ(b.c.GetStringType())
			}
		}
	case ast.KindThrowStatement:
		id = b.node(50, n, "throw")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
	case ast.KindTryStatement:
		statement := n.AsTryStatement()
		id = b.node(51, n, "try")
		row = b.nodes[id-1]
		row.left = b.lower(statement.TryBlock)
		row.third = b.lower(statement.FinallyBlock)
		if statement.CatchClause != nil {
			clause := statement.CatchClause.AsCatchClause()
			wrapper := b.node(12, statement.CatchClause, "{")
			b.nodes[wrapper-1].name = b.text("scope")
			kind, statements, matched := b.dotnetCatch(clause)
			var body int
			if kind != 0 {
				b.dotnetTypes[b.symbol(clause.VariableDeclaration.Name())] = dotnetBindingType{kind: kind}
				body = b.node(12, clause.Block, "{")
				b.nodes[body-1].name = b.text("scope")
				previous := b.matchedCatchType
				b.matchedCatchType = matched
				children := b.blockStatements(statements)
				b.matchedCatchType = previous
				b.nodes[body-1].children = children
			} else {
				body = b.lower(clause.Block)
			}
			if usesCatchBinding(clause) {
				binding := b.lower(clause.VariableDeclaration)
				value := b.node(52, clause.VariableDeclaration, "caught")
				b.nodes[value-1].typ = b.typ(b.c.GetAnyType())
				if kind != 0 {
					b.nodes[value-1].symbol = b.nodes[binding-1].symbol
				}
				b.nodes[binding-1].left = value
				b.nodes[binding-1].name = b.text("let")
				b.catchBinding(binding)
				b.nodes[binding-1].next = body
				b.nodes[wrapper-1].children = binding
			} else {
				b.nodes[wrapper-1].children = body
			}
			row.right = wrapper
			_, exported := b.dotnetExports[awaitOwner(n)]
			if (kind != 0 || exported) && row.third != 0 {
				// A CLR try/catch/finally has two nested protected regions.
				inner := b.node(51, n, "try")
				b.nodes[inner-1].left, b.nodes[inner-1].right = row.left, wrapper
				row.left, row.right = inner, 0
			}
		}
	case ast.KindYieldExpression:
		if b.generatorOwner == nil || awaitOwner(n) != b.generatorOwner {
			b.unsupported(n)
		}
		id = b.node(rawGeneratorYield, n, "yield")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
		if n.AsYieldExpression().AsteriskToken != nil {
			row.constant = 1
		}
		row.typ = b.typ(b.c.GetAnyType())
	case ast.KindAwaitExpression:
		if b.awaitReturnOwner == nil || awaitOwner(n) != b.awaitReturnOwner {
			b.unsupported(n)
		}
		id = b.node(rawAsyncAwait, n, "await")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
		row.typ = b.typ(b.c.GetTypeAtLocation(n))
	case ast.KindReturnStatement:
		if len(b.dotnetAsync) != 0 {
			if managed, ok := b.dotnetAsync[awaitOwner(n)]; ok {
				return managed.returnStatement(b, n)
			}
		}
		id = b.node(14, n, "return")
		row = b.nodes[id-1]
		row.left = b.asyncReturnExpression(n.Expression())
	case ast.KindIfStatement:
		s := n.AsIfStatement()
		id = b.node(15, n, "if")
		row = b.nodes[id-1]
		row.left = b.lower(s.Expression)
		row.right = b.lower(s.ThenStatement)
		row.third = b.lower(s.ElseStatement)
	case ast.KindWhileStatement:
		s := n.AsWhileStatement()
		id = b.node(16, n, "while")
		row = b.nodes[id-1]
		row.left = b.lower(s.Expression)
		b.beginControl(n, id, true)
		row.right = b.lower(s.Statement)
		b.endControl()
	case ast.KindDoStatement:
		s := n.AsDoStatement()
		id = b.node(24, n, "do")
		row = b.nodes[id-1]
		row.left = b.lower(s.Expression)
		b.beginControl(n, id, true)
		row.right = b.lower(s.Statement)
		b.endControl()
	case ast.KindBreakStatement, ast.KindContinueStatement:
		kind := 25
		var label *ast.Node
		if n.Kind == ast.KindContinueStatement {
			kind = 26
			label = n.AsContinueStatement().Label
		} else {
			label = n.AsBreakStatement().Label
		}
		id = b.node(kind, n, "jump")
		row = b.nodes[id-1]
		if label != nil {
			target := b.labels[label.Text()]
			row.left = target.id
			if kind == 26 {
				row.left = b.controlIDs[target.statement]
			}
		} else {
			for i := len(b.controls) - 1; i >= 0; i-- {
				if kind == 25 || b.controls[i].loop {
					row.left = b.controls[i].id
					break
				}
			}
		}
		if row.left == 0 {
			b.unsupported(n)
		}
	case ast.KindLabeledStatement:
		s := n.AsLabeledStatement()
		id = b.node(29, n, s.Label.Text())
		row = b.nodes[id-1]
		previous, exists := b.labels[s.Label.Text()]
		statement := s.Statement
		for statement.Kind == ast.KindLabeledStatement {
			statement = statement.AsLabeledStatement().Statement
		}
		b.labels[s.Label.Text()] = irLabel{id, statement}
		row.left = b.lower(s.Statement)
		if exists {
			b.labels[s.Label.Text()] = previous
		} else {
			delete(b.labels, s.Label.Text())
		}
	case ast.KindSwitchStatement:
		s := n.AsSwitchStatement()
		id = b.node(27, n, "switch")
		row = b.nodes[id-1]
		row.left = b.lower(s.Expression)
		b.beginControl(n, id, false)
		clauses := s.CaseBlock.AsCaseBlock().Clauses.Nodes
		declarations := []*ast.Node{}
		for _, clause := range clauses {
			for _, statement := range clause.AsCaseOrDefaultClause().Statements.Nodes {
				if statement.Kind == ast.KindFunctionDeclaration && statement.Body() != nil {
					declarations = append(declarations, statement)
				}
			}
		}
		first := b.list(declarations)
		row.children = b.list(clauses)
		b.endControl()
		if first != 0 {
			// The wrapper owns both hoisted functions and case-local bindings.
			row.constant = 1
			b.nodes[id-1] = row
			tail := first
			for b.nodes[tail-1].next != 0 {
				tail = b.nodes[tail-1].next
			}
			b.nodes[tail-1].next = id
			id = b.node(12, n, "{")
			row = b.nodes[id-1]
			row.name = b.text("scope")
			row.children = first
		}
	case ast.KindCaseClause, ast.KindDefaultClause:
		s := n.AsCaseOrDefaultClause()
		id = b.node(28, n, "case")
		row = b.nodes[id-1]
		row.left = b.lower(s.Expression)
		row.children = b.list(nonFunctionStatements(s.Statements.Nodes))
	case ast.KindForStatement:
		s := n.AsForStatement()
		id = b.node(17, n, "for")
		row = b.nodes[id-1]
		row.left = b.lower(s.Initializer)
		if s.Initializer != nil && s.Initializer.Kind != ast.KindVariableDeclarationList {
			statement := b.node(18, s.Initializer, ";")
			b.nodes[statement-1].left = row.left
			row.left = statement
		}
		row.right = b.lower(s.Condition)
		row.third = b.lower(s.Incrementor)
		b.beginControl(n, id, true)
		row.fourth = b.lower(s.Statement)
		b.endControl()
	case ast.KindForOfStatement, ast.KindForInStatement:
		if n.Kind == ast.KindForOfStatement && len(b.dotnetImports) != 0 {
			if loop := b.dotnetForOf(n); loop != 0 {
				return loop
			}
		}
		s := n.AsForInOrOfStatement()
		if s.AwaitModifier != nil {
			if b.awaitReturnOwner == nil || awaitOwner(n) != b.awaitReturnOwner {
				b.unsupported(n)
			}
		}
		id = b.node(34, n, "of")
		if n.Kind == ast.KindForInStatement {
			b.nodes[id-1].kind = 68
		}
		row = b.nodes[id-1]
		if s.AwaitModifier != nil {
			row.third = b.node(20, n, "for await")
			b.nodes[row.third-1].typ = b.typ(b.c.GetAnyType())
		}
		if s.Initializer.Kind == ast.KindVariableDeclarationList {
			flags := ast.GetCombinedNodeFlags(s.Initializer)
			if flags&ast.NodeFlagsBlockScoped != 0 {
				row.constant = 1
			}
		}
		initializer := assignmentPatternNode(s.Initializer)
		if initializer.Kind == ast.KindArrayLiteralExpression || initializer.Kind == ast.KindObjectLiteralExpression {
			row.left = b.assignmentPattern(initializer)
		} else {
			row.left = b.lower(s.Initializer)
		}
		row.right = b.lower(s.Expression)
		key := 0
		if n.Kind == ast.KindForInStatement {
			key = b.constForInKey(s.Initializer, row.left)
		}
		b.beginControl(n, id, true)
		if s.Initializer.Kind == ast.KindVariableDeclarationList && ast.GetCombinedNodeFlags(s.Initializer)&ast.NodeFlagsUsing != 0 {
			row.fourth = b.lowerUsingIteration(n, row.left)
		} else {
			row.fourth = b.lower(s.Statement)
		}
		b.endControl()
		delete(b.forInKeyTypes, key)
	case ast.KindExpressionStatement:
		id = b.node(18, n, ";")
		row = b.nodes[id-1]
		row.left = b.lower(n.Expression())
	default:
		b.unsupported(n)
	}
	if row.token == 0 {
		row = b.nodes[id-1]
	}
	if row.typ == 0 && (row.kind <= 11 || row.kind >= 20 && row.kind <= 23 || row.kind >= 30 && row.kind <= 33) {
		row.typ = b.typ(b.c.GetTypeAtLocation(n))
	}
	if row.kind == 20 {
		row.typ = b.typ(b.c.GetUndefinedType())
	}
	if n.Kind == ast.KindVariableDeclaration || n.Kind == ast.KindParameter {
		owner, exported := b.dotnetExports[n.Parent.Parent]
		exported = exported && n.Kind == ast.KindVariableDeclaration && n.Parent.Parent.Kind == ast.KindVariableStatement
		b.recordDotnetBinding(n, row.symbol, exported)
		if n.Kind == ast.KindParameter {
			if tags, _ := b.splitParameterAttributes(n); len(tags) != 0 {
				if _, ok := b.dotnetExports[n.Parent]; !ok && (b.dotnetBodyClass == nil || n.Parent.Parent != b.dotnetBodyClass) {
					panic("@dotnetAttribute requires a parameter on an exported CLR method")
				}
				b.dotnetAttributes[row.symbol] = tags
			}
		}
		if exported {
			b.dotnetOwners[row.symbol] = b.text(owner)
		}
	}
	b.registerUsingBinding(n, &row)
	b.contextualObject(n, &row)
	checkedType := row.typ
	b.preserveDynamicType(n, &row)
	if keyType := b.forInKeyTypes[row.symbol]; row.kind == 3 && keyType != 0 {
		row.typ = keyType
	}
	if n.Kind == ast.KindPropertyAccessExpression && row.kind == 5 && row.fourth == 0 &&
		checkedType != 0 && checkedType != row.typ {
		checked := b.types[checkedType-1]
		if checked.kind == 7 && checked.element != 0 &&
			(b.types[checked.element-1].kind == 6 || b.types[checked.element-1].kind == 9) &&
			b.c.IsArrayType(b.c.GetTypeAtLocation(n)) {
			row.arrayParameterHint = 7 // property with checked record array type
		}
	}
	b.deletableLiteral(n, &row)
	if n.Kind == ast.KindPropertyAccessExpression && row.kind == 5 && row.fourth == 0 && row.typ != 0 && b.types[row.typ-1].kind == 1 && n.Expression().Kind == ast.KindIdentifier {
		storage := b.nodes[row.left-1].typ
		if storage != 0 && (b.types[storage-1].kind == 4 || b.types[storage-1].kind == 5 || b.types[storage-1].kind == 6) {
			// Keep the narrowed type separate from the binding's storage type.
			flow := b.c.GetTypeAtLocation(n.Expression())
			if flow.Flags()&checker.TypeFlagsObject != 0 {
				hint := b.typ(flow)
				if shape := b.types[hint-1]; shape.kind == 6 && shape.name == 0 && shape.fields != 0 {
					row.receiverTypeHint = hint
				}
			}
		}
	}

	b.nodes[id-1] = row
	return id
}
func exportIR(s *session) (result []byte, err error) {
	defer func() {
		if failure := recover(); failure != nil {
			err = fmt.Errorf("%v", failure)
		}
	}()
	c, release := s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
	// Emit-resolver queries lock the checker themselves; discover modules before
	// holding its exclusive lock for IR construction.
	release()
	b := &irBuilder{legacyDecorators: s.legacyDecorators, c: c, file: s.file, textIDs: map[string]int{}, typeIDs: map[*checker.Type]int{}, primitives: map[int]int{}, symbolIDs: map[*ast.Symbol]int{}}
	b.assignClassFields = !s.program.Options().GetUseDefineForClassFields()
	b.nativeClassFields = s.program.Options().GetEmitScriptTarget() >= core.ScriptTargetES2022
	b.controlIDs = map[*ast.Node]int{}
	b.labels = map[string]irLabel{}
	b.prepareDotnetImports(s)
	files := b.moduleFiles(s)
	b.prepareJSX(files, s.program.Options())
	b.prepareEnums(files)
	c, release = s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
	defer release()
	b.c = c
	b.prepareAttributes(files)
	b.prepareDotnetExports(files)
	b.prepareDotnetContracts()
	attributeTypes := make([]int, len(b.dotnetAttributeTypes))
	for i, argument := range b.dotnetAttributeTypes {
		attributeTypes[i] = b.explicitDotnetArgument(argument)
	}
	b.checkDotnetAssignments(files)
	b.dotnetGenerics = map[int][]int{}
	b.dotnetBounds = map[int][][]int{}
	unusedDeclarations, pureNamespaces := b.unusedModuleDeclarations(s.file, files)
	b.prepareNativeShapeViews(files, unusedDeclarations)
	b.prepareJSONModules(files)
	b.prepareExportAssignments(files)
	b.prepareBuiltinMethodWrites(files)
	b.prepareEnumNamespaces(files)
	b.prepareDynamicModules(files)
	b.prepareClosedLiteralNamespaces(files, pureNamespaces, unusedDeclarations)
	b.prepareDeletion(files, unusedDeclarations)
	functions := map[*ast.Node]int{}
	last := 0
	for _, file := range files {
		b.file = file
		for _, n := range file.Statements.Nodes {
			_, omitted := unusedDeclarations[n]
			if n.Kind != ast.KindFunctionDeclaration || n.Body() == nil || omitted {
				continue
			}
			name := "default"
			symbol := 0
			if n.Name() == nil {
				symbol = b.symbolFor(n.Symbol(), name)
			} else {
				name = n.Name().Text()
				symbol = b.symbol(n.Name())
			}
			id := b.node(19, n, name)
			owner, exported := b.dotnetExports[n]
			b.recordDotnetBinding(n, symbol, exported)
			if exported {
				b.dotnetOwners[symbol] = b.text(owner)
				b.bindMethodAttributes(n, symbol)
				for _, p := range n.TypeParameters() {
					b.dotnetGenerics[symbol] = append(b.dotnetGenerics[symbol], b.text(p.Name().Text()))
					b.dotnetBounds[symbol] = append(b.dotnetBounds[symbol], b.genericBounds(p))
				}
			}
			typ := b.functionResultType(n)
			b.nodes[id-1].name = b.text(name)
			b.nodes[id-1].symbol = symbol
			b.nodes[id-1].typ = typ
			b.symbols[symbol-1].typ = typ
			b.symbols[symbol-1].function = id
			if _, managed := b.dotnetAsync[n]; !managed && !b.markSuspendingFunction(id, n) {
				b.markFunctionPrototype(id, n)
			}
			functions[n] = id
			if last == 0 {
				b.functions = id
			} else {
				b.nodes[last-1].next = id
			}
			last = id
		}
	}
	b.lowerDotnetBodies(last)
	for _, file := range files {
		b.file = file
		for _, n := range file.Statements.Nodes {
			if id := functions[n]; id != 0 {
				children, body := b.functionParts(n, id)
				b.nodes[id-1].children = children
				b.nodes[id-1].left = body
			}
		}
	}
	last = 0
	for _, file := range files {
		b.file = file
		block := b.node(12, file.AsNode(), "module")
		b.nodes[block-1].constant = 1
		if last == 0 {
			b.statements = block
		} else {
			b.nodes[last-1].next = block
		}
		last = block
		if ast.IsJsonSourceFile(file) {
			b.nodes[block-1].children = b.jsonModuleInitializer(file)
			continue
		}
		previousAwait := b.awaitReturnOwner
		if b.moduleAsync[file] {
			b.awaitReturnOwner = file.AsNode()
		}
		previousUsing := b.usingStack
		scope := usingScope{builder: b, block: block}
		if b.hasUsingDeclarations(file.Statements.Nodes) {
			scope.disposers = b.dotnetDisposers(file.Statements.Nodes)
			if scope.disposers == nil {
				b.usingStack = b.newUsingStack()
			}
		}
		appendStatement := scope.append
		var exportAssignment *ast.Node
		for _, n := range file.Statements.Nodes {
			if n.Kind == ast.KindFunctionDeclaration {
				continue
			}
			if b.omittedClassMembers[n] || b.typeOnlyAssignments[n] {
				continue
			}
			if scope.acquire(n) {
				continue
			}
			if effects, omitted := unusedDeclarations[n]; omitted {
				if initializers, projected := b.moduleObjectInitializers[n]; projected {
					for _, initializer := range initializers {
						value := b.lower(initializer.value)
						if initializer.symbol == 0 {
							appendStatement(b.expressionStatement(initializer.value, value))
							continue
						}
						id := b.node(13, initializer.value, "const")
						symbol := b.symbols[initializer.symbol-1]
						binding := &b.nodes[id-1]
						binding.name, binding.typ, binding.symbol = symbol.name, symbol.typ, initializer.symbol
						binding.constant, binding.left = 1, value
						appendStatement(id)
					}
					continue
				}
				for _, expression := range effects {
					appendStatement(b.expressionStatement(expression, b.lower(expression)))
				}
				continue
			}
			if n.Kind == ast.KindExportAssignment && n.AsExportAssignment().IsExportEquals {
				exportAssignment = n
				continue
			}
			appendStatement(b.lower(n))
		}
		if exportAssignment != nil {
			appendStatement(b.lower(exportAssignment))
		}
		if b.usingStack != previousUsing {
			b.nodes[block-1].children = b.wrapUsing(file.AsNode(), b.usingStack, b.nodes[block-1].children)
		}
		b.usingStack = previousUsing
		b.awaitReturnOwner = previousAwait
	}
	b.initializeDynamicModules(files, s.file)
	b.initializeModuleNamespaces()
	b.dynamicNamespaces()
	b.normalizeDynamicBindings()
	var data bytes.Buffer
	put := func(v int) { _ = binary.Write(&data, binary.LittleEndian, int32(v)) }
	put(0x41524970)
	put(len(b.texts))
	for _, text := range b.texts {
		put(len(text))
		data.WriteString(text)
	}
	put(len(b.types))
	for _, t := range b.types {
		put(t.kind)
		put(t.name)
		put(t.fields)
		put(t.element)
		put(t.numberElement)
		put(t.numberElementArrayFamily)
		put(t.numberIndexFlags)
		put(t.flags)
	}
	put(len(b.fields))
	for _, f := range b.fields {
		put(f.name)
		put(f.typ)
		put(f.next)
		put(f.optional | f.arrayFamily<<1)
		put(f.callbackSignature)
		put(f.mayBeCallable)
	}
	put(len(b.tokens))
	for _, t := range b.tokens {
		put(t.text)
		put(t.line)
		put(t.column)
		put(t.file)
	}
	put(len(b.nodes))
	for _, n := range b.nodes {
		for _, v := range []int{n.kind, n.token, n.name, n.typ, n.left, n.right, n.third, n.fourth, n.children, n.next, n.symbol, n.constant} {
			put(v)
		}
	}
	put(len(b.symbols))
	for _, symbol := range b.symbols {
		put(symbol.name)
		put(symbol.typ)
		put(symbol.function)
	}
	put(b.functions)
	put(b.statements)
	put(len(b.sourceTexts))
	for id := 1; id <= len(b.nodes); id++ {
		if source := b.sourceTexts[id]; source != 0 {
			put(id)
			put(source)
		}
	}
	var hints []int
	for i, n := range b.nodes {
		if n.kind == 5 && n.receiverTypeHint != 0 && n.left != 0 && n.receiverTypeHint != b.nodes[n.left-1].typ {
			hints = append(hints, i+1, n.receiverTypeHint)
		}
	}
	put(len(hints) / 2)
	for _, v := range hints {
		put(v)
	}
	hints = hints[:0]
	for i, n := range b.nodes {
		if (n.kind == 5 || n.kind == 13 || n.kind == 32 || n.kind == 57) && n.arrayParameterHint != 0 {
			hints = append(hints, i+1, n.arrayParameterHint)
		}
	}
	put(len(hints) / 2)
	for _, v := range hints {
		put(v)
	}
	arrayAssertions := make([]int, 0)
	for i, n := range b.nodes {
		if n.kind == 9 && n.arrayParameterHint > 0 && n.arrayParameterHint <= 3 {
			arrayAssertions = append(arrayAssertions, i+1, n.arrayParameterHint)
		}
	}
	put(len(arrayAssertions) / 2)
	for _, v := range arrayAssertions {
		put(v)
	}
	localArrows := b.moduleLocalArrows(files)
	put(len(localArrows))
	for _, binding := range localArrows {
		put(binding)
	}
	localFunctions := b.bundleLocalFunctions(s.file, files, functions)
	put(len(localFunctions))
	for _, binding := range localFunctions {
		put(binding)
	}
	putName := func(name string) { put(len(name)); data.WriteString(name) }
	putStrings := func(tags []string) {
		put(len(tags))
		for _, tag := range tags {
			putName(tag)
		}
	}
	put(len(b.dotnetEnums))
	put(len(b.dotnetContracts))
	for _, enum := range b.dotnetEnums {
		putName(enum.owner)
		putName(enum.name)
		put(enum.backing)
		put(len(enum.members))
		for _, member := range enum.members {
			putName(member.name)
			put(int(member.value))
		}
	}
	for _, contract := range b.dotnetContracts {
		putName(contract.owner)
		putName(contract.node.Name().Text())
		switch contract.node.Kind {
		case ast.KindClassDeclaration:
			if contract.valueType {
				put(3 + boolInt(contract.readOnly) + 2*boolInt(contract.byRefLike))
			} else {
				put(1)
			}
		case ast.KindTypeAliasDeclaration:
			put(2)
		default:
			put(0)
		}
		put(len(contract.node.TypeParameters()))
		for _, parameter := range contract.node.TypeParameters() {
			putName(parameter.Name().Text())
		}
	}
	putStrings(b.dotnetGlobalAttributes["assembly"])
	putStrings(b.dotnetGlobalAttributes["module"])
	putStrings(b.dotnetGlobalAttributes["entryPoint"])
	put(len(b.dotnetArrays))
	for i, array := range b.dotnetArrays {
		put(array.rank)
		put(array.element)
		if array.rank == 0 {
			put(array.owner)
			put(array.contract)
			put(array.member)
			args := b.dotnetTypeArguments[dotnetArray+i]
			put(len(args))
			for _, arg := range args {
				put(arg)
			}
		}
	}
	put(len(attributeTypes))
	for _, kind := range attributeTypes {
		put(kind)
	}
	for _, contract := range b.dotnetContracts {
		putStrings(b.attributeTags(contract.node))
		for _, bounds := range contract.bounds {
			put(len(bounds))
			for _, bound := range bounds {
				put(bound)
			}
		}
		put(contract.base)
		put(len(contract.parents))
		for _, parent := range contract.parents {
			put(parent)
		}
		put(len(contract.members))
		for _, member := range contract.members {
			putName(member.name)
			put(member.result)
			put(member.resultMode)
			putStrings(member.tupleNames)
			put(member.symbol)
			if member.name == ".ctor" && contract.base != 0 {
				put(member.baseCall)
				put(boolInt(member.forward != nil))
				// Mixed public/protected overloads share one ambient visibility.
				// Preserve the specific CLR constructor that supplied this signature.
				origin := 0
				if member.forward != nil && b.dotnetClasses[member.forward.Parent] < dotnetLocal {
					origin = b.dotnetImports[member.forward]
				}
				put(origin)
				put(boolInt(member.paramArray))
			}
			put(boolInt(member.static))
			put(boolInt(member.readOnly))
			put(member.access)
			if member.property {
				put(1 + boolInt(member.writable))
				putStrings(member.fieldTags)
			} else {
				switch {
				case member.body != nil && member.body.Kind == ast.KindGetAccessor:
					put(3)
				case member.body != nil && member.body.Kind == ast.KindSetAccessor:
					put(4)
				case member.event:
					put(5)
				case member.indexer:
					put(6)
				case member.operator != "":
					put(7)
					putName(member.operator)
				default:
					put(0)
				}
				if contract.node.Kind == ast.KindInterfaceDeclaration {
					putStrings(b.attributeTags(member.declaration))
					var result []string
					if annotations := b.dotnetAnnotations[member.declaration]; annotations != nil {
						result = annotations.result
					}
					putStrings(result)
				}
				put(len(member.generics))
				for i, name := range member.generics {
					putName(name)
					put(len(member.bounds[i]))
					for _, bound := range member.bounds[i] {
						put(bound)
					}
				}
				put(len(member.parameters))
				for i, p := range member.parameters {
					putName(p.name)
					put(p.kind)
					put(p.mode)
					putStrings(p.tupleNames)
					if contract.node.Kind == ast.KindInterfaceDeclaration {
						putStrings(b.attributeTags(member.declaration.Parameters()[i]))
					}
				}
			}
		}
	}
	put(len(b.dotnetAssignments) / 2)
	for _, kind := range b.dotnetAssignments {
		put(kind)
	}
	put(len(b.dotnetTypes))
	for symbol := 1; symbol <= len(b.symbols); symbol++ {
		if binding := b.dotnetTypes[symbol]; binding.kind != 0 {
			put(symbol)
			put(binding.kind)
			put(binding.mode)
			put(b.dotnetOwners[symbol])
			putStrings(b.dotnetAttributes[symbol])
			putStrings(b.dotnetReturnAttributes[symbol])
			putStrings(b.dotnetPropertyTags[symbol])
			putStrings(b.dotnetTupleNames[symbol])
			put(len(b.dotnetGenerics[symbol]))
			for i, name := range b.dotnetGenerics[symbol] {
				put(name)
				bounds := b.dotnetBounds[symbol][i]
				put(len(bounds))
				for _, bound := range bounds {
					put(bound)
				}
			}
		}
	}
	put(len(b.dotnetCalls))
	for _, call := range b.dotnetCalls {
		put(call.node)
		put(call.arrayType)
		if call.arrayType != 0 {
			put(call.arrayMember)
		}
		put(call.method)
		put(boolInt(call.direct))
		put(call.callerClass)
		put(call.delegateType)
		if call.delegateType != 0 {
			put(len(call.delegateAlternatives))
			for _, candidate := range call.delegateAlternatives {
				put(candidate)
			}
		}
		put(call.owner)
		put(call.local)
		put(len(call.arguments))
		if call.arrayType == 0 && call.method == 0 && call.local == 0 {
			putName(call.taskOperation)
		}
		for _, arg := range call.arguments {
			put(arg)
		}
		put(call.member)
		if call.member != 0 {
			put(call.line)
			put(len(call.expressions))
			for _, expression := range call.expressions {
				put(expression)
			}
		}
	}
	put(len(b.dotnetArgumentTypes) / 2)
	for _, value := range b.dotnetArgumentTypes {
		put(value)
	}
	return data.Bytes(), nil
}

func (b *irBuilder) isNumberStringArray(t *checker.Type) bool {
	if !b.c.IsArrayType(t) {
		return false
	}
	element := b.c.GetElementTypeOfArrayType(t)
	if element == nil || element.Flags()&checker.TypeFlagsUnion == 0 {
		return false
	}
	number, text := false, false
	for _, part := range element.Types() {
		switch {
		case part.Flags()&checker.TypeFlagsNumberLike != 0:
			number = true
		case part.Flags()&checker.TypeFlagsStringLike != 0:
			text = true
		default:
			return false
		}
	}
	return number && text
}
