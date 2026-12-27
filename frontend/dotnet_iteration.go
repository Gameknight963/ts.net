package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

// The iterator declaration's explicit this parameter identifies the constructed
// IEnumerable<T> even when the concrete class hides GetEnumerator.
func (b *irBuilder) enumerableContract(source *checker.Type) *checker.Type {
	var contract *checker.Type
	for _, property := range b.c.GetPropertiesOfType(source) {
		for _, decl := range property.Declarations {
			if decl.Kind != ast.KindMethodSignature || b.dotnetClasses[decl.Parent] == 0 ||
				decl.Name().Kind != ast.KindComputedPropertyName || !b.isWellKnownSymbol(decl.Name().Expression(), "iterator") {
				continue
			}
			for _, signature := range b.c.GetSignaturesOfType(b.c.GetTypeOfSymbol(property), checker.SignatureKindCall) {
				if signature.ThisParameter() == nil {
					continue
				}
				candidate := b.c.GetTypeOfSymbol(signature.ThisParameter())
				if contract != nil && candidate != contract {
					panic("select one CLR IEnumerable<T> interface before iteration")
				}
				contract = candidate
			}
		}
	}
	return contract
}

func (b *irBuilder) enumeratorMethod(owner *checker.Type, name string) (dotnetCall, *checker.Type) {
	property := b.c.GetPropertyOfType(owner, name)
	if property == nil {
		return dotnetCall{}, nil
	}
	for _, signature := range b.c.GetSignaturesOfType(b.c.GetTypeOfSymbol(property), checker.SignatureKindCall) {
		method := b.dotnetImports[signature.Declaration()]
		if method == 0 || len(signature.Parameters()) != 0 {
			continue
		}
		result := b.c.GetReturnTypeOfSignature(signature)
		if name == "GetEnumerator" && b.c.GetPropertyOfType(result, "Current") == nil {
			continue
		}
		return dotnetCall{method: method, owner: b.dotnetClassType(owner)}, result
	}
	return dotnetCall{}, nil
}

func (b *irBuilder) dotnetForOf(n *ast.Node) int {
	s := n.AsForInOrOfStatement()
	if s.AwaitModifier != nil || s.Initializer.Kind != ast.KindVariableDeclarationList {
		return 0
	}
	flags := ast.GetCombinedNodeFlags(s.Initializer)
	if flags&ast.NodeFlagsAwaitUsing == ast.NodeFlagsAwaitUsing || flags&ast.NodeFlagsBlockScoped == 0 {
		return 0
	}
	declarations := s.Initializer.AsVariableDeclarationList().Declarations.Nodes
	if len(declarations) != 1 || declarations[0].Name().Kind != ast.KindIdentifier {
		return 0
	}
	source := b.c.GetTypeAtLocation(s.Expression)
	if source.Symbol() == nil {
		return 0
	}
	contract := b.enumerableContract(source)
	if contract == nil {
		return 0
	}
	acquire, cursor := b.enumeratorMethod(contract, "GetEnumerator")
	if cursor == nil {
		panic("missing generic CLR GetEnumerator")
	}
	move, result := b.enumeratorMethod(cursor, "MoveNext")
	dispose := b.dotnetDisposerType(cursor)
	current := b.c.GetPropertyOfType(cursor, "Current")
	get := dotnetCall{owner: b.dotnetClassType(cursor)}
	for _, declaration := range current.Declarations {
		if declaration.Kind == ast.KindGetAccessor {
			get.method = b.dotnetImports[declaration]
			break
		}
	}
	if move.method == 0 || dispose.method == 0 || get.method == 0 {
		panic("incomplete CLR enumerator contract")
	}

	invoke := func(call dotnetCall, receiver int, typ *checker.Type) int {
		id := b.dotnetCallNode(n, "(", call)
		b.nodes[id-1].children = receiver
		b.nodes[id-1].typ = b.typ(typ)
		return id
	}
	init := invoke(acquire, b.lower(s.Expression), cursor)
	name := b.text("CLR enumerator")
	typ := b.typ(cursor)
	b.symbols = append(b.symbols, irSymbol{name: name, typ: typ})
	symbol := len(b.symbols)
	b.dotnetTypes[symbol] = dotnetBindingType{kind: get.owner}
	binding := b.node(13, n, "const")
	b.nodes[binding-1].name, b.nodes[binding-1].symbol = name, symbol
	b.nodes[binding-1].typ, b.nodes[binding-1].left, b.nodes[binding-1].constant = typ, init, 1
	ref := func() int { return b.resourceReference(n, binding) }

	loop := b.node(16, n, "while")
	condition := invoke(move, ref(), result)
	b.beginControl(n, loop, true)
	decl := declarations[0]
	item := b.lower(decl)
	read := invoke(get, ref(), b.c.GetTypeOfSymbol(current))
	b.nodes[item-1].left = read
	body := b.lower(s.Statement)
	b.endControl()
	if flags&ast.NodeFlagsUsing != 0 {
		body = b.disposeIteration(decl, item, body)
	}
	b.nodes[item-1].next = body
	scope := b.usingBlock(n, item)
	b.nodes[loop-1].left, b.nodes[loop-1].right = condition, scope
	protected := b.node(51, n, "try")
	region := b.usingBlock(n, loop)
	cleanup := b.disposeResource(n, binding, dispose, cursor)
	b.nodes[protected-1].left, b.nodes[protected-1].third = region, cleanup
	b.nodes[binding-1].next = protected
	return b.usingBlock(n, binding)
}

func (b *irBuilder) disposeIteration(decl *ast.Node, item, body int) int {
	cleanup := b.dotnetDisposer(decl.Name())
	if cleanup.method == 0 {
		panic("expected a CLR disposable iteration variable")
	}
	release := b.disposeResource(decl, item, cleanup, b.c.GetTypeAtLocation(decl.Name()))
	wrapped := b.node(51, decl, "try")
	region := b.usingBlock(decl, body)
	b.nodes[wrapped-1].left, b.nodes[wrapped-1].third = region, release
	return wrapped
}
