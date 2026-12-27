package main

import (
	"os"
	"path/filepath"
	"slices"
	"strconv"
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
	"github.com/microsoft/typescript-go/internal/jsnum"
	"github.com/microsoft/typescript-go/internal/scanner"
)

// A project's tsconfig can include the declarations for editor support.
// Avoid loading a second copy from the compiler installation in that case.
func withDotnetDeclarations(files []string) []string {
	if path := filepath.ToSlash(os.Getenv("TSNET_REFERENCE_TYPES")); path != "" && !slices.Contains(files, path) {
		files = append(files, path)
	}
	for _, file := range files {
		if filepath.Base(file) == "dotnet.d.ts" {
			return files
		}
	}
	if executable, err := os.Executable(); err == nil {
		path := filepath.Join(filepath.Dir(executable), "dotnet.d.ts")
		if _, err := os.Stat(path); err == nil {
			return append(files, filepath.ToSlash(path))
		}
	}
	return files
}

type dotnetCall struct {
	taskOperation              string
	arrayType, arrayMember     int
	node, method, local, owner int
	direct                     bool
	callerClass                int
	delegateType               int
	delegateAlternatives       []int
	arguments                  []int
	member, line               int
	expressions                []int
}

// Namespace re-exports point back to the same overloads. The compiler sends
// static functions first, then the public members of each class in order.
func (b *irBuilder) prepareDotnetImports(s *session) {
	path := os.Getenv("TSNET_REFERENCE_TYPES")
	if path == "" {
		return
	}
	file := s.program.GetSourceFile(filepath.ToSlash(path))
	if file == nil {
		panic("missing generated .NET declarations")
	}
	b.dotnetImports = map[*ast.Node]int{}
	b.dotnetCallerInfo = os.Getenv("TSNET_CALLER_INFO") == "1"
	b.dotnetBindings = map[*ast.Symbol]bool{}
	b.dotnetClasses = map[*ast.Node]int{}
	b.dotnetFactories = map[*ast.Node]string{}
	b.dotnetExtensions = map[*ast.Node][]int{}
	b.dotnetProviders = map[int]string{}
	extension := func(decl *ast.Node) bool {
		if decl.Kind != ast.KindInterfaceDeclaration || len(decl.Members()) != 1 {
			return false
		}
		method := decl.Members()[0]
		for _, doc := range method.JSDoc(file) {
			tags := doc.AsJSDoc().Tags
			if tags == nil {
				continue
			}
			for _, tag := range tags.Nodes {
				if tag.Kind != ast.KindJSDocUnknownTag || tag.TagName().Text() != "tsnetExtension" {
					continue
				}
				for _, field := range strings.Fields(file.Text()[tag.TagName().End():tag.End()]) {
					id, err := strconv.Atoi(field)
					if err != nil || b.dotnetProviders[id] == "" {
						panic("invalid .NET extension declaration")
					}
					b.dotnetExtensions[method] = append(b.dotnetExtensions[method], id)
				}
				return true
			}
		}
		return false
	}
	for _, module := range file.Statements.Nodes {
		if extension(module) {
			continue
		}
		for _, decl := range module.Body().AsModuleBlock().Statements.Nodes {
			if extension(decl) {
				continue
			}
			if decl.Kind == ast.KindFunctionDeclaration {
				if tags := dotnetTags(decl, "tsnetAttribute"); len(tags) == 1 {
					b.dotnetFactories[decl] = tags[0]
					continue
				}
				b.dotnetImports[decl] = len(b.dotnetImports) + 1
				b.dotnetProviders[b.dotnetImports[decl]] = module.Name().Text()
			} else if decl.Kind == ast.KindVariableStatement {
				variable := decl.AsVariableStatement().DeclarationList.AsVariableDeclarationList().Declarations.Nodes[0]
				value := variable.Type()
				// Interface functions and constants are already bound in the owner module.
				if value != nil && value.Kind == ast.KindIntersectionType {
					value = value.AsIntersectionTypeNode().Types.Nodes[1]
				}
				if value != nil && value.Kind == ast.KindTypeLiteral {
					// Static interface accessors and bigint enum constants.
					for _, member := range value.Members() {
						b.dotnetImports[member] = len(b.dotnetImports) + 1
					}
				} else {
					b.dotnetImports[variable] = len(b.dotnetImports) + 1
				}
			} else if decl.Kind == ast.KindTypeAliasDeclaration && ast.HasModifier(decl, ast.ModifierFlagsExport) &&
				decl.Type().Kind == ast.KindIntersectionType && decl.Type().AsIntersectionTypeNode().Types.Nodes[0].Kind == ast.KindBigIntKeyword {
				b.dotnetClasses[decl] = dotnetClass + len(b.dotnetClasses) + 1
			} else if decl.Kind == ast.KindEnumDeclaration {
				b.dotnetClasses[decl] = dotnetClass + len(b.dotnetClasses) + 1
				for _, member := range decl.AsEnumDeclaration().Members.Nodes {
					b.dotnetImports[member] = len(b.dotnetImports) + 1
				}
			} else if decl.Kind == ast.KindClassDeclaration || decl.Kind == ast.KindInterfaceDeclaration && len(decl.Members()) != 0 {
				b.dotnetClasses[decl] = dotnetClass + len(b.dotnetClasses) + 1
				for _, member := range decl.Members() {
					if member.Kind == ast.KindIndexSignature || member.Kind == ast.KindMethodSignature && member.Name().Kind == ast.KindComputedPropertyName {
						continue // Index and iterator aliases have no separate CLR member.
					}
					// A placeholder constructor and a method-group conversion
					// have no corresponding constructor in the reference list.
					if syntheticConstructor(member, ast.KindNeverKeyword) || syntheticConstructor(member, ast.KindFunctionType) {
						continue
					}
					if member.Kind != ast.KindPropertyDeclaration && member.Kind != ast.KindPropertySignature {
						b.dotnetImports[member] = len(b.dotnetImports) + 1
					}
				}
			}
		}
	}
}

func (b *irBuilder) dotnetInstance(t *checker.Type, decl *ast.Node, definition int) int {
	if decl.Kind != ast.KindClassDeclaration && decl.Kind != ast.KindInterfaceDeclaration && decl.Kind != ast.KindTypeAliasDeclaration || len(decl.TypeParameters()) == 0 {
		return definition
	}
	if decl.Kind != ast.KindTypeAliasDeclaration && t.ObjectFlags()&checker.ObjectFlagsReference == 0 {
		return 0
	}
	if id, found := b.dotnetInstances[t]; found {
		if id == 0 {
			panic("recursive CLR generic argument")
		}
		return id
	}
	if b.dotnetInstances == nil {
		b.dotnetInstances = map[*checker.Type]int{}
		b.dotnetTypeArguments = map[int][]int{}
	}
	b.dotnetInstances[t] = 0
	var args []*checker.Type
	if decl.Kind == ast.KindTypeAliasDeclaration {
		args = t.Alias().TypeArguments()
	} else {
		args = b.c.GetTypeArguments(t)
	}
	// The checker can append a synthetic 'this' argument in an implements clause.
	if arity := len(decl.TypeParameters()); len(args) == arity+1 {
		args = args[:arity]
	}
	if len(args) != len(decl.TypeParameters()) {
		panic("incorrect CLR type argument count")
	}
	kinds := make([]int, len(args))
	instance := dotnetArrayType{element: definition}
	for i, arg := range args {
		original := arg
		arg = nonNullClass(arg)
		kinds[i] = numericAlias(arg.Alias().Symbol())
		if kinds[i] == 0 {
			kinds[i] = b.clrGenericArgument(arg)
		}
		if kinds[i] == 0 {
			panic("unsupported CLR type argument")
		}
		if original != arg {
			kinds[i] |= dotnetNullableArgument
		}
		// !0 and !!0 may occur in the same signature with different constraints.
		if kinds[i] >= dotnetGeneric && kinds[i] < dotnetClass {
			for _, parameter := range arg.Symbol().Declarations {
				parent := parameter.Parent
				switch parent.Kind {
				case ast.KindInterfaceDeclaration, ast.KindClassDeclaration, ast.KindTypeAliasDeclaration:
					instance.contract = b.dotnetClasses[parent]
				case ast.KindMethodSignature, ast.KindMethodDeclaration:
					instance.member = b.dotnetImports[parent]
				case ast.KindFunctionDeclaration:
					instance.owner = b.symbol(parent.Name())
				}
			}
		}
	}
	id := dotnetArray + len(b.dotnetArrays)
	b.dotnetArrays = append(b.dotnetArrays, instance)
	b.dotnetTypeArguments[id] = kinds
	b.dotnetInstances[t] = id
	return id
}

// Tuple names annotate the signature, not the constructed CLR type.
func (b *irBuilder) namedTuple(t *checker.Type) (*checker.Type, *checker.Type) {
	if t == nil || t.Flags()&checker.TypeFlagsIntersection == 0 || len(t.Types()) != 2 {
		return nil, nil
	}
	for i, part := range t.Types() {
		if part.Symbol() == nil || part.Symbol().Name != "TupleNames" || part.ObjectFlags()&checker.ObjectFlagsReference == 0 {
			continue
		}
		for _, decl := range part.Symbol().Declarations {
			if decl.Kind == ast.KindInterfaceDeclaration && decl.Parent.Kind == ast.KindModuleBlock &&
				decl.Parent.Parent.Kind == ast.KindModuleDeclaration && decl.Parent.Parent.Name().Text() == "dotnet" {
				return t.Types()[1-i], b.c.GetTypeArguments(part)[0]
			}
		}
	}
	return nil, nil
}

func (b *irBuilder) dotnetClassType(t *checker.Type) int {
	if tuple, _ := b.namedTuple(t); tuple != nil {
		t = tuple
	}
	if t != nil && t.Alias().Symbol() != nil {
		for _, decl := range t.Alias().Symbol().Declarations {
			if id := b.dotnetClasses[decl]; id != 0 {
				return b.dotnetInstance(t, decl, id)
			}
		}
	}
	if t != nil && t.Symbol() != nil {
		for _, decl := range t.Symbol().Declarations {
			if decl.Kind == ast.KindEnumMember {
				decl = decl.Parent
			}
			if id := b.dotnetClasses[decl]; id != 0 {
				return b.dotnetInstance(t, decl, id)
			}
		}
	}
	return 0
}

// An import granting receiver syntax may have no runtime uses of its own.
func importsExtension(file *ast.SourceFile, provider string, name string) bool {
	for _, statement := range file.Statements.Nodes {
		if statement.Kind != ast.KindImportDeclaration {
			continue
		}
		clause := statement.AsImportDeclaration().ImportClause
		if clause == nil || clause.IsTypeOnly() {
			continue
		}
		module := statement.ModuleSpecifier().Text()
		member := name
		if module != provider {
			split := strings.LastIndexByte(provider, '.')
			if split < 0 || provider[:split] != module {
				continue
			}
			member = provider[split+1:]
		}
		bindings := clause.AsImportClause().NamedBindings
		if bindings == nil {
			continue
		}
		if bindings.Kind == ast.KindNamespaceImport {
			return true
		}
		for _, binding := range bindings.Elements() {
			imported := binding.AsImportSpecifier().PropertyNameOrName().Text()
			if !binding.IsTypeOnly() && (imported == member || module != provider && imported == "$"+member) {
				return true
			}
		}
	}
	return false
}

// Two interfaces may contribute the same extension signature to a class.
// The checker has already picked an overload, but only file imports determine
// which static method with that signature is available.
func (b *irBuilder) extensionCandidates(target, selected *ast.Node) []int {
	ids := b.dotnetExtensions[selected]
	if len(ids) == 0 || target.Kind != ast.KindPropertyAccessExpression {
		return ids
	}
	receiver := b.c.GetTypeAtLocation(target.Expression())
	for _, signature := range b.c.GetSignaturesOfType(b.c.GetTypeAtLocation(target), checker.SignatureKindCall) {
		other := signature.Declaration()
		if other == selected || len(b.dotnetExtensions[other]) == 0 ||
			len(other.Parameters()) != len(selected.Parameters()) || len(other.TypeParameters()) != len(selected.TypeParameters()) ||
			b.c.GetTypeFromTypeNode(other.Type()) != b.c.GetTypeFromTypeNode(selected.Type()) ||
			!b.c.IsTypeAssignableTo(receiver, b.c.GetTypeFromTypeNode(other.Parameters()[0].Type())) {
			continue
		}
		if slices.EqualFunc(other.Parameters()[1:], selected.Parameters()[1:], func(left, right *ast.Node) bool {
			return b.c.GetTypeFromTypeNode(left.Type()) == b.c.GetTypeFromTypeNode(right.Type())
		}) {
			ids = append(slices.Clone(ids), b.dotnetExtensions[other]...)
		}
	}
	return ids
}

func (b *irBuilder) dotnetBaseConstructor(n *ast.Node) int {
	id := b.baseDefinition(b.dotnetContract(b.dotnetClasses[b.dotnetBodyClass]))
	if id < dotnetLocal {
		sig := b.c.GetResolvedSignature(n)
		if sig == nil || sig.Declaration() == nil {
			panic("missing CLR base constructor")
		}
		decl := sig.Declaration()
		if decl.Kind != ast.KindConstructor || b.dotnetClasses[decl.Parent] != id || b.dotnetImports[decl] == 0 {
			panic("CLR base constructor is not accessible")
		}
		return b.emitDotnetCall(n, dotnetCall{method: b.dotnetImports[decl]}, n.Expression(), n.AsCallExpression().Arguments.Nodes)
	}
	base := b.dotnetContract(id)
	ctor := base.members[base.ctor]
	if ctor.access == 1 {
		panic("private CLR base constructor")
	}
	method := b.dotnetConstructorMethod(base, b.c.GetResolvedSignature(n).Declaration())
	return b.emitDotnetCall(n, dotnetCall{method: method}, n.Expression(), n.AsCallExpression().Arguments.Nodes)
}

func syntheticConstructor(member *ast.Node, kind ast.Kind) bool {
	return member.Kind == ast.KindConstructor && len(member.Parameters()) == 1 &&
		member.Parameters()[0].Type() != nil && member.Parameters()[0].Type().Kind == kind
}

func (b *irBuilder) explicitDotnetArgument(argument *ast.Node) int {
	if kind := b.numericAnnotation(argument); kind != 0 {
		return kind
	}
	kind := b.clrGenericArgument(b.c.GetTypeFromTypeNode(argument))
	if kind == 0 {
		panic("CLR generic arguments require a supported scalar, array or imported class")
	}
	return kind
}

// A CLR lambda is a method target. No JS function value is created.
func (b *irBuilder) dotnetLambda(n *ast.Node) int {
	if len(n.TypeParameters()) != 0 || ast.HasModifier(n, ast.ModifierFlagsAsync) {
		panic("CLR delegate requires a synchronous non-generic lambda")
	}
	for _, parameter := range n.Parameters() {
		p := parameter.AsParameterDeclaration()
		if parameter.Name().Kind != ast.KindIdentifier || p.Initializer != nil || p.QuestionToken != nil || p.DotDotDotToken != nil {
			panic("expected required CLR lambda parameters")
		}
	}
	kind := func(node *ast.Node, checked *checker.Type) int {
		if node.Type() != nil {
			return b.contractType(node.Type())
		}
		if checked.Flags()&checker.TypeFlagsVoid != 0 {
			return dotnetVoid
		}
		if alias := numericAlias(checked.Alias().Symbol()); alias != 0 {
			return alias
		}
		if id := b.clrGenericArgument(checked); id != 0 {
			return id
		}
		panic("unsupported CLR lambda type")
	}
	typ := b.functionResultType(n)
	function := b.node(19, n, "lambda")
	name := b.text("lambda")
	b.symbols = append(b.symbols, irSymbol{name: name, typ: typ, function: function})
	symbol := len(b.symbols)
	b.nodes[function-1].symbol = symbol
	b.nodes[function-1].name = name
	b.nodes[function-1].typ = typ
	b.nodes[function-1].next = b.functions
	b.functions = function
	b.lowerFunctionParts(n, function)
	b.recordDotnetCaptureTypes(n)
	result := b.c.GetReturnTypeOfSignature(b.c.GetSignatureFromDeclaration(n))
	if n.Type() == nil {
		if context := b.c.GetContextualType(n, checker.ContextFlagsNone); context != nil {
			if signatures := b.c.GetSignaturesOfType(context, checker.SignatureKindCall); len(signatures) == 1 {
				result = b.c.GetReturnTypeOfSignature(signatures[0])
			}
		}
	}
	b.dotnetTypes[symbol] = dotnetBindingType{kind: kind(n, result)}
	for _, p := range n.Parameters() {
		b.dotnetTypes[b.symbol(p.Name())] = dotnetBindingType{kind: kind(p, b.c.GetTypeAtLocation(p.Name()))}
	}
	return symbol
}

// The ordinary frontend representation combines number and number | undefined.
// Only attach a definite scalar signature when the declaration itself has one.
func (b *irBuilder) recordDotnetCaptureTypes(lambda *ast.Node) {
	var visit func(*ast.Node) bool
	visit = func(n *ast.Node) bool {
		if ast.IsFunctionLike(n) || ast.IsTypeNode(n) {
			return false
		}
		if n.Kind != ast.KindIdentifier {
			return n.ForEachChild(visit)
		}
		symbol := b.c.GetSymbolAtLocation(n)
		id := b.symbolIDs[symbol]
		if id <= 0 || b.dotnetTypes[id].kind != 0 || len(symbol.Declarations) != 1 {
			return false
		}
		decl := symbol.ValueDeclaration
		if decl == nil || decl.Kind != ast.KindVariableDeclaration || decl.Pos() >= lambda.Pos() {
			return false
		}
		for parent := decl.Parent; parent != nil; parent = parent.Parent {
			if !ast.IsFunctionLike(parent) {
				continue
			}
			t := b.c.GetTypeOfSymbol(symbol)
			if t.Flags()&(checker.TypeFlagsNumberLike|checker.TypeFlagsStringLike|checker.TypeFlagsBooleanLike) != 0 {
				b.dotnetTypes[id] = dotnetBindingType{kind: b.clrArgument(t)}
			}
			break
		}
		return false
	}
	visit(lambda.Body())
}

// Delegate construction binds a method to a receiver. Evaluating the method
// expression as a JS property read would lose both its signature and target.
func (b *irBuilder) bindDotnetDelegate(n, ctor *ast.Node) int {
	args := n.AsNewExpression().Arguments
	if !b.directDotnetName(n.Expression(), ctor.Parent) || args == nil || len(args.Nodes) != 1 {
		panic("construct a CLR delegate with one method")
	}
	target := ast.SkipParentheses(args.Nodes[0])
	if target.Kind == ast.KindArrowFunction {
		call := dotnetCall{local: b.dotnetLambda(target), delegateType: b.dotnetClassType(b.c.GetTypeAtLocation(n))}
		id := b.dotnetCallNode(n, "(", call)
		b.nodes[id-1].typ = b.typ(b.c.GetTypeAtLocation(n))
		return id
	}
	signatures := b.c.GetSignaturesOfType(b.c.GetTypeAtLocation(target), checker.SignatureKindCall)
	call := dotnetCall{delegateType: b.dotnetClassType(b.c.GetTypeAtLocation(n))}
	if target.Kind == ast.KindExpressionWithTypeArguments {
		for _, argument := range target.TypeArguments() {
			call.arguments = append(call.arguments, b.explicitDotnetArgument(argument))
		}
		target = ast.SkipParentheses(target.Expression())
	}
	// Keep the checker's candidate set. Inherited static overloads may
	// belong to different owners, and numeric aliases can look identical.
	var decl *ast.Node
	for _, signature := range signatures {
		candidate := signature.Declaration()
		if candidate == nil || len(candidate.TypeParameters()) != len(call.arguments) {
			continue
		}
		method := b.dotnetImports[candidate]
		if method == 0 && len(signatures) != 1 {
			continue
		}
		if decl == nil {
			decl, call.method = candidate, method
		} else if decl.Kind == candidate.Kind && method != call.method {
			call.delegateAlternatives = append(call.delegateAlternatives, method)
		}
	}
	if decl == nil {
		panic("expected a CLR method with matching type arguments for delegate construction")
	}
	var receiver *ast.Node
	switch decl.Kind {
	case ast.KindMethodDeclaration, ast.KindMethodSignature:
		if call.method == 0 || target.Kind != ast.KindPropertyAccessExpression || target.Expression().Kind == ast.KindSuperKeyword {
			panic("bind a CLR method directly to its receiver")
		}
		b.checkDotnetAccess(decl, decl.Parent, target)
		if ast.HasModifier(decl, ast.ModifierFlagsStatic) {
			if !b.directDotnetName(target.Expression(), decl.Parent) {
				panic("bind a static method through its declaring class")
			}
		} else {
			receiver = target.Expression()
			call.owner = b.dotnetReceiverType(receiver)
		}
	case ast.KindFunctionDeclaration:
		if target.Kind != ast.KindIdentifier && target.Kind != ast.KindPropertyAccessExpression {
			panic("bind a CLR function by name")
		}
		if call.method == 0 {
			if _, ok := b.dotnetExports[decl]; !ok || !b.directDotnetName(target, decl) {
				panic("expected an @dotnet function for delegate construction")
			}
			call.local = b.symbol(decl.Name())
		} else {
			root := target
			for root.Kind == ast.KindPropertyAccessExpression {
				root = root.Expression()
			}
			if root.Kind != ast.KindIdentifier || !b.dotnetBindings[b.c.GetSymbolAtLocation(root)] {
				panic("bind a static method through its import")
			}
		}
	default:
		panic("expected a CLR method for delegate construction")
	}
	id := b.dotnetCallNode(n, "(", call)
	if receiver != nil {
		b.nodes[id-1].children = b.lower(receiver)
	}
	b.nodes[id-1].typ = b.typ(b.c.GetTypeAtLocation(n))
	return id
}

func (b *irBuilder) lowerDotnetCall(n *ast.Node) int {
	if n.Kind == ast.KindNewExpression && len(b.dotnetContracts) != 0 {
		if t := b.c.GetTypeAtLocation(n); t != nil && t.Symbol() != nil {
			for _, decl := range t.Symbol().Declarations {
				if decl.Kind == ast.KindClassDeclaration && b.dotnetClasses[decl] >= dotnetLocal && b.dotnetImports[decl] != 0 {
					if !b.directDotnetName(n.Expression(), decl) {
						panic("construct a CLR class using its declared name")
					}
					var args []*ast.Node
					if list := n.AsNewExpression().Arguments; list != nil {
						args = list.Nodes
					}
					contract := b.dotnetContract(b.dotnetClasses[decl])
					method := b.dotnetConstructorMethod(contract, b.c.GetResolvedSignature(n).Declaration())
					return b.emitDotnetCall(n, dotnetCall{method: method}, nil, args)
				}
			}
		}
	}
	signature := b.c.GetResolvedSignature(n)
	if signature == nil || signature.Declaration() == nil {
		return 0
	}
	decl := signature.Declaration()
	if b.dotnetFactories[decl] != "" || dotnetHelper(decl, "attribute") {
		panic("CLR attributes require a decorator or top-level attribute directive")
	}
	if target := n.Expression(); target.Kind == ast.KindPropertyAccessExpression && target.Name().Text() == "then" {
		if property := b.c.GetSymbolAtLocation(target.Name()); property != nil {
			for _, member := range property.Declarations {
				if b.dotnetClasses[member.Parent] != 0 && len(dotnetTags(member, "tsnetAwait")) != 0 {
					panic("Use await on a CLR task instead of calling its TypeScript then signature")
				}
			}
		}
	}
	if decl.Kind == ast.KindFunctionType && decl.Parent.Kind == ast.KindPropertyDeclaration &&
		b.dotnetClasses[decl.Parent.Parent] != 0 && len(dotnetTags(decl.Parent, "tsnetAwait")) != 0 {
		panic("Use await on a CLR task instead of calling its TypeScript then signature")
	}
	if n.Kind == ast.KindCallExpression && decl.Kind == ast.KindFunctionType && b.dotnetImports[decl] != 0 {
		return b.emitDotnetCall(n, dotnetCall{method: b.dotnetImports[decl]}, n.Expression(), n.AsCallExpression().Arguments.Nodes)
	}
	if n.Kind == ast.KindNewExpression && syntheticConstructor(decl, ast.KindFunctionType) && b.dotnetClasses[decl.Parent] != 0 {
		return b.bindDotnetDelegate(n, decl)
	}
	if decl.Kind == ast.KindMethodSignature && decl.Parent.Kind == ast.KindInterfaceDeclaration &&
		decl.Parent.Name().Text() == "RectangularArray" && decl.Parent.Parent.Kind == ast.KindModuleBlock &&
		decl.Parent.Parent.Parent.Kind == ast.KindModuleDeclaration && decl.Parent.Parent.Parent.Name().Text() == "dotnet" {
		target := n.Expression()
		if target.Kind != ast.KindPropertyAccessExpression {
			panic("CLR array methods must be called directly")
		}
		receiver := target.Expression()
		array := b.vectorType(b.c.GetTypeAtLocation(receiver), 0)
		if array < dotnetArray || b.dotnetArrays[array-dotnetArray].rank < 2 {
			panic("unsupported CLR rectangular array")
		}
		return b.emitDotnetCall(n, dotnetCall{arrayType: array, arrayMember: b.text(decl.Name().Text())},
			receiver, n.AsCallExpression().Arguments.Nodes)
	}
	call := dotnetCall{method: b.dotnetImports[decl]}
	if call.method != 0 {
		b.checkDotnetAccess(decl, decl.Parent, n.Expression())
	}
	extensions := b.extensionCandidates(n.Expression(), decl)
	if len(extensions) != 0 {
		for _, id := range extensions {
			if importsExtension(ast.GetSourceFileOfNode(n), b.dotnetProviders[id], decl.Name().Text()) {
				if call.method != 0 && call.method != id {
					panic("ambiguous .NET extension method: use a static call")
				}
				call.method = id
			}
		}
		if call.method == 0 {
			panic("import the .NET extension method or its declaring class: " + decl.Name().Text())
		}
	}
	target := n.Expression()
	var receiver *ast.Node
	if call.method == 0 {
		if _, ok := b.dotnetExports[decl]; !ok || len(decl.TypeParameters()) == 0 || target.Kind != ast.KindIdentifier {
			return 0
		}
		symbol := b.c.GetSymbolAtLocation(target)
		if symbol == nil {
			return 0
		}
		if symbol.Flags&ast.SymbolFlagsAlias != 0 {
			symbol = b.c.GetAliasedSymbol(symbol)
		}
		if symbol == nil || symbol.Flags&ast.SymbolFlagsFunction == 0 {
			return 0
		}
		call.local = b.symbol(decl.Name())
	} else if decl.Kind == ast.KindConstructor && b.dotnetClasses[decl.Parent] >= dotnetLocal {
		if !b.directDotnetName(target, decl.Parent) {
			panic("construct a CLR class using its declared name")
		}
	} else if decl.Kind == ast.KindMethodDeclaration || decl.Kind == ast.KindMethodSignature {
		if target.Kind != ast.KindPropertyAccessExpression {
			panic("imported .NET methods must be called directly")
		}
		if ast.HasModifier(decl, ast.ModifierFlagsStatic) && b.dotnetClasses[decl.Parent] >= dotnetLocal {
			if !b.directDotnetName(target.Expression(), decl.Parent) {
				panic("call static CLR methods through the declaring class")
			}
		} else {
			receiver = target.Expression()
		}
	} else {
		root := target
		for root.Kind == ast.KindPropertyAccessExpression {
			root = root.Expression()
		}
		if root.Kind != ast.KindIdentifier || !b.dotnetBindings[b.c.GetSymbolAtLocation(root)] {
			return 0
		}
	}
	for i, t := range decl.TypeParameters() {
		kind := 0
		if args := n.TypeArguments(); i < len(args) {
			kind = b.explicitDotnetArgument(args[i])
		} else {
			parameters := decl.Parameters()
			if len(extensions) != 0 {
				kind = b.inferClrArgument(parameters[0].Type(), b.c.GetTypeAtLocation(receiver), t.Name().Text())
				parameters = parameters[1:] // TypeScript keeps 'this' outside the ordinary argument list.
			}
			for j, p := range parameters {
				if kind != 0 {
					break
				}
				kind = b.inferClrArgument(p.Type(), b.c.GetTypeOfSymbol(signature.Parameters()[j]), t.Name().Text())
			}
		}
		if kind == 0 {
			panic("CLR generic arguments require a supported scalar, array or imported class")
		}
		call.arguments = append(call.arguments, kind)
	}
	var args []*ast.Node
	if n.Kind == ast.KindCallExpression {
		args = n.AsCallExpression().Arguments.Nodes
	} else if list := n.AsNewExpression().Arguments; list != nil {
		args = list.Nodes
	}
	if b.dotnetCallerInfo && call.method != 0 {
		file := ast.GetSourceFileOfNode(n)
		start := scanner.SkipTrivia(file.Text(), n.Pos())
		call.line = strings.Count(file.Text()[:start], "\n") + 1
		caller := "<Main>$"
		for parent := n.Parent; parent != nil; parent = parent.Parent {
			if parent.Kind == ast.KindConstructor {
				caller = ".ctor"
				break
			}
			if ast.IsFunctionLike(parent) && parent.Name() != nil && parent.Name().Kind == ast.KindIdentifier {
				caller = parent.Name().Text()
				break
			}
		}
		call.member = b.text(caller)
		if len(extensions) != 0 {
			call.expressions = append(call.expressions, b.text(scanner.GetSourceTextOfNodeFromSourceFile(file, receiver, false)))
		}
		for _, arg := range args {
			call.expressions = append(call.expressions, b.text(scanner.GetSourceTextOfNodeFromSourceFile(file, arg, false)))
		}
	}
	return b.emitDotnetCall(n, call, receiver, args)
}

func (b *irBuilder) directDotnetName(expression, declaration *ast.Node) bool {
	root := expression
	for root.Kind == ast.KindPropertyAccessExpression {
		root = root.Expression()
	}
	if root.Kind != ast.KindIdentifier {
		return false
	}
	target := b.c.GetSymbolAtLocation(expression)
	if target != nil && target.Flags&ast.SymbolFlagsAlias != 0 {
		target = b.c.GetAliasedSymbol(target)
	}
	return target != nil && target.ValueDeclaration == declaration
}

func dotnetNamedAccess(n *ast.Node) bool {
	return n.Kind == ast.KindPropertyAccessExpression || n.Kind == ast.KindElementAccessExpression &&
		n.AsElementAccessExpression().ArgumentExpression.Kind == ast.KindStringLiteral
}

func (b *irBuilder) checkDotnetAccess(decl, class, access *ast.Node) {
	if b.dotnetBodyClass != nil && ast.HasModifier(decl, ast.ModifierFlagsProtected) && dotnetNamedAccess(access) &&
		(access.Expression().Kind == ast.KindThisKeyword || access.Expression().Kind == ast.KindSuperKeyword) {
		for id := b.dotnetClasses[b.dotnetBodyClass]; id >= dotnetLocal; {
			if id == b.dotnetClasses[class] {
				return
			}
			id = b.baseDefinition(b.dotnetContract(id))
		}
	}
	if b.dotnetClasses[class] >= dotnetLocal && b.dotnetBodyClass != class &&
		ast.HasModifier(decl, ast.ModifierFlagsPrivate|ast.ModifierFlagsProtected) {
		panic("nonpublic CLR member can only be used in the declaring class body")
	}
}

func (b *irBuilder) dotnetAccessor(property *ast.Node, kind ast.Kind) (int, *ast.Node) {
	name := property.Name()
	if property.Kind == ast.KindElementAccessExpression {
		name = property.AsElementAccessExpression().ArgumentExpression
	}
	symbol := b.c.GetSymbolAtLocation(name)
	if symbol == nil {
		return 0, nil
	}
	for _, decl := range symbol.Declarations {
		method := b.dotnetImports[decl]
		if method == 0 {
			continue
		}
		parent := decl.Parent
		if decl.Kind == ast.KindParameter {
			parent = parent.Parent
		}
		if (decl.Kind == ast.KindPropertySignature || decl.Kind == ast.KindPropertyDeclaration || decl.Kind == ast.KindParameter) && b.dotnetClasses[parent] >= dotnetLocal {
			b.checkDotnetAccess(decl, parent, property)
			if kind == ast.KindSetAccessor {
				if ast.HasModifier(decl, ast.ModifierFlagsReadonly) && (property.Expression().Kind != ast.KindThisKeyword ||
					b.dotnetConstructor != parent) {
					panic("cannot write to a readonly CLR property")
				}
				method++
			}
			if ast.HasModifier(decl, ast.ModifierFlagsStatic) {
				if !b.directDotnetName(property.Expression(), parent) {
					panic("access static CLR fields through the declaring class")
				}
				return method, nil
			}
			return method, property.Expression()
		}
		literal := decl.Kind == ast.KindVariableDeclaration || decl.Kind == ast.KindEnumMember || decl.Kind == ast.KindPropertySignature
		if decl.Kind == kind || literal && kind == ast.KindGetAccessor {
			b.checkDotnetAccess(decl, parent, property)
			if literal || parent.Kind == ast.KindTypeLiteral || ast.HasModifier(decl, ast.ModifierFlagsStatic) {
				if ast.HasModifier(decl, ast.ModifierFlagsStatic) && b.dotnetClasses[decl.Parent] >= dotnetLocal {
					if !b.directDotnetName(property.Expression(), decl.Parent) {
						panic("access static CLR properties through the declaring class")
					}
					return method, nil
				}
				if decl.Kind == ast.KindEnumMember && b.dotnetClasses[decl.Parent] >= dotnetLocal {
					if !b.directDotnetName(property.Expression(), decl.Parent) {
						panic("use the @dotnet enum name to read a member")
					}
					return method, nil
				}
				root := property.Expression()
				for root.Kind == ast.KindPropertyAccessExpression {
					root = root.Expression()
				}
				if root.Kind != ast.KindIdentifier || !b.dotnetBindings[b.c.GetSymbolAtLocation(root)] {
					panic("static .NET members must be accessed through the imported type")
				}
				return method, nil
			}
			return method, property.Expression()
		}
		if decl.Kind == ast.KindMethodDeclaration || decl.Kind == ast.KindMethodSignature {
			panic("imported .NET methods must be called directly")
		}
	}
	return 0, nil
}

func (b *irBuilder) dotnetIndexer(n *ast.Node, write bool) int {
	if len(b.dotnetClasses) == 0 || n.Kind != ast.KindElementAccessExpression {
		return 0
	}
	expr := n.AsElementAccessExpression()
	receiver := b.c.GetTypeAtLocation(expr.Expression)
	if b.dotnetClassType(receiver) == 0 && (receiver.Flags()&checker.TypeFlagsTypeParameter == 0 || b.clrArgument(receiver) == 0) {
		return 0
	}
	argument := b.c.GetTypeAtLocation(expr.ArgumentExpression)
	if !numericType(argument) {
		return 0
	}
	var index *checker.IndexInfo
	for _, candidate := range b.c.GetIndexInfosOfType(receiver) {
		if numericType(candidate.KeyType()) && b.c.IsTypeAssignableTo(argument, candidate.KeyType()) {
			if index != nil {
				panic("ambiguous CLR indexer result: specify an explicit numeric key type or call get_Item")
			}
			index = candidate
		}
	}
	if index == nil || index.Declaration() == nil || b.dotnetClasses[index.Declaration().Parent] == 0 {
		return 0
	}
	if expr.QuestionDotToken != nil || write && index.IsReadonly() {
		b.unsupported(n)
	}
	name, count := "get_Item", 1
	if write {
		name, count = "set_Item", 2
	}
	for _, member := range index.Declaration().Parent.Members() {
		if member.Kind != ast.KindMethodDeclaration && member.Kind != ast.KindMethodSignature ||
			member.Name().Text() != name || len(member.Parameters()) != count {
			continue
		}
		key := b.c.GetTypeFromTypeNode(member.Parameters()[0].Type())
		if numericType(key) && b.c.IsTypeAssignableTo(argument, key) {
			return b.dotnetImports[member]
		}
	}
	return 0
}

// The assignment owns the setter. Its left operand supplies the getter and
// receiver, which the emitter must evaluate only once.
func (b *irBuilder) lowerUpdateTarget(id int, target *ast.Node) int {
	target = ast.SkipOuterExpressions(target, ast.OEKParentheses|ast.OEKAssertions)
	if setter := b.dotnetIndexer(target, true); setter != 0 {
		b.dotnetCalls = append(b.dotnetCalls, dotnetCall{node: id, method: setter, direct: target.Expression().Kind == ast.KindSuperKeyword, owner: b.dotnetReceiverType(target.Expression())})
	}
	if len(b.dotnetClasses) != 0 && dotnetNamedAccess(target) {
		if setter, _ := b.dotnetAccessor(target, ast.KindSetAccessor); setter != 0 {
			b.dotnetCalls = append(b.dotnetCalls, dotnetCall{node: id, method: setter, direct: target.Expression().Kind == ast.KindSuperKeyword, owner: b.dotnetReceiverType(target.Expression())})
		}
	}
	return b.lower(target)
}

func (b *irBuilder) dotnetReceiverType(receiver *ast.Node) int {
	if receiver != nil {
		if receiver.Kind == ast.KindSuperKeyword && b.dotnetBodyClass != nil {
			return b.dotnetContract(b.dotnetClasses[b.dotnetBodyClass]).base
		}
		if receiver.Kind == ast.KindThisKeyword && b.dotnetTypes[b.thisSymbol].kind >= dotnetLocal {
			return b.dotnetTypes[b.thisSymbol].kind
		}
		t := b.c.GetTypeAtLocation(receiver)
		if t != nil && t.Flags()&checker.TypeFlagsTypeParameter != 0 {
			return b.clrArgument(t)
		}
		return b.dotnetClassType(t)
	}
	return 0
}

func (b *irBuilder) dotnetCallNode(n *ast.Node, token string, call dotnetCall) int {
	call.node = b.node(6, n, token)
	b.dotnetCalls = append(b.dotnetCalls, call)
	helper := b.node(66, n, "__dotnet")
	b.nodes[helper-1].typ = b.typ(b.c.GetAnyType())
	b.nodes[call.node-1].left = helper
	return call.node
}

func (b *irBuilder) emitDotnetCall(n *ast.Node, call dotnetCall, receiver *ast.Node, args []*ast.Node) int {
	token := "("
	if n.Kind == ast.KindBinaryExpression && n.AsBinaryExpression().OperatorToken.Kind == ast.KindEqualsToken {
		token = "="
	}
	if n.Kind == ast.KindNewExpression {
		call.owner = b.dotnetReceiverType(n)
	} else {
		call.owner = b.dotnetReceiverType(receiver)
	}
	call.direct = receiver != nil && receiver.Kind == ast.KindSuperKeyword
	call.node = b.dotnetCallNode(n, token, call)
	if receiver != nil {
		args = append([]*ast.Node{receiver}, args...)
	}
	children := b.list(args)
	b.nodes[call.node-1].children = children
	b.nodes[call.node-1].typ = b.typ(b.c.GetTypeAtLocation(n))
	return call.node
}

func (b *irBuilder) inferClrArgument(formal *ast.Node, actual *checker.Type, parameter string) int {
	for formal != nil && actual != nil {
		switch formal.Kind {
		case ast.KindArrayType:
			formal = formal.AsArrayTypeNode().ElementType
			actual = b.c.GetElementTypeOfArrayType(actual)
		case ast.KindTypeReference:
			name := formal.AsTypeReferenceNode().TypeName
			if name.Kind == ast.KindIdentifier && name.Text() == parameter {
				if kind := numericAlias(actual.Alias().Symbol()); kind != 0 {
					return kind
				}
				return b.clrGenericArgument(actual)
			}
			fallthrough
		case ast.KindImportType:
			if len(formal.TypeArguments()) == 0 || actual.ObjectFlags()&checker.ObjectFlagsReference == 0 {
				return 0
			}
			args := b.c.GetTypeArguments(actual)
			for i, argument := range formal.TypeArguments() {
				if i >= len(args) {
					break
				}
				if kind := b.inferClrArgument(argument, args[i], parameter); kind != 0 {
					return kind
				}
			}
			return 0
		default:
			return 0
		}
	}
	return 0
}

func (b *irBuilder) clrGenericArgument(t *checker.Type) int {
	if array := b.vectorType(t, 0); array != 0 {
		return array
	}
	return b.clrArgument(t)
}

func (b *irBuilder) clrArgument(t *checker.Type) int {
	if id := b.dotnetClassType(t); id != 0 {
		return id
	}
	switch {
	case t.Flags()&checker.TypeFlagsTypeParameter != 0 && t.Symbol() != nil:
		for _, decl := range t.Symbol().Declarations {
			if (decl.Parent.Kind == ast.KindInterfaceDeclaration || decl.Parent.Kind == ast.KindClassDeclaration || decl.Parent.Kind == ast.KindTypeAliasDeclaration) && b.dotnetClasses[decl.Parent] >= dotnetLocal {
				for i, parameter := range decl.Parent.TypeParameters() {
					if parameter == decl {
						return dotnetTypeSlot + i
					}
				}
			}
			if _, ok := b.dotnetExports[decl.Parent]; ok {
				for i, p := range decl.Parent.TypeParameters() {
					if decl == p {
						return dotnetGeneric + i
					}
				}
			}
		}
	case numericType(t):
		return dotnetDouble
	case t.Flags()&checker.TypeFlagsBooleanLike != 0:
		return dotnetBoolean
	case t.Flags()&checker.TypeFlagsStringLike != 0:
		return dotnetString
	case t.Flags()&checker.TypeFlagsUnion != 0:
		kind := b.clrArgument(t.Types()[0])
		for _, part := range t.Types()[1:] {
			if b.clrArgument(part) != kind {
				return 0
			}
		}
		return kind
	}
	return 0
}

const (
	dotnetInt      = 1
	dotnetDouble   = 2
	dotnetBoolean  = 3
	dotnetString   = 4
	dotnetVoid     = 5
	dotnetByte     = 6
	dotnetSByte    = 7
	dotnetShort    = 8
	dotnetUShort   = 9
	dotnetChar     = 10
	dotnetFloat    = 11
	dotnetUInt     = 12
	dotnetLong     = 13
	dotnetULong    = 14
	dotnetNInt     = 15
	dotnetNUInt    = 16
	dotnetRef      = 1
	dotnetIn       = 2
	dotnetOut      = 3
	dotnetPointer  = 4
	dotnetNullable = 5
	dotnetGeneric  = 32
	dotnetTypeSlot = 1 << 15
	dotnetClass    = 1 << 16
	dotnetLocal    = 1 << 23
	dotnetArray    = 1 << 24
	// Only serialized array elements and generic arguments carry this bit.
	// The CLR type identity ignores it, but each signature keeps its annotation.
	dotnetNullableArgument = 1 << 29
)

type dotnetArrayType struct{ rank, element, owner, contract, member int }

// Resolve the element first so every array entry only refers to earlier types.
func (b *irBuilder) arrayTypeID(rank, element int) int {
	array := dotnetArrayType{rank: rank, element: element}
	if id := b.dotnetArrayIDs[array]; id != 0 {
		return id
	}
	if b.dotnetArrayIDs == nil {
		b.dotnetArrayIDs = map[dotnetArrayType]int{}
	}
	id := dotnetArray + len(b.dotnetArrays)
	b.dotnetArrays = append(b.dotnetArrays, array)
	b.dotnetArrayIDs[array] = id
	return id
}

func (b *irBuilder) vectorType(t *checker.Type, depth int) int {
	if t == nil || t.ObjectFlags()&checker.ObjectFlagsReference == 0 || t.Symbol() == nil {
		return 0
	}
	for _, decl := range t.Symbol().Declarations {
		if decl.Kind != ast.KindInterfaceDeclaration || (decl.Name().Text() != "Vector" && decl.Name().Text() != "RectangularArray") ||
			decl.Parent.Kind != ast.KindModuleBlock || decl.Parent.Parent.Kind != ast.KindModuleDeclaration ||
			decl.Parent.Parent.Name().Text() != "dotnet" {
			continue
		}
		args := b.c.GetTypeArguments(t)
		if len(args) < 2 {
			return 0
		}
		if depth >= 127 {
			panic("recursive or excessively nested CLR vector")
		}
		item := nonNullClass(args[0])
		element := b.vectorType(item, depth+1)
		if element == 0 {
			element = numericAlias(item.Alias().Symbol())
		}
		if element == 0 {
			element = b.clrArgument(item)
		}
		if element >= dotnetInt && element <= dotnetString || element >= dotnetByte && element <= dotnetNUInt || element >= dotnetGeneric && element != dotnetClass {
			if item != args[0] {
				element |= dotnetNullableArgument
			}
			if decl.Name().Text() == "RectangularArray" {
				if args[1].IsNumberLiteral() {
					rank := args[1].AsLiteralType().Value().(jsnum.Number)
					if rank >= 2 && rank <= 32 && jsnum.Number(int(rank)) == rank {
						return b.arrayTypeID(int(rank), element)
					}
				}
				panic("CLR rectangular array rank must be an integer from 2 to 32")
			}
			return b.arrayTypeID(1, element)
		}
	}
	return 0
}

// TypeScript erases numeric aliases to number. Resolve the declaration rather
// than reserving the spelling "int" in user programs.
func (b *irBuilder) numericAnnotation(n *ast.Node) int {
	if n != nil && n.Kind == ast.KindImportType && n.AsImportTypeNode().Qualifier != nil {
		return numericAlias(b.c.GetSymbolAtLocation(n.AsImportTypeNode().Qualifier))
	}
	if n == nil || n.Kind != ast.KindTypeReference {
		return 0
	}
	symbol := b.c.GetSymbolAtLocation(n.AsTypeReferenceNode().TypeName)
	if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
		symbol = b.c.GetAliasedSymbol(symbol)
	}
	return numericAlias(symbol)
}

func numericAlias(symbol *ast.Symbol) int {
	if symbol == nil || len(symbol.Declarations) != 1 {
		return 0
	}
	d := symbol.Declarations[0]
	if d.Kind != ast.KindTypeAliasDeclaration || d.Parent.Kind != ast.KindModuleBlock ||
		d.Parent.Parent.Kind != ast.KindModuleDeclaration || d.Parent.Parent.Name().Text() != "dotnet" {
		return 0
	}
	switch d.Name().Text() {
	case "int":
		return dotnetInt
	case "double":
		return dotnetDouble
	case "byte":
		return dotnetByte
	case "sbyte":
		return dotnetSByte
	case "short":
		return dotnetShort
	case "long":
		return dotnetLong
	case "ulong":
		return dotnetULong
	case "nint":
		return dotnetNInt
	case "nuint":
		return dotnetNUInt
	case "uint":
		return dotnetUInt
	case "float":
		return dotnetFloat
	case "char":
		return dotnetChar
	case "ushort":
		return dotnetUShort
	}
	return 0
}

type dotnetBindingType struct{ kind, mode int }

// Only remove an explicit null alternative. Undefined needs distinct storage.
func nonNullClass(t *checker.Type) *checker.Type {
	if t != nil && t.Flags()&checker.TypeFlagsUnion != 0 && len(t.Types()) == 2 {
		for i, part := range t.Types() {
			if part.Flags()&checker.TypeFlagsNull != 0 {
				return t.Types()[1-i]
			}
		}
	}
	return t
}

func (b *irBuilder) signatureBinding(t *checker.Type) dotnetBindingType {
	if inner := nonNullClass(t); inner != t {
		if inner.Flags()&checker.TypeFlagsTypeParameter != 0 {
			if slot := b.clrArgument(inner); slot != 0 {
				return dotnetBindingType{kind: slot, mode: dotnetNullable}
			}
		}
		if inner.Flags()&checker.TypeFlagsString != 0 {
			return dotnetBindingType{kind: dotnetString, mode: dotnetNullable}
		}
		if id := b.vectorType(inner, 0); id != 0 {
			return dotnetBindingType{kind: id, mode: dotnetNullable}
		}
		if id := b.dotnetClassType(inner); id != 0 {
			return dotnetBindingType{kind: id, mode: dotnetNullable}
		}
	}
	return b.refType(t)
}

func (b *irBuilder) refType(t *checker.Type) dotnetBindingType {
	if t == nil || t.ObjectFlags()&checker.ObjectFlagsReference == 0 || t.Symbol() == nil {
		return dotnetBindingType{}
	}
	for _, decl := range t.Symbol().Declarations {
		if decl.Kind != ast.KindInterfaceDeclaration ||
			decl.Parent.Kind != ast.KindModuleBlock || decl.Parent.Parent.Kind != ast.KindModuleDeclaration ||
			decl.Parent.Parent.Name().Text() != "dotnet" {
			continue
		}
		var mode int
		switch decl.Name().Text() {
		case "Ptr":
			mode = dotnetPointer
		case "Ref":
			mode = dotnetRef
		case "In":
			mode = dotnetIn
		case "Out":
			mode = dotnetOut
		default:
			continue
		}
		args := b.c.GetTypeArguments(t)
		if len(args) != 2 {
			break
		}
		kind := numericAlias(args[0].Alias().Symbol())
		if kind == 0 {
			kind = b.clrGenericArgument(args[0])
		}
		if kind == 0 || kind == dotnetVoid {
			panic("unsupported CLR ref element")
		}
		return dotnetBindingType{kind: kind, mode: mode}
	}
	return dotnetBindingType{}
}

func (b *irBuilder) tupleNames(t *checker.Type) []string {
	_, labels := b.namedTuple(t)
	if labels == nil {
		return nil
	}
	if !checker.IsTupleType(labels) || len(b.c.GetTypeArguments(labels)) == 0 {
		panic("NamedTuple requires a tuple of element names")
	}
	var names []string
	for _, argument := range b.c.GetTypeArguments(labels) {
		name := ""
		if argument.Flags()&checker.TypeFlagsStringLiteral != 0 {
			name = argument.AsLiteralType().Value().(string)
			if name == "" {
				panic("Invalid or duplicate tuple element name ''")
			}
		} else if argument.Flags()&checker.TypeFlagsNull == 0 {
			panic("NamedTuple element names must be string literals or null")
		}
		names = append(names, name)
	}
	return names
}

func (b *irBuilder) recordDotnetBinding(n *ast.Node, symbol int, exported bool) {
	if symbol == 0 {
		return
	}
	if exported && n.Kind == ast.KindFunctionDeclaration && ast.HasModifier(n, ast.ModifierFlagsAsync) {
		b.registerTaskExport(n, symbol)
		return
	}
	typ := n.Type()
	if typ != nil && len(b.dotnetClasses) != 0 && (n.Kind == ast.KindFunctionDeclaration ||
		n.Kind == ast.KindParameter && n.Parent.Kind == ast.KindFunctionDeclaration) {
		if names := b.tupleNames(b.c.GetTypeFromTypeNode(typ)); names != nil {
			if b.dotnetTupleNames == nil {
				b.dotnetTupleNames = map[int][]string{}
			}
			b.dotnetTupleNames[symbol] = names
		}
	}
	var mode int
	kind := b.numericAnnotation(typ)
	if kind == 0 && !exported && typ == nil && n.Kind == ast.KindVariableDeclaration && n.Name() != nil {
		kind = numericAlias(b.c.GetTypeAtLocation(n.Name()).Alias().Symbol())
	}
	if kind == 0 && (len(b.dotnetClasses) != 0 || typ != nil || len(b.dotnetImports) != 0 || len(b.dotnetExports) != 0) {
		var checked *checker.Type
		if n.Kind == ast.KindFunctionDeclaration {
			checked = b.c.GetReturnTypeOfSignature(b.c.GetSignatureFromDeclaration(n))
		} else if n.Name() != nil {
			checked = b.c.GetTypeAtLocation(n.Name())
		}
		ref := b.signatureBinding(checked)
		if ref.kind == dotnetString && ref.mode == dotnetNullable && !exported {
			_, parameter := b.dotnetExports[n.Parent]
			local := n.Kind == ast.KindVariableDeclaration && (len(b.dotnetImports) != 0 || len(b.dotnetExports) != 0)
			if !local && !(n.Kind == ast.KindParameter && (parameter || b.dotnetBodyClass != nil && n.Parent.Parent == b.dotnetBodyClass)) {
				ref = dotnetBindingType{}
			}
		}
		kind, mode = ref.kind, ref.mode
		if mode != 0 && mode != dotnetPointer && mode != dotnetNullable && n.Kind == ast.KindFunctionDeclaration {
			if !exported || mode == dotnetOut {
				panic("cannot return a CLR ref except as Ref or In from a CLR export")
			}
		} else if mode == dotnetIn && n.Kind != ast.KindVariableDeclaration || mode == dotnetOut {
			if _, ok := b.dotnetExports[n.Parent]; n.Kind != ast.KindParameter || !ok {
				panic("In and Out require an exported CLR parameter; use Ref for local storage")
			}
		}
		if kind == 0 {
			kind = b.dotnetClassType(checked)
		}
		if kind == 0 && n.Kind == ast.KindVariableDeclaration && checked != nil && checked.Flags()&checker.TypeFlagsTypeParameter != 0 {
			for parent := n.Parent; parent != nil; parent = parent.Parent {
				if ast.IsFunctionLike(parent) {
					if _, ok := b.dotnetExports[parent]; ok {
						kind = b.clrArgument(checked)
					}
					break
				}
			}
		}
		if kind == 0 {
			kind = b.vectorType(checked, 0)
		}
	}
	fn := n
	if n.Kind == ast.KindParameter {
		fn = n.Parent
		_, exported = b.dotnetExports[fn]
	}
	if exported && kind == 0 {
		if typ == nil && n.Kind == ast.KindVariableDeclaration {
			flags := b.c.GetTypeAtLocation(n.Name()).Flags()
			switch {
			case flags&checker.TypeFlagsNumberLike != 0:
				kind = dotnetDouble
			case flags&checker.TypeFlagsStringLike != 0:
				kind = dotnetString
			case flags&checker.TypeFlagsBooleanLike != 0:
				kind = dotnetBoolean
			}
		}
		if typ != nil {
			switch typ.Kind {
			case ast.KindNumberKeyword:
				kind = dotnetDouble
			case ast.KindBooleanKeyword:
				kind = dotnetBoolean
			case ast.KindStringKeyword:
				kind = dotnetString
			case ast.KindVoidKeyword:
				if n.Kind != ast.KindFunctionDeclaration {
					panic("@dotnet void is only valid as a return type")
				}
				kind = dotnetVoid
			case ast.KindTypeReference:
				if t := b.c.GetTypeFromTypeNode(typ); t.Flags()&checker.TypeFlagsTypeParameter != 0 {
					kind = b.clrArgument(t)
				}
			}
		}
		if kind == 0 {
			panic("@dotnet requires explicit int, double, number, boolean, string, imported class or generic parameter types. The return type may also be void")
		}
	}
	if kind != 0 {
		b.dotnetTypes[symbol] = dotnetBindingType{kind: kind, mode: mode}
	}
}

func (b *irBuilder) genericBounds(parameter *ast.Node) []int {
	constraint := parameter.AsTypeParameterDeclaration().Constraint
	if constraint == nil {
		return nil
	}
	parts := []*ast.Node{constraint}
	if constraint.Kind == ast.KindIntersectionType {
		parts = constraint.AsIntersectionTypeNode().Types.Nodes
	}
	var bounds []int
	for _, part := range parts {
		id := b.dotnetClassType(b.c.GetTypeFromTypeNode(part))
		if id == 0 {
			panic("@dotnet generic constraints require imported classes or interfaces")
		}
		bounds = append(bounds, id-dotnetClass)
	}
	return bounds
}

func dotnetDirectives(n *ast.Node) []string {
	return dotnetTags(n, "dotnet")
}

func dotnetTags(n *ast.Node, name string) []string {
	if n.Flags&ast.NodeFlagsHasJSDoc == 0 {
		return nil
	}
	file := ast.GetSourceFileOfNode(n)
	var directives []string
	for _, doc := range n.JSDoc(file) {
		tags := doc.AsJSDoc().Tags
		if tags == nil {
			continue
		}
		for _, tag := range tags.Nodes {
			if tag.Kind == ast.KindJSDocUnknownTag && tag.TagName().Text() == name {
				// The raw span can include the next line's leading JSDoc star.
				value := file.Text()[tag.TagName().End():tag.End()]
				if line := strings.LastIndexByte(value, '\n'); line >= 0 && strings.TrimSpace(value[line+1:]) == "*" {
					value = value[:line]
				}
				directives = append(directives, strings.TrimSpace(value))
			}
		}
	}
	return directives
}

func (b *irBuilder) prepareDotnetExports(files []*ast.SourceFile) {
	b.dotnetExports = map[*ast.Node]string{}
	b.dotnetTypes = map[int]dotnetBindingType{}
	b.dotnetOwners = map[int]int{}
	b.dotnetAttributes = map[int][]string{}
	for _, file := range files {
		for _, n := range file.Statements.Nodes {
			owners := dotnetDirectives(n)
			if len(owners) == 0 && b.dotnetAnnotations[n] != nil {
				owners = []string{""}
			}
			if len(b.attributeTags(n)) > 0 && (len(owners) == 0 ||
				n.Kind != ast.KindClassDeclaration && n.Kind != ast.KindInterfaceDeclaration && n.Kind != ast.KindFunctionDeclaration) {
				panic("@dotnetAttribute requires an exported CLR function, class or interface")
			}
			for _, owner := range owners {
				if n.Kind == ast.KindVariableStatement {
					if _, found := b.dotnetExports[n]; found {
						panic("duplicate @dotnet directive")
					}
					list := n.AsVariableStatement().DeclarationList
					if !ast.HasModifier(n, ast.ModifierFlagsExport) || ast.HasAmbientModifier(n) ||
						ast.GetCombinedNodeFlags(list)&ast.NodeFlagsConst == 0 {
						panic("@dotnet requires an exported const with an initializer")
					}
					for _, variable := range list.AsVariableDeclarationList().Declarations.Nodes {
						if variable.Name().Kind != ast.KindIdentifier || variable.Initializer() == nil {
							panic("@dotnet requires named constants with initializers")
						}
					}
					b.dotnetExports[n] = owner
					continue
				}
				if n.Kind == ast.KindInterfaceDeclaration || n.Kind == ast.KindClassDeclaration || n.Kind == ast.KindTypeAliasDeclaration {
					readOnly := owner == "readonly struct" || strings.HasPrefix(owner, "readonly struct ") ||
						owner == "readonly ref struct" || strings.HasPrefix(owner, "readonly ref struct ")
					if readOnly {
						owner = strings.TrimPrefix(owner, "readonly ")
					}
					byRefLike := owner == "ref struct" || strings.HasPrefix(owner, "ref struct ")
					if byRefLike {
						owner = strings.TrimPrefix(owner, "ref ")
					}
					valueType := owner == "struct" || strings.HasPrefix(owner, "struct ")
					if valueType {
						if n.Kind != ast.KindClassDeclaration {
							panic("@dotnet struct requires a class declaration")
						}
						owner = strings.TrimSpace(strings.TrimPrefix(owner, "struct"))
					}
					b.dotnetContracts = append(b.dotnetContracts, dotnetContract{node: n, owner: owner, valueType: valueType, readOnly: readOnly, byRefLike: byRefLike})
					continue
				}
				if n.Kind == ast.KindEnumDeclaration {
					b.exportEnum(n, owner)
					continue
				}
				if n.Kind != ast.KindFunctionDeclaration || n.Name() == nil || n.Body() == nil ||
					!ast.HasModifier(n, ast.ModifierFlagsExport) ||
					generatorFunction(n) {
					panic("@dotnet requires an exported, named synchronous function or async function returning Promise")
				}
				for _, p := range n.TypeParameters() {
					t := p.AsTypeParameterDeclaration()
					if t.DefaultType != nil {
						panic("@dotnet does not support generic defaults")
					}
				}
				if _, found := b.dotnetExports[n]; found {
					panic("duplicate @dotnet directive")
				}
				optional := false
				for _, p := range n.Parameters() {
					param := p.AsParameterDeclaration()
					if p.Name().Kind != ast.KindIdentifier || param.QuestionToken != nil || param.DotDotDotToken != nil {
						panic("@dotnet requires simple, required parameters or trailing defaults")
					}
					if optional && p.Initializer() == nil {
						panic("@dotnet defaults must be trailing")
					}
					optional = p.Initializer() != nil
				}
				b.dotnetExports[n] = owner
			}
		}
	}
}
