package main

import (
	"context"
	"os"
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
	"github.com/microsoft/typescript-go/internal/compiler"
)

// Resolve a failed lookup against the actual import or receiver. A matching
// spelling in an unrelated TypeScript class is not a CLR diagnostic.
type clrLookup struct {
	Owner  string `json:"owner"`
	Member string `json:"member"`
}

func diagnosticLookups(program *compiler.Program, diagnostic *ast.Diagnostic) []clrLookup {
	file := diagnostic.File()
	if program == nil || file == nil || os.Getenv("TSNET_REFERENCE_TYPES") == "" {
		return nil
	}
	switch diagnostic.Code() {
	case 2305, 2307, 2339, 2345, 2551, 2554, 2694, 2724, 2769:
	default:
		return nil
	}
	var at *ast.Node
	var descend func(*ast.Node) bool
	descend = func(n *ast.Node) bool {
		if n.Pos() > diagnostic.Pos() || n.End() <= diagnostic.Pos() {
			return false
		}
		at = n
		n.ForEachChild(descend)
		return true
	}
	file.AsNode().ForEachChild(descend)
	for node := at; node != nil; node = node.Parent {
		switch node.Kind {
		case ast.KindImportDeclaration:
			clause := node.AsImportDeclaration().ImportClause
			module := node.ModuleSpecifier().Text()
			if clause == nil || !strings.HasPrefix(module, "dotnet:") {
				return nil
			}
			bindings := clause.AsImportClause().NamedBindings
			if bindings == nil {
				return nil
			}
			var result []clrLookup
			if bindings.Kind == ast.KindNamespaceImport {
				c, release := program.GetTypeCheckerForFileExclusive(context.Background(), file)
				defer release()
				alias := c.GetSymbolAtLocation(bindings.Name())
				if alias == nil {
					return nil
				}
				var visit func(*ast.Node) bool
				visit = func(n *ast.Node) bool {
					if n.Kind == ast.KindPropertyAccessExpression && n.Expression().Kind == ast.KindIdentifier &&
						c.GetSymbolAtLocation(n.Expression()) == alias {
						result = append(result, clrLookup{module[7:], n.Name().Text()})
					}
					return n.ForEachChild(visit)
				}
				file.AsNode().ForEachChild(visit)
				return result
			}
			for _, member := range bindings.Elements() {
				if diagnostic.Code() == 2307 || member.Pos() <= diagnostic.Pos() && diagnostic.Pos() < member.End() {
					result = append(result, clrLookup{module[7:], member.AsImportSpecifier().PropertyNameOrName().Text()})
				}
			}
			return result
		case ast.KindCallExpression, ast.KindNewExpression, ast.KindPropertyAccessExpression:
			if node.Kind == ast.KindPropertyAccessExpression && diagnostic.Code() != 2339 && diagnostic.Code() != 2551 {
				continue
			}
			c, release := program.GetTypeCheckerForFileExclusive(context.Background(), file)
			defer release()
			target := node
			if node.Kind != ast.KindPropertyAccessExpression {
				target = node.Expression()
			}
			return lookupClrTarget(c, target, node.Kind == ast.KindNewExpression)
		}
	}
	return nil
}

func lookupClrTarget(c *checker.Checker, target *ast.Node, constructor bool) []clrLookup {
	var symbol *ast.Symbol
	var member string
	if constructor {
		member = ".ctor"
		symbol = c.GetTypeAtLocation(target).Symbol()
	} else if target.Kind == ast.KindPropertyAccessExpression {
		member = target.Name().Text()
		symbol = c.GetTypeAtLocation(target.Expression()).Symbol()
	} else {
		symbol = c.GetSymbolAtLocation(target)
		if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
			symbol = c.GetAliasedSymbol(symbol)
		}
	}
	if symbol == nil {
		return nil
	}
	for _, decl := range symbol.Declarations {
		module := decl
		for module != nil && module.Kind != ast.KindModuleDeclaration {
			module = module.Parent
		}
		if module == nil || !strings.HasPrefix(module.Name().Text(), "dotnet:") {
			continue
		}
		owner := module.Name().Text()[7:]
		if member == "" && decl.Kind == ast.KindFunctionDeclaration {
			return []clrLookup{{owner, decl.Name().Text()}}
		}
		if member == "" {
			continue
		}
		if decl.Kind == ast.KindClassDeclaration || decl.Kind == ast.KindInterfaceDeclaration {
			if owner != "" {
				owner += "."
			}
			owner += decl.Name().Text()
		} else if decl.Kind != ast.KindModuleDeclaration {
			continue
		}
		return []clrLookup{{owner, member}}
	}
	return nil
}
