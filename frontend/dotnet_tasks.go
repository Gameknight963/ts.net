package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

type taskExport struct {
	result, task int
}

func (b *irBuilder) taskClass(module, name string) int {
	for decl, id := range b.dotnetClasses {
		if id >= dotnetLocal || decl.Kind != ast.KindClassDeclaration || decl.Name().Text() != name {
			continue
		}
		if decl.Parent.Parent.Name().Text() == "dotnet:"+module {
			return id
		}
	}
	panic("managed async functions require System.Runtime.dll")
}

func (b *irBuilder) taskInstantiation(definition int, arguments ...int) int {
	if b.dotnetInstances == nil {
		b.dotnetInstances = map[*checker.Type]int{}
		b.dotnetTypeArguments = map[int][]int{}
	}
	id := dotnetArray + len(b.dotnetArrays)
	b.dotnetArrays = append(b.dotnetArrays, dotnetArrayType{element: definition})
	b.dotnetTypeArguments[id] = arguments
	return id
}

const taskNamespace = "System.Threading.Tasks"

func (b *irBuilder) registerTaskExport(n *ast.Node, symbol int) {
	if len(n.TypeParameters()) != 0 || n.Type() == nil || n.Type().Kind != ast.KindTypeReference || len(n.Type().TypeArguments()) != 1 {
		panic("managed async functions require an explicit Promise<T> return type")
	}
	typ := b.c.GetTypeFromTypeNode(n.Type())
	if typ.Symbol() == nil || typ.Symbol().Name != "Promise" {
		panic("managed async functions require Promise<T>")
	}
	argument := n.Type().TypeArguments()[0]
	signature := taskExport{}
	if argument.Kind == ast.KindVoidKeyword {
		signature.task = b.taskClass(taskNamespace, "Task")
	} else {
		signature.result = b.explicitDotnetArgument(argument)
		signature.task = b.taskInstantiation(b.taskClass(taskNamespace, "Task_1"), signature.result)
	}
	if b.dotnetAsync == nil {
		b.dotnetAsync = map[*ast.Node]taskExport{}
	}
	b.dotnetAsync[n] = signature
	b.dotnetTypes[symbol] = dotnetBindingType{kind: signature.task}
}

func (a taskExport) invoke(b *irBuilder, n *ast.Node, operation string, input int, values ...int) int {
	call := dotnetCall{taskOperation: operation}
	if input != 0 {
		call.arguments = append(call.arguments, input)
	}
	if a.result != 0 {
		call.arguments = append(call.arguments, a.result)
	}
	id := b.dotnetCallNode(n, "(", call)
	b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
	if len(values) != 0 {
		b.nodes[id-1].children = values[0]
		for i, value := range values[1:] {
			b.nodes[values[i]-1].next = value
		}
	}
	ret := b.node(14, n, "return")
	b.nodes[ret-1].left = id
	return ret
}

// The prefix runs synchronously. Exceptions before suspension must still be
// observed on the returned Task, including OperationCanceledException.
func (a taskExport) lower(b *irBuilder, n *ast.Node) int {
	for _, p := range n.Parameters() {
		if ref := b.dotnetTypes[b.symbol(p.Name())]; ref.mode != 0 && ref.mode != dotnetNullable {
			panic("managed async functions cannot take reference or pointer parameters")
		}
	}
	body := a.statements(b, n, n.Body().AsBlock().Statements.Nodes)
	typ := b.typ(b.c.GetAnyType())
	name := b.text("async error")
	b.symbols = append(b.symbols, irSymbol{name: name, typ: typ})
	symbol := len(b.symbols)
	b.dotnetTypes[symbol] = dotnetBindingType{kind: b.taskClass("System", "Exception")}
	caught := b.node(52, n, "caught")
	b.nodes[caught-1].typ, b.nodes[caught-1].symbol = typ, symbol
	binding := b.node(13, n, "let")
	b.nodes[binding-1].name, b.nodes[binding-1].symbol = name, symbol
	b.nodes[binding-1].typ, b.nodes[binding-1].left = typ, caught
	failure := a.invoke(b, n, "Fail", 0, b.resourceReference(n, binding))
	b.nodes[binding-1].next = failure
	handler := b.node(12, n, "{")
	b.nodes[handler-1].children = binding
	b.nodes[handler-1].name = b.text("scope")
	protected := b.node(51, n, "try")
	b.nodes[protected-1].left, b.nodes[protected-1].right = body, handler
	outer := b.node(12, n, "{")
	b.nodes[outer-1].children = protected
	return outer
}

func (a taskExport) statements(b *irBuilder, n *ast.Node, statements []*ast.Node) int {
	block := b.node(12, n, "{")
	b.nodes[block-1].name = b.text("scope")
	last := 0
	appendNode := func(id int) {
		if id == 0 {
			return
		}
		if last == 0 {
			b.nodes[block-1].children = id
		} else {
			b.nodes[last-1].next = id
		}
		last = id
	}
	for i, statement := range statements {
		var binding, expression *ast.Node
		switch statement.Kind {
		case ast.KindVariableStatement:
			declarations := statement.AsVariableStatement().DeclarationList
			list := declarations.AsVariableDeclarationList().Declarations.Nodes
			if ast.GetCombinedNodeFlags(declarations)&ast.NodeFlagsUsing != 0 {
				if ast.GetCombinedNodeFlags(declarations)&ast.NodeFlagsAwaitUsing != ast.NodeFlagsAwaitUsing {
					panic("expected await using for a managed async resource")
				}
				appendNode(a.resources(b, statement, list, statements[i+1:]))
				return block
			}
			if len(list) == 1 {
				binding = list[0]
				expression = binding.Initializer()
			}
		case ast.KindExpressionStatement, ast.KindReturnStatement:
			expression = statement.Expression()
		}
		if statement.Kind == ast.KindReturnStatement {
			appendNode(a.returnStatement(b, statement))
			return block
		}
		if expression != nil {
			expression = ast.SkipParentheses(expression)
		}
		if expression != nil && expression.Kind == ast.KindAwaitExpression {
			input, task := b.taskInput(expression)
			next := a.continuation(b, expression, binding, input, func() int { return a.statements(b, expression, statements[i+1:]) })
			method := "Then"
			if a.result == 0 {
				method = "ThenVoid"
			}
			appendNode(a.invoke(b, statement, method, input, task, next))
			return block
		}
		if expressionHasAwait(statement) {
			panic("managed await requires a separate statement, variable initializer or return")
		}
		appendNode(b.lower(statement))
		if statement.Kind == ast.KindThrowStatement {
			return block
		}
	}
	if a.result != 0 {
		panic("expected a managed async return value")
	}
	appendNode(a.invoke(b, n, "get_CompletedTask", 0))
	return block
}

func (a taskExport) returnStatement(b *irBuilder, statement *ast.Node) int {
	expression := statement.Expression()
	if expression != nil {
		expression = ast.SkipParentheses(expression)
		if expression.Kind == ast.KindAwaitExpression {
			input, task := b.taskInput(expression)
			if input != a.result {
				panic("awaited value does not match the declared CLR result")
			}
			return a.invoke(b, statement, "Wait", 0, task)
		}
		if expressionHasAwait(expression) {
			panic("managed await requires a separate statement, variable initializer or return")
		}
	}
	if a.result == 0 {
		if expression != nil {
			panic("expected a void return in managed async function")
		}
		return a.invoke(b, statement, "get_CompletedTask", 0)
	}
	if expression == nil {
		panic("missing managed async return value")
	}
	return a.invoke(b, statement, "FromResult", 0, b.lower(expression))
}

func (b *irBuilder) taskInput(await *ast.Node) (int, int) {
	value := ast.SkipParentheses(await.Expression())
	if value.Kind == ast.KindCallExpression {
		if signature := b.c.GetResolvedSignature(value); signature != nil {
			if callee, ok := b.dotnetAsync[signature.Declaration()]; ok {
				return callee.result, b.lower(value)
			}
		}
	}
	typ := b.c.GetTypeAtLocation(value)
	kind := b.dotnetClassType(typ)
	definition := kind
	input := 0
	if kind >= dotnetArray {
		definition = b.dotnetArrays[kind-dotnetArray].element
		if args := b.dotnetTypeArguments[kind]; len(args) == 1 {
			input = args[0]
		}
	}
	task, valueTask := "Task", "ValueTask"
	if input != 0 {
		task, valueTask = "Task_1", "ValueTask_1"
	}
	if definition == b.taskClass(taskNamespace, task) {
		return input, b.lower(value)
	}
	if definition == b.taskClass(taskNamespace, valueTask) {
		for decl, id := range b.dotnetImports {
			if decl.Kind == ast.KindMethodDeclaration && decl.Name().Text() == "AsTask" && b.dotnetClasses[decl.Parent] == definition {
				child := b.lower(value)
				call := b.dotnetCallNode(await, "(", dotnetCall{owner: kind, method: id})
				b.nodes[call-1].children = child
				b.nodes[call-1].typ = b.typ(b.c.GetAnyType())
				return input, call
			}
		}
	}
	panic("expected a CLR Task or ValueTask in managed await")
}

func (a taskExport) resources(b *irBuilder, n *ast.Node, resources, rest []*ast.Node) int {
	if len(resources) == 0 {
		return a.statements(b, n, rest)
	}
	decl := resources[0]
	if decl.Name().Kind != ast.KindIdentifier || expressionHasAwait(decl.Initializer()) {
		panic("await using requires an identifier and a separate acquisition")
	}
	if b.c.GetPropertyOfType(b.c.GetTypeAtLocation(decl.Name()), "__tsnetValueType") != nil {
		panic("await using requires a shared IAsyncDisposable reference")
	}
	previous := b.managedUsing
	b.managedUsing = decl
	binding := b.lower(decl)
	b.managedUsing = previous
	body := a.continuation(b, n, nil, 0, func() int { return a.resources(b, n, resources[1:], rest) })
	ret := a.invoke(b, decl, "Using", 0, b.resourceReference(decl, binding), body)
	b.nodes[binding-1].next = ret
	block := b.node(12, n, "{")
	b.nodes[block-1].name, b.nodes[block-1].children = b.text("scope"), binding
	return block
}

func (a taskExport) continuation(b *irBuilder, n, binding *ast.Node, input int, lowerBody func() int) int {
	typ := b.typ(b.c.GetAnyType())
	function := b.node(19, n, "async continuation")
	name := b.text("async continuation")
	b.symbols = append(b.symbols, irSymbol{name: name, typ: typ, function: function})
	symbol := len(b.symbols)
	b.nodes[function-1].symbol, b.nodes[function-1].typ, b.nodes[function-1].name = symbol, typ, name
	b.nodes[function-1].next = b.functions
	b.functions = function
	b.dotnetTypes[symbol] = dotnetBindingType{kind: a.task}
	var delegate int
	if input != 0 {
		argumentType := b.typ(b.c.GetTypeAtLocation(n))
		var parameter int
		if binding != nil {
			if binding.Name().Kind != ast.KindIdentifier {
				panic("managed await requires an identifier binding")
			}
			parameter = b.symbol(binding.Name())
		} else {
			b.symbols = append(b.symbols, irSymbol{name: b.text("ignored"), typ: argumentType})
			parameter = len(b.symbols)
		}
		b.dotnetTypes[parameter] = dotnetBindingType{kind: input}
		id := b.node(13, n, "parameter")
		b.nodes[id-1].typ, b.nodes[id-1].symbol, b.nodes[id-1].name = argumentType, parameter, b.symbols[parameter-1].name
		b.nodes[function-1].children = id
		delegate = b.taskInstantiation(b.taskClass("System", "Func_2"), input, a.task)
	} else {
		if binding != nil {
			panic("cannot store a void await result")
		}
		delegate = b.taskInstantiation(b.taskClass("System", "Func"), a.task)
	}
	body := lowerBody()
	b.nodes[function-1].left = body
	id := b.dotnetCallNode(n, "(", dotnetCall{local: symbol, delegateType: delegate})
	b.nodes[id-1].typ = typ
	return id
}
