package main

import (
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

type dotnetContract struct {
	valueType   bool
	byRefLike   bool
	readOnly    bool
	node        *ast.Node
	owner       string
	parents     []int
	bounds      [][]int
	members     []dotnetContractMember
	initializer int
	base        int
	ctor        int
}

type dotnetContractMember struct {
	name               string
	fieldTags          []string
	readOnly           bool
	property, writable bool
	static             bool
	event, indexer     bool
	operator           string
	access             int
	declaration        *ast.Node
	body               *ast.Node
	forward            *ast.Node
	baseCall           int
	paramArray         bool
	symbol             int
	result             int
	resultMode         int
	tupleNames         []string
	parameters         []dotnetParameter
	generics           []string
	bounds             [][]int
}
type dotnetParameter struct {
	name       string
	kind       int
	typ        *checker.Type
	mode       int
	tupleNames []string
}

func (b *irBuilder) contractType(n *ast.Node) int {
	if n == nil {
		panic("@dotnet members require explicit types")
	}
	if n.Kind == ast.KindVoidKeyword {
		return dotnetVoid
	}
	if kind := b.numericAnnotation(n); kind != 0 {
		return kind
	}
	kind := b.clrGenericArgument(b.c.GetTypeFromTypeNode(n))
	if kind == 0 {
		panic("unsupported @dotnet member type")
	}
	return kind
}

// A parameter property declares two CLR targets. FieldOffset describes only the field.
func (b *irBuilder) splitParameterAttributes(n *ast.Node) (parameter, field []string) {
	for _, tag := range b.attributeTags(n) {
		name, _, _ := strings.Cut(tag, "(")
		if ast.IsParameterPropertyDeclaration(n, n.Parent) && strings.TrimSpace(name) == "System.Runtime.InteropServices.FieldOffsetAttribute" {
			field = append(field, tag)
		} else {
			parameter = append(parameter, tag)
		}
	}
	return
}

// A CLR interface is structurally visible to the checker so a TS class can
// implement it. Verify the actual CLR conversion before unused bindings disappear.
func (b *irBuilder) checkDotnetAssignments(files []*ast.SourceFile) {
	if len(b.dotnetClasses) == 0 {
		return
	}
	check := func(target, value *ast.Node) {
		t := nonNullClass(b.c.GetTypeAtLocation(target))
		if t == nil || t.Symbol() == nil {
			return
		}
		for _, decl := range t.Symbol().Declarations {
			if decl.Kind != ast.KindInterfaceDeclaration || b.dotnetClasses[decl] == 0 {
				continue
			}
			value = ast.SkipOuterExpressions(value, ast.OEKParentheses|ast.OEKAssertions)
			source := nonNullClass(b.c.GetTypeAtLocation(value))
			if source.Flags()&checker.TypeFlagsObject != 0 {
				b.dotnetAssignments = append(b.dotnetAssignments, b.dotnetClassType(t), b.dotnetClassType(source))
			}
			return
		}
	}
	var visit func(*ast.Node) bool
	visit = func(n *ast.Node) bool {
		if n.Kind == ast.KindVariableDeclaration && n.Type() != nil && n.Initializer() != nil {
			check(n.Name(), n.Initializer())
		} else if n.Kind == ast.KindBinaryExpression && n.AsBinaryExpression().OperatorToken.Kind == ast.KindEqualsToken {
			check(n.AsBinaryExpression().Left, n.AsBinaryExpression().Right)
		}
		return n.ForEachChild(visit)
	}
	for _, file := range files {
		visit(file.AsNode())
	}
}

// FieldAttributes and MethodAttributes use the same CLR access bits.
func dotnetAccess(n *ast.Node) int {
	if ast.HasModifier(n, ast.ModifierFlagsPrivate) {
		return 1
	}
	if ast.HasModifier(n, ast.ModifierFlagsProtected) {
		return 4
	}
	return 6
}

// Register all declarations before reading signatures so contracts may refer
// to one another in either source order.
func (b *irBuilder) prepareDotnetContracts() {
	if len(b.dotnetContracts) == 0 {
		return
	}
	if b.dotnetClasses == nil {
		b.dotnetClasses = map[*ast.Node]int{}
		b.dotnetImports = map[*ast.Node]int{}
	}
	for i, contract := range b.dotnetContracts {
		n := contract.node
		if b.dotnetClasses[n] != 0 {
			panic("duplicate @dotnet directive")
		}
		if !ast.HasModifier(n, ast.ModifierFlagsExport) || len(n.TypeParameters()) > 17 ||
			len(b.c.GetSymbolAtLocation(n.Name()).Declarations) != 1 {
			panic("@dotnet requires a single exported interface with up to 17 type parameters")
		}
		b.dotnetClasses[n] = dotnetLocal + len(b.dotnetEnums) + i
	}
	next := len(b.dotnetImports) + 1
	for i := range b.dotnetContracts {
		contract := &b.dotnetContracts[i]
		for _, parameter := range contract.node.TypeParameters() {
			if parameter.AsTypeParameterDeclaration().DefaultType != nil {
				panic("@dotnet does not support generic defaults")
			}
			contract.bounds = append(contract.bounds, b.genericBounds(parameter))
		}
		class := contract.node.Kind == ast.KindClassDeclaration
		var heritage *ast.NodeList
		if class {
			if ast.HasAmbientModifier(contract.node) || ast.HasModifier(contract.node, ast.ModifierFlagsAbstract) {
				panic("@dotnet requires a concrete class")
			}
			heritage = contract.node.ClassLikeData().HeritageClauses
		} else if contract.node.Kind == ast.KindInterfaceDeclaration {
			heritage = contract.node.AsInterfaceDeclaration().HeritageClauses
		}
		if heritage != nil {
			for _, clause := range heritage.Nodes {
				for _, parent := range clause.AsHeritageClause().Types.Nodes {
					kind := b.dotnetClassType(b.c.GetTypeAtLocation(parent))
					if kind == 0 {
						panic("@dotnet interfaces can only extend CLR interfaces")
					}
					if class && clause.AsHeritageClause().Token == ast.KindExtendsKeyword {
						symbol := b.c.GetTypeAtLocation(parent).Symbol()
						if symbol == nil || symbol.ValueDeclaration == nil || symbol.ValueDeclaration.Kind != ast.KindClassDeclaration ||
							!b.directDotnetName(parent.Expression(), symbol.ValueDeclaration) {
							panic("extend a CLR class by its declared name")
						}
						contract.base = kind
						continue
					}
					contract.parents = append(contract.parents, kind)
				}
			}
		}
		contract.ctor = -1
		staticFields := false
		var members []*ast.Node
		if contract.node.Kind == ast.KindTypeAliasDeclaration {
			signature := contract.node.Type()
			if signature.Kind != ast.KindFunctionType || len(signature.TypeParameters()) != 0 {
				panic("@dotnet requires a function type alias. Declare any type parameters on the alias")
			}
			members = []*ast.Node{signature}
		} else {
			members = contract.node.Members()
		}
		for _, n := range members {
			if class && b.dotnetDisposeAlias(n) {
				continue
			}
			if len(b.attributeTags(n)) > 0 && n.Kind != ast.KindMethodSignature && n.Kind != ast.KindPropertySignature &&
				(!class || n.Kind != ast.KindPropertyDeclaration &&
					(n.Kind != ast.KindMethodDeclaration && n.Kind != ast.KindConstructor &&
						n.Kind != ast.KindGetAccessor && n.Kind != ast.KindSetAccessor || n.Body() == nil)) {
				panic("@dotnetAttribute requires a concrete CLR method or constructor, or a CLR field or accessor")
			}
			member := dotnetContractMember{access: dotnetAccess(n), declaration: n}
			for _, directive := range dotnetDirectives(n) {
				if directive == "readonly" {
					if !contract.valueType || ast.HasModifier(n, ast.ModifierFlagsStatic) ||
						n.Kind != ast.KindMethodDeclaration && n.Kind != ast.KindGetAccessor {
						panic("@dotnet readonly requires a struct instance method or getter")
					}
					member.readOnly = true
					continue
				}
				if directive != "event" && directive != "indexer" && directive != "operator" && !strings.HasPrefix(directive, "operator ") {
					continue
				}
				if n.Kind != ast.KindMethodDeclaration && n.Kind != ast.KindMethodSignature || member.event || member.indexer || member.operator != "" {
					panic("expected one @dotnet event, indexer or operator directive on a method")
				}
				switch directive {
				case "event":
					member.event = true
				case "indexer":
					member.indexer = true
				case "operator":
					member.operator = n.Name().Text()
				default:
					member.operator = strings.TrimSpace(strings.TrimPrefix(directive, "operator "))
				}
			}
			if class {
				member.static = ast.HasModifier(n, ast.ModifierFlagsStatic)
				if member.static && len(contract.node.TypeParameters()) != 0 {
					panic("static members of generic classes require shared storage")
				}
				if member.static && n.Kind == ast.KindPropertyDeclaration {
					staticFields = true
					if n.Initializer() == nil {
						panic("exported static fields require an initializer")
					}
				}
				if n.Kind != ast.KindConstructor && n.Kind != ast.KindPropertyDeclaration && n.Kind != ast.KindMethodDeclaration &&
					n.Kind != ast.KindGetAccessor && n.Kind != ast.KindSetAccessor {
					panic("@dotnet class requires named fields and methods")
				}
				if n.Kind != ast.KindPropertyDeclaration {
					if n.Body() == nil || generatorFunction(n) || ast.HasModifier(n, ast.ModifierFlagsAsync) {
						panic("@dotnet requires synchronous methods with bodies")
					}
					b.dotnetExports[n] = contract.owner
					member.body = n
				}
			}
			if n.Kind == ast.KindConstructor {
				member.name = ".ctor"
				member.result = dotnetVoid
				contract.ctor = len(contract.members)
			} else if n.Kind == ast.KindFunctionType {
				member.name = "Invoke"
			} else {
				if !class && n.Kind != ast.KindMethodSignature && n.Kind != ast.KindPropertySignature ||
					n.Name().Kind != ast.KindIdentifier || n.QuestionToken() != nil {
					panic("@dotnet members need a name and cannot be optional")
				}
				member.name = n.Name().Text()
			}
			b.dotnetImports[n] = next
			next++
			if (n.Kind == ast.KindMethodSignature || n.Kind == ast.KindMethodDeclaration) && len(n.TypeParameters()) > 0 {
				b.dotnetExports[n] = contract.owner
				for _, parameter := range n.TypeParameters() {
					if parameter.AsTypeParameterDeclaration().DefaultType != nil {
						panic("@dotnet does not support generic defaults")
					}
					member.generics = append(member.generics, parameter.Name().Text())
					member.bounds = append(member.bounds, b.genericBounds(parameter))
				}
			}
			if n.Kind == ast.KindSetAccessor {
				member.result = dotnetVoid
			} else if n.Kind != ast.KindConstructor {
				if n.Type() == nil {
					panic("@dotnet members require explicit types")
				}
				declared := b.c.GetTypeFromTypeNode(n.Type())
				member.tupleNames = b.tupleNames(declared)
				ref := b.signatureBinding(declared)
				method := n.Kind == ast.KindMethodDeclaration || n.Kind == ast.KindMethodSignature || n.Kind == ast.KindFunctionType
				if method && ref.mode == dotnetOut {
					panic("cannot return a CLR out reference")
				}
				if ref.mode == dotnetNullable || method && ref.mode != 0 {
					member.result, member.resultMode = ref.kind, ref.mode
				} else {
					member.result = b.contractType(n.Type())
				}
			}
			if n.Kind == ast.KindPropertySignature || n.Kind == ast.KindPropertyDeclaration {
				if member.result == dotnetVoid {
					panic("void CLR property")
				}
				member.fieldTags = b.attributeTags(n)
				member.property = true
				member.writable = !ast.HasModifier(n, ast.ModifierFlagsReadonly)
				if member.writable || class {
					// Reserve a constructor-only store even for readonly fields.
					next++
				}
			} else {
				for _, p := range n.Parameters() {
					param := p.AsParameterDeclaration()
					if param.Initializer != nil || p.Name().Kind != ast.KindIdentifier || p.Name().Text() == "this" || param.QuestionToken != nil || param.DotDotDotToken != nil {
						panic("expected required CLR method parameters")
					}
					if p.Type() == nil {
						panic("@dotnet members require explicit types")
					}
					declared := b.c.GetTypeFromTypeNode(p.Type())
					ref := b.signatureBinding(declared)
					kind := ref.kind
					if ref.mode == 0 {
						kind = b.contractType(p.Type())
					} else if ref.mode != dotnetNullable && (ast.IsParameterPropertyDeclaration(p, n) || n.Kind == ast.KindSetAccessor) {
						panic("CLR reference parameters cannot be stored as properties")
					}
					if kind == dotnetVoid {
						panic("void CLR method parameter")
					}
					member.parameters = append(member.parameters, dotnetParameter{name: p.Name().Text(), kind: kind, mode: ref.mode, tupleNames: b.tupleNames(declared)})
				}
			}
			contract.members = append(contract.members, member)
			if n.Kind == ast.KindConstructor {
				for i, p := range n.Parameters() {
					if !ast.IsParameterPropertyDeclaration(p, n) {
						continue
					}
					b.dotnetImports[p] = next
					next += 2
					_, fieldTags := b.splitParameterAttributes(p)
					contract.members = append(contract.members, dotnetContractMember{
						fieldTags: fieldTags, name: p.Name().Text(), access: dotnetAccess(p), property: true, writable: !ast.HasModifier(p, ast.ModifierFlagsReadonly),
						result: member.parameters[i].kind, resultMode: member.parameters[i].mode, tupleNames: member.parameters[i].tupleNames,
					})
				}
			}
		}
		if staticFields {
			contract.initializer = next
			next++
			contract.members = append(contract.members, dotnetContractMember{
				access: 3, static: true, name: "<Initialize>", result: dotnetVoid, body: contract.node,
			})
		}
		if class && contract.ctor == -1 {
			contract.ctor = len(contract.members)
			b.dotnetImports[contract.node] = next
			// The checker preserves the original overload declarations through
			// subclasses with implicit constructors. Keep them as lookup keys.
			if contract.base != 0 {
				for _, signature := range b.c.GetConstructSignatures(b.c.GetTypeOfSymbol(contract.node.Symbol())) {
					decl := signature.Declaration()
					if decl == nil || decl.Kind != ast.KindConstructor {
						continue
					}
					if dotnetAccess(decl) == 1 || b.dotnetClasses[decl.Parent] < dotnetLocal && b.dotnetImports[decl] == 0 {
						panic("CLR base constructor is not accessible")
					}
					ctor := dotnetContractMember{access: dotnetAccess(decl), name: ".ctor", result: dotnetVoid, body: contract.node, forward: decl}
					for i, p := range decl.Parameters() {
						// The generated trailing initializer is applied by new,
						// outside the constructor's CLR signature.
						if p.Type().Kind == ast.KindTypeLiteral && i == len(decl.Parameters())-1 && b.dotnetClasses[decl.Parent] < dotnetLocal {
							break
						}
						typ := b.c.GetTypeOfSymbol(signature.Parameters()[i])
						// Imported constructors list the actual CLR parameter first,
						// followed by any implicit conversion sources.
						if b.dotnetClasses[decl.Parent] < dotnetLocal && p.Type().Kind == ast.KindUnionType && p.AsParameterDeclaration().DotDotDotToken == nil {
							typ = b.c.GetTypeFromTypeNode(p.Type().AsUnionTypeNode().Types.Nodes[0])
						}
						element := typ
						if p.AsParameterDeclaration().DotDotDotToken != nil {
							ctor.paramArray = true
							element = b.dotnetParamsElement(typ)
						}
						ref := b.signatureBinding(element)
						kind := ref.kind
						if kind == 0 {
							kind = numericAlias(element.Alias().Symbol())
						}
						if kind == 0 {
							kind = b.clrGenericArgument(element)
						}
						if kind == 0 {
							panic("unsupported forwarded CLR constructor parameter")
						}
						if ctor.paramArray {
							kind = b.arrayTypeID(1, kind)
						}
						ctor.parameters = append(ctor.parameters, dotnetParameter{p.Name().Text(), kind, typ, ref.mode, b.tupleNames(element)})
					}
					contract.members = append(contract.members, ctor)
					next++
				}
			}
			if attrs := b.dotnetAnnotations[contract.node]; attrs != nil && len(attrs.constructor) > 0 && len(contract.members) > contract.ctor+1 {
				panic("ambiguous overloaded CLR constructor target")
			}
			if len(contract.members) == contract.ctor {
				next++
				contract.members = append(contract.members, dotnetContractMember{access: 6, name: ".ctor", result: dotnetVoid, body: contract.node})
			}
		}
	}
}

// An imported params array may be projected as a tuple with a required
// first element, a trailing object initializer, or both.
func (b *irBuilder) dotnetParamsElement(typ *checker.Type) *checker.Type {
	if typ.Flags()&checker.TypeFlagsUnion != 0 {
		first := b.dotnetParamsElement(typ.Types()[0])
		for _, part := range typ.Types()[1:] {
			if b.dotnetParamsElement(part) != first {
				panic("inconsistent CLR params element types")
			}
		}
		return first
	}
	if checker.IsTupleType(typ) {
		for i, flags := range typ.TargetTupleType().ElementFlags() {
			if flags&checker.ElementFlagsRest != 0 {
				return b.c.GetTypeArguments(typ)[i]
			}
		}
	}
	if item := b.c.GetElementTypeOfArrayType(typ); item != nil {
		return item
	}
	panic("expected a CLR params array")
}

func (b *irBuilder) baseDefinition(contract *dotnetContract) int {
	if contract.base >= dotnetArray {
		return b.dotnetArrays[contract.base-dotnetArray].element
	}
	return contract.base
}

func (b *irBuilder) dotnetContract(id int) *dotnetContract {
	return &b.dotnetContracts[id-dotnetLocal-len(b.dotnetEnums)]
}

// The first input is the CLR receiver. It is argument zero in the body but
// absent from the method's parameter list in metadata.
func (b *irBuilder) lowerDotnetBodies(last int) {
	for i := range b.dotnetContracts {
		contract := &b.dotnetContracts[i]
		if contract.node.Kind != ast.KindClassDeclaration {
			continue
		}
		b.file = ast.GetSourceFileOfNode(contract.node)
		self := b.c.GetDeclaredTypeOfSymbol(contract.node.Symbol())
		receiverType := b.typ(self)
		receiverKind := b.dotnetInstance(self, contract.node, b.dotnetClasses[contract.node])
		b.dotnetBodyClass = contract.node
		firstCall := len(b.dotnetCalls)
		for j := range contract.members {
			member := &contract.members[j]
			n := member.body
			if n == nil {
				continue
			}
			result := b.typ(b.c.GetVoidType())
			if n.Kind != ast.KindClassDeclaration && member.name != ".ctor" && n.Kind != ast.KindSetAccessor {
				result = b.functionResultType(n)
			}
			id := b.node(19, n, member.name)
			name := b.text(member.name)
			b.symbols = append(b.symbols, irSymbol{name: name, typ: result, function: id})
			symbol := len(b.symbols)
			member.symbol = symbol
			if n.Kind != ast.KindClassDeclaration {
				b.bindMethodAttributes(n, symbol)
			} else if attrs := b.dotnetAnnotations[n]; member.name == ".ctor" && attrs != nil {
				b.dotnetAttributes[symbol] = attrs.constructor
			}
			b.dotnetTypes[symbol] = dotnetBindingType{kind: member.result, mode: member.resultMode}
			b.dotnetOwners[symbol] = b.text(contract.owner)
			b.nodes[id-1].name = name
			b.nodes[id-1].symbol = symbol
			b.nodes[id-1].typ = result
			if last == 0 {
				b.functions = id
			} else {
				b.nodes[last-1].next = id
			}
			last = id

			if member.static {
				if n.Kind == ast.KindClassDeclaration {
					body := b.node(12, n, "static fields")
					b.dotnetInitializeFields(n, nil, body)
					b.nodes[id-1].left = body
					continue
				}
				b.nodes[id-1].children = b.list(n.Parameters())
				b.nodes[id-1].left = b.lower(n.Body())
				continue
			}
			b.symbols = append(b.symbols, irSymbol{name: b.text("this"), typ: receiverType})
			b.thisSymbol, b.thisScope = len(b.symbols), true
			b.dotnetTypes[b.thisSymbol] = dotnetBindingType{kind: receiverKind}
			receiver := b.node(13, n, "this")
			b.nodes[receiver-1].name = b.text("this")
			b.nodes[receiver-1].symbol = b.thisSymbol
			b.nodes[receiver-1].typ = receiverType
			b.nodes[id-1].children = receiver
			if member.name == ".ctor" {
				b.dotnetConstructor = contract.node
				if contract.base != 0 && n.Kind != ast.KindClassDeclaration {
					statements := n.Body().AsBlock().Statements.Nodes
					if len(statements) == 0 || statements[0].Kind != ast.KindExpressionStatement ||
						statements[0].Expression().Kind != ast.KindCallExpression ||
						statements[0].Expression().Expression().Kind != ast.KindSuperKeyword {
						panic("call super first in a derived CLR constructor")
					}
					b.dotnetSuperCall = statements[0].Expression()
					if b.dotnetSuperCall.ForEachChild(usesUninitializedThis) {
						panic("cannot use this before the CLR base constructor")
					}
				}
			}
			var body int
			if n.Kind == ast.KindClassDeclaration {
				body = b.node(12, n, "default constructor")
				if contract.base != 0 {
					b.nodes[body-1].children = b.forwardDotnetConstructor(contract, member, receiver)
				}
			} else {
				parameters := b.list(n.Parameters())
				b.nodes[receiver-1].next = parameters
				body = b.lower(n.Body())
			}
			if member.name == ".ctor" {
				if contract.base != 0 {
					member.baseCall = b.nodes[b.nodes[body-1].children-1].left
				}
				b.dotnetInitializeFields(contract.node, n, body)
				b.dotnetConstructor = nil
				b.dotnetSuperCall = nil
			}
			b.nodes[id-1].left = body
			b.thisSymbol, b.thisScope = 0, false
		}
		for i := firstCall; i < len(b.dotnetCalls); i++ {
			b.dotnetCalls[i].callerClass = b.dotnetClasses[contract.node]
		}
		b.dotnetBodyClass = nil
	}
}

func (b *irBuilder) dotnetConstructorMethod(contract *dotnetContract, decl *ast.Node) int {
	first := contract.members[contract.ctor]
	if first.forward == nil {
		return b.dotnetImports[first.body]
	}
	for i, ctor := range contract.members[contract.ctor:] {
		if ctor.forward == decl {
			return b.dotnetImports[contract.node] + i
		}
	}
	panic("missing forwarded CLR constructor overload")
}

func (b *irBuilder) forwardDotnetConstructor(contract *dotnetContract, ctor *dotnetContractMember, receiver int) int {
	n := contract.node
	method := b.dotnetImports[ctor.forward]
	if base := b.baseDefinition(contract); base >= dotnetLocal {
		method = b.dotnetConstructorMethod(b.dotnetContract(base), ctor.forward)
	}
	call := b.dotnetCallNode(n, "(", dotnetCall{method: method, owner: contract.base, direct: true})
	b.nodes[call-1].typ = b.typ(b.c.GetVoidType())
	argument := b.classReference(n, b.thisSymbol)
	b.nodes[argument-1].typ = b.symbols[b.thisSymbol-1].typ
	b.nodes[call-1].children = argument
	previous := receiver
	for _, p := range ctor.parameters {
		name := b.text(p.name)
		typ := b.typ(p.typ)
		b.symbols = append(b.symbols, irSymbol{name: name, typ: typ})
		symbol := len(b.symbols)
		b.dotnetTypes[symbol] = dotnetBindingType{kind: p.kind, mode: p.mode}
		param := b.node(13, n, p.name)
		b.nodes[param-1].name = name
		b.nodes[param-1].typ = typ
		b.nodes[param-1].symbol = symbol
		b.nodes[previous-1].next = param
		previous = param
		value := b.classReference(n, symbol)
		b.nodes[value-1].typ = typ
		b.nodes[argument-1].next = value
		argument = value
	}
	return b.expressionStatement(n, call)
}

func usesUninitializedThis(n *ast.Node) bool {
	return n.Kind == ast.KindThisKeyword || n.Kind == ast.KindCallExpression && n.Expression().Kind == ast.KindSuperKeyword ||
		n.ForEachChild(usesUninitializedThis)
}

func (b *irBuilder) dotnetInitializeFields(class, constructor *ast.Node, body int) {
	first, last := 0, 0
	store := func(field, source *ast.Node) {
		value := b.lower(source)
		args := value
		call := dotnetCall{method: b.dotnetImports[field] + 1}
		if constructor != nil {
			call.owner = b.dotnetTypes[b.thisSymbol].kind
			args = b.classReference(field, b.thisSymbol)
			b.nodes[args-1].typ = b.symbols[b.thisSymbol-1].typ
			b.nodes[args-1].next = value
		}
		node := b.dotnetCallNode(field, "=", call)
		b.nodes[node-1].children = args
		b.nodes[node-1].typ = b.nodes[value-1].typ
		statement := b.expressionStatement(field, node)
		if last == 0 {
			first = statement
		} else {
			b.nodes[last-1].next = statement
		}
		last = statement
	}
	fields := func() {
		for _, field := range class.Members() {
			if field.Kind == ast.KindPropertyDeclaration && field.Initializer() != nil && !b.dotnetDisposeAlias(field) &&
				ast.HasModifier(field, ast.ModifierFlagsStatic) == (constructor == nil) {
				store(field, field.Initializer())
			}
		}
	}
	if !b.assignClassFields {
		fields()
	}
	if constructor != nil && constructor.Kind == ast.KindConstructor {
		for _, p := range constructor.Parameters() {
			if ast.IsParameterPropertyDeclaration(p, constructor) {
				store(p, p.Name())
			}
		}
	}
	if b.assignClassFields {
		fields()
	}
	if last != 0 {
		if constructor != nil && b.dotnetContract(b.dotnetClasses[class]).base != 0 {
			base := b.nodes[body-1].children
			b.nodes[last-1].next = b.nodes[base-1].next
			b.nodes[base-1].next = first
		} else {
			b.nodes[last-1].next = b.nodes[body-1].children
			b.nodes[body-1].children = first
		}
	}
}
