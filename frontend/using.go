package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

// Even a null await using binding schedules an asynchronous cleanup step.
func synchronousNullBinding(declaration *ast.Node, flags ast.NodeFlags) bool {
	value := declaration.Initializer()
	return flags&ast.NodeFlagsAwaitUsing != ast.NodeFlagsAwaitUsing &&
		value != nil && ast.SkipOuterExpressions(value, ast.OEKAll).Kind == ast.KindNullKeyword
}

func needsUsingStack(list *ast.Node) bool {
	flags := ast.GetCombinedNodeFlags(list)
	if flags&ast.NodeFlagsUsing == 0 {
		return false
	}
	for _, declaration := range list.AsVariableDeclarationList().Declarations.Nodes {
		if !synchronousNullBinding(declaration, flags) {
			return true
		}
	}
	return false
}

func (b *irBuilder) hasUsingDeclarations(statements []*ast.Node) bool {
	for _, statement := range statements {
		if statement.Kind == ast.KindVariableStatement && needsUsingStack(statement.AsVariableStatement().DeclarationList) {
			return true
		}
	}
	return false
}

func (b *irBuilder) isWellKnownSymbol(n *ast.Node, name string) bool {
	if n == nil || n.Kind != ast.KindPropertyAccessExpression || n.Name().Text() != name ||
		n.Expression().Kind != ast.KindIdentifier || n.Expression().Text() != "Symbol" {
		return false
	}
	symbol := b.c.GetSymbolAtLocation(n.Expression())
	if symbol == nil || len(symbol.Declarations) == 0 {
		return false
	}
	for _, decl := range symbol.Declarations {
		if !ast.GetSourceFileOfNode(decl).IsDeclarationFile || ast.GetSourceFileOfNode(decl).ExternalModuleIndicator != nil {
			return false
		}
	}
	return true
}

// Disposal aliases expose one method to TypeScript and .NET without a
// second member in CLR metadata.
func (b *irBuilder) dotnetDisposeAlias(n *ast.Node) bool {
	if n.Kind != ast.KindPropertyDeclaration || n.Name().Kind != ast.KindComputedPropertyName ||
		!ast.HasModifier(n, ast.ModifierFlagsReadonly) || ast.HasModifier(n, ast.ModifierFlagsStatic) {
		return false
	}
	async := b.isWellKnownSymbol(n.Name().Expression(), "asyncDispose")
	methodName := "Dispose"
	if async {
		methodName = "DisposeAsync"
	} else if !b.isWellKnownSymbol(n.Name().Expression(), "dispose") {
		return false
	}
	init := n.Initializer()
	if init == nil || init.Kind != ast.KindPropertyAccessExpression || init.Expression().Kind != ast.KindThisKeyword || init.Name().Text() != methodName {
		return false
	}
	for _, signature := range b.c.GetSignaturesOfType(b.c.GetTypeAtLocation(init), checker.SignatureKindCall) {
		method := signature.Declaration()
		if method != nil && method.Kind == ast.KindMethodDeclaration && len(method.Parameters()) == 0 &&
			len(method.TypeParameters()) == 0 && method.Type() != nil && (async || method.Type().Kind == ast.KindVoidKeyword) &&
			!ast.HasModifier(method, ast.ModifierFlagsStatic|ast.ModifierFlagsPrivate|ast.ModifierFlagsProtected) {
			return !async || b.dotnetClassType(b.c.GetTypeFromTypeNode(method.Type())) == b.taskClass(taskNamespace, "ValueTask")
		}
	}
	return false
}

// The generated Symbol.dispose property has the signature of the actual
// CLR Dispose method, including explicit implementations via IDisposable.
func (b *irBuilder) dotnetDisposer(n *ast.Node) dotnetCall {
	return b.dotnetDisposerType(b.c.GetTypeAtLocation(n))
}

func (b *irBuilder) dotnetDisposerType(typ *checker.Type) dotnetCall {
	owner := b.dotnetClassType(typ)
	if owner == 0 {
		return dotnetCall{}
	}
	for _, property := range b.c.GetPropertiesOfType(typ) {
		for _, decl := range property.Declarations {
			if decl.Parent == nil || b.dotnetClasses[decl.Parent] == 0 || decl.Name() == nil ||
				decl.Name().Kind != ast.KindComputedPropertyName || !b.isWellKnownSymbol(decl.Name().Expression(), "dispose") {
				continue
			}
			propertyType := b.c.GetTypeOfSymbol(property)
			if b.dotnetDisposeAlias(decl) {
				propertyType = b.c.GetTypeAtLocation(decl.Initializer())
			}
			for _, signature := range b.c.GetSignaturesOfType(propertyType, checker.SignatureKindCall) {
				method := signature.Declaration()
				if len(signature.Parameters()) == 0 && b.dotnetImports[method] != 0 && method.Name().Text() == "Dispose" {
					return dotnetCall{method: b.dotnetImports[method], owner: owner}
				}
			}
		}
	}
	return dotnetCall{}
}

func (b *irBuilder) resourceReference(n *ast.Node, binding int) int {
	local := b.nodes[binding-1]
	value := b.node(3, n, b.texts[local.name-1])
	b.nodes[value-1].symbol = local.symbol
	b.nodes[value-1].typ = local.typ
	return value
}

func (b *irBuilder) disposeResource(n *ast.Node, binding int, call dotnetCall, typ *checker.Type) int {
	receiver := b.resourceReference(n, binding)
	invoke := b.dotnetCallNode(n, "(", call)
	b.nodes[invoke-1].children = receiver
	b.nodes[invoke-1].typ = b.typ(b.c.GetVoidType())
	dispose := b.expressionStatement(n, invoke)

	if b.c.GetPropertyOfType(typ, "__tsnetValueType") != nil {
		return b.usingBlock(n, dispose)
	}
	// CLR callers may supply null even for a non-nullable reference.
	value := b.resourceReference(n, binding)
	missing := b.node(21, n, "null")
	b.nodes[missing-1].typ = b.typ(b.c.GetNullType())
	present := b.node(7, n, "!==")
	b.nodes[present-1].left, b.nodes[present-1].right = value, missing
	b.nodes[present-1].typ = b.typ(b.c.GetBooleanType())
	check := b.node(15, n, "if")
	b.nodes[check-1].left, b.nodes[check-1].right = present, dispose
	return b.usingBlock(n, check)
}

func (b *irBuilder) dotnetDisposers(statements []*ast.Node) map[*ast.Node]dotnetCall {
	disposers := map[*ast.Node]dotnetCall{}
	for _, statement := range statements {
		if statement.Kind != ast.KindVariableStatement {
			continue
		}
		list := statement.AsVariableStatement().DeclarationList
		flags := ast.GetCombinedNodeFlags(list)
		if flags&ast.NodeFlagsUsing == 0 {
			continue
		}
		if flags&ast.NodeFlagsAwaitUsing == ast.NodeFlagsAwaitUsing {
			return nil
		}
		for _, decl := range list.AsVariableDeclarationList().Declarations.Nodes {
			if synchronousNullBinding(decl, flags) {
				continue
			}
			call := b.dotnetDisposer(decl.Name())
			if call.method == 0 {
				return nil
			}
			disposers[decl] = call
		}
	}
	if len(disposers) == 0 {
		return nil
	}

	return disposers
}

type usingScope struct {
	builder            *irBuilder
	disposers          map[*ast.Node]dotnetCall
	first, last, block int
}

func (s *usingScope) append(id int) {
	if id == 0 {
		return
	}
	if s.last != 0 {
		s.builder.nodes[s.last-1].next = id
	} else if s.block != 0 {
		s.builder.nodes[s.block-1].children = id
	} else {
		s.first = id
	}
	s.last = id
}

func (s *usingScope) acquire(statement *ast.Node) bool {
	if s.disposers == nil || statement.Kind != ast.KindVariableStatement ||
		!needsUsingStack(statement.AsVariableStatement().DeclarationList) {
		return false
	}
	// Each acquisition is outside its own try and inside the previous one.
	// A failed initializer therefore cleans up only the earlier resources.
	b := s.builder
	for _, decl := range statement.AsVariableStatement().DeclarationList.AsVariableDeclarationList().Declarations.Nodes {
		previous := b.managedUsing
		b.managedUsing = decl
		binding := b.lower(decl)
		b.managedUsing = previous
		s.append(binding)
		dispose, ok := s.disposers[decl]
		if !ok {
			continue
		}
		cleanup := b.disposeResource(decl, binding, dispose, b.c.GetTypeAtLocation(decl.Name()))
		protected := b.node(51, decl, "try")
		s.append(protected)
		s.block, s.last = b.usingBlock(decl, 0), 0
		b.nodes[protected-1].left, b.nodes[protected-1].third = s.block, cleanup
	}
	return true
}

func (b *irBuilder) newUsingStack() int {
	b.symbols = append(b.symbols, irSymbol{name: b.text("using resources"), typ: b.typ(b.c.GetAnyType())})
	return len(b.symbols)
}
func (b *irBuilder) usingReference(n *ast.Node, symbol int) int {
	id := b.node(3, n, "using resources")
	b.nodes[id-1].symbol = symbol
	b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
	return id
}
func (b *irBuilder) usingBlock(n *ast.Node, head int) int {
	id := b.node(12, n, "{")
	b.nodes[id-1].name = b.text("scope")
	b.nodes[id-1].children = head
	return id
}
func (b *irBuilder) registerUsingBinding(n *ast.Node, row *irNode) {
	if n.Kind != ast.KindVariableDeclaration {
		return
	}
	flags := ast.GetCombinedNodeFlags(n)
	if flags&ast.NodeFlagsUsing == 0 {
		return
	}
	if flags&ast.NodeFlagsAwaitUsing == ast.NodeFlagsAwaitUsing && (b.awaitReturnOwner == nil || awaitOwner(n) != b.awaitReturnOwner) {
		b.unsupported(n)
	}

	parent := n.Parent
	if b.managedUsing == n || synchronousNullBinding(n, flags) {
		row.constant = 1
		return
	}
	// Iteration binds the value before entering its per-iteration cleanup scope.
	if parent != nil && parent.Parent != nil && parent.Parent.Kind == ast.KindForOfStatement {
		row.constant = 1
		return
	}
	if parent == nil || parent.Parent == nil || b.usingStack == 0 {
		b.unsupported(n)
	}
	if b.usingFor == nil || parent.Parent != b.usingFor {
		if parent.Parent.Kind != ast.KindVariableStatement {
			b.unsupported(n)
		}
		scope := parent.Parent.Parent
		if scope == nil || (scope.Kind != ast.KindBlock && scope.Kind != ast.KindSourceFile && scope.Kind != ast.KindModuleBlock) {
			b.unsupported(n)
		}
	}
	row.left = b.builtinCall(n, b.usingAddName(flags, b.usingStack), b.usingReference(n, b.usingStack), row.left)
	row.constant = 1
}
func (b *irBuilder) wrapUsing(n *ast.Node, stack, body int) int {
	declaration := b.node(13, n, "using resources")
	b.nodes[declaration-1].symbol = stack
	b.nodes[declaration-1].typ = b.typ(b.c.GetAnyType())
	b.nodes[declaration-1].constant = 1
	b.nodes[declaration-1].left = b.builtinCall(n, "__usingStack")
	caught := b.node(52, n, "caught")
	b.nodes[caught-1].typ = b.typ(b.c.GetAnyType())
	b.symbols = append(b.symbols, irSymbol{name: b.text("using error"), typ: b.typ(b.c.GetAnyType())})
	errorSymbol := len(b.symbols)
	binding := b.node(13, n, "let")
	b.nodes[binding-1].symbol = errorSymbol
	b.nodes[binding-1].typ = b.typ(b.c.GetAnyType())
	b.nodes[binding-1].left = caught
	record := b.expressionStatement(n, b.builtinCall(n, "__usingError", b.usingReference(n, stack), b.usingReference(n, errorSymbol)))
	b.nodes[binding-1].next = record
	disposeName := "__usingDispose"
	if b.usingAsync[stack] {
		disposeName = "__usingDisposeAsync"
	}
	disposal := b.builtinCall(n, disposeName, b.usingReference(n, stack))
	if b.usingAsync[stack] {
		awaited := b.node(rawAsyncAwait, n, "await disposal")
		b.nodes[awaited-1].typ = b.typ(b.c.GetAnyType())
		b.nodes[awaited-1].left = disposal
		disposal = awaited
	}
	dispose := b.expressionStatement(n, disposal)
	protected := b.node(51, n, "try")
	bodyBlock := b.usingBlock(n, body)
	// Module bindings stay module bindings inside the cleanup wrapper; they
	// must not become captures of an artificial nested lexical scope.
	if n.Kind == ast.KindSourceFile {
		b.nodes[bodyBlock-1].name = 0
	}
	b.nodes[protected-1].left = bodyBlock
	b.nodes[protected-1].right = b.usingBlock(n, binding)
	b.nodes[protected-1].third = b.usingBlock(n, dispose)
	b.nodes[declaration-1].next = protected
	return declaration
}

func (b *irBuilder) lowerUsingFor(n *ast.Node) int {
	previousStack, previousLoop := b.usingStack, b.usingFor
	b.usingStack, b.usingFor = b.newUsingStack(), n
	defer func() { b.usingStack, b.usingFor = previousStack, previousLoop }()
	body := b.lower(n)
	return b.usingBlock(n, b.wrapUsing(n, b.usingStack, body))
}

func (b *irBuilder) lowerUsingIteration(n *ast.Node, binding int) int {
	loop := n.AsForInOrOfStatement()
	if ast.GetCombinedNodeFlags(loop.Initializer)&ast.NodeFlagsAwaitUsing != ast.NodeFlagsAwaitUsing &&
		b.vectorType(b.c.GetTypeAtLocation(loop.Expression), 0) != 0 {
		decl := loop.Initializer.AsVariableDeclarationList().Declarations.Nodes[0]
		return b.disposeIteration(decl, binding, b.lower(loop.Statement))
	}
	previous := b.usingStack
	b.usingStack = b.newUsingStack()
	defer func() { b.usingStack = previous }()
	if binding == 0 || b.nodes[binding-1].kind != 13 || b.nodes[binding-1].symbol == 0 {
		b.unsupported(n)
	}
	// The loop has already assigned this iteration's value to the binding.
	reference := b.usingReference(n, b.nodes[binding-1].symbol)
	add := b.expressionStatement(n, b.builtinCall(n, b.usingAddName(ast.GetCombinedNodeFlags(n.AsForInOrOfStatement().Initializer), b.usingStack), b.usingReference(n, b.usingStack), reference))
	body := b.lower(n.AsForInOrOfStatement().Statement)
	b.nodes[add-1].next = body
	return b.usingBlock(n, b.wrapUsing(n, b.usingStack, add))
}

func (b *irBuilder) usingAddName(flags ast.NodeFlags, stack int) string {
	if flags&ast.NodeFlagsAwaitUsing == ast.NodeFlagsAwaitUsing {
		if b.usingAsync == nil {
			b.usingAsync = map[int]bool{}
		}
		b.usingAsync[stack] = true
		return "__usingAddAsync"
	}
	return "__usingAdd"
}
