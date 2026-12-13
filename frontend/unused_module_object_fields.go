package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

type moduleObjectRead struct {
	statement *ast.Node
	property  *ast.Node
}

type moduleObjectInitializer struct {
	value  *ast.Node
	symbol int // Zero when only the effects of the value are needed.
}

func (b *irBuilder) projectModuleObjectRead(node *ast.Node, candidates map[*ast.Node]*ast.Node,
	unused map[*ast.Node][]*ast.Node, fields map[*ast.Node][]moduleObjectField) (moduleObjectRead, bool) {
	if node.Expression().Kind != ast.KindIdentifier || chainNode(node) || !closedNamespaceMemberRead(node) {
		return moduleObjectRead{}, false
	}
	symbol := b.c.GetSymbolAtLocation(node.Expression())
	if symbol == nil || len(symbol.Declarations) != 1 {
		return moduleObjectRead{}, false
	}
	statement := candidates[symbol.Declarations[0]]
	if _, omitted := unused[statement]; !omitted || len(fields[statement]) == 0 ||
		ast.GetSourceFileOfNode(node) != ast.GetSourceFileOfNode(statement) {
		return moduleObjectRead{}, false
	}
	// A function declared after the object can still be called before its
	// initializer. Accept only reads evaluated by a later top-level statement.
	context := node
	for context.Parent != nil && context.Parent.Kind != ast.KindSourceFile {
		if ast.IsFunctionLikeOrClassStaticBlockDeclaration(context) ||
			context.Kind == ast.KindClassExpression || context.Kind == ast.KindClassDeclaration {
			return moduleObjectRead{}, false
		}
		context = context.Parent
	}
	if context.Pos() < statement.End() ||
		(context.Kind != ast.KindVariableStatement && context.Kind != ast.KindExpressionStatement) {
		return moduleObjectRead{}, false
	}

	// These fields have no checked scalar conversion on read. Moving the
	// initializer into an ordinary binding must not add a scalar check.
	if !b.uncheckedObjectValue(node) {
		return moduleObjectRead{}, false
	}
	properties := fields[statement]
	for i := len(properties) - 1; i >= 0; i-- {
		property := properties[i].property
		if property.Kind == ast.KindSpreadAssignment {
			break // A later spread could overwrite the selected property.
		}
		name, known := b.literalPropertyName(property.Name())
		if !known || name != node.Name().Text() {
			continue
		}
		if property.Kind != ast.KindPropertyAssignment || !b.uncheckedObjectValue(property.Initializer()) {
			break
		}
		value := b.unwrapDiscardedObject(property.Initializer())
		if functionExpression(value) || value.Kind == ast.KindClassExpression {
			break // Preserve names inferred from object properties.
		}
		return moduleObjectRead{statement, property}, true
	}
	return moduleObjectRead{}, false
}

func (b *irBuilder) uncheckedObjectValue(node *ast.Node) bool {
	flags := b.c.GetBaseTypeOfLiteralType(b.c.GetTypeAtLocation(node)).Flags()
	return flags&(checker.TypeFlagsAny|checker.TypeFlagsUnknown|checker.TypeFlagsObject) != 0 &&
		flags&checker.TypeFlagsEnumLike == 0
}

func (b *irBuilder) prepareModuleObjectReads(files []*ast.SourceFile, unused map[*ast.Node][]*ast.Node,
	fields map[*ast.Node][]moduleObjectField, projections map[*ast.Node]moduleObjectRead) {
	wanted := map[*ast.Node]map[*ast.Node]bool{}
	for _, read := range projections {
		if _, omitted := unused[read.statement]; !omitted {
			continue // Another live use needs the whole object.
		}
		if wanted[read.statement] == nil {
			wanted[read.statement] = map[*ast.Node]bool{}
		}
		wanted[read.statement][read.property] = true
	}
	if len(wanted) == 0 {
		return
	}
	b.moduleObjectInitializers = map[*ast.Node][]moduleObjectInitializer{}
	b.moduleObjectReads = map[*ast.Node]int{}
	symbols := map[*ast.Node]int{}
	for _, file := range files {
		for _, statement := range file.Statements.Nodes {
			selected := wanted[statement]
			if selected == nil {
				continue
			}
			var initializers []moduleObjectInitializer
			for _, field := range fields[statement] {
				if selected[field.property] {
					value := field.property.Initializer()
					name := singleModuleConst(statement).Name().Text() + "." + field.property.Name().Text()
					typ := b.typ(b.c.GetAnyType())
					b.symbols = append(b.symbols, irSymbol{name: b.text(name), typ: typ})
					symbol := len(b.symbols)
					symbols[field.property] = symbol
					initializers = append(initializers, moduleObjectInitializer{value, symbol})
				} else {
					for _, effect := range unused[statement][field.start:field.end] {
						initializers = append(initializers, moduleObjectInitializer{value: effect})
					}
				}
			}
			b.moduleObjectInitializers[statement] = initializers
		}
	}
	for node, read := range projections {
		if symbol := symbols[read.property]; symbol != 0 {
			b.moduleObjectReads[node] = symbol
		}
	}
}
