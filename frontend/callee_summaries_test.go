package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
	"testing"
)

func TestCalleeSummaryLateProvider(t *testing.T) {
	source := `function leaf(){return 1;} function second():any{return leaf;}
 const registry:{factory:()=>any}={factory:second};
 function first():any{return (registry as any).factory();} const probe=first();`
	withReflectionProgram(t, source, func(b *irBuilder, file *ast.SourceFile) {
		b.invalidateCalleeSummaries()
		requireCallees(t, b, file, []string{"leaf"})
		if len(b.calleeSummaries.queries) < 2 {
			t.Fatal("fixture did not require a late provider")
		}
	})
}
func TestCalleeSummarySelectors(t *testing.T) {
	source := `function left(){return 1;} function right(){return 2;}
 function make():any{return {a:left,b:right};}
 const holders:any={get a(){return make().a},get b(){return make().b}};
 const key:string='a'; const probe=holders[key];`
	withReflectionProgram(t, source, func(b *irBuilder, file *ast.SourceFile) {
		b.invalidateCalleeSummaries()
		requireCallees(t, b, file, []string{"left", "right"})
	})
}
func TestCalleeSummaryCycles(t *testing.T) {
	source := `function leaf(){return 1;}
 const functions:{a:()=>any,b:()=>any}={a:()=>functions.b(),b:()=>Math.random()>0.5?functions.a():leaf};
 const probe=functions.a();`
	withReflectionProgram(t, source, func(b *irBuilder, file *ast.SourceFile) {
		b.invalidateCalleeSummaries()
		requireCallees(t, b, file, []string{"leaf"})
	})
}
func TestCalleeSummarySourceGrowth(t *testing.T) {
	// The first indirect call asks for the result before the second call connects
	// identity's parameter. A cached empty result must not survive that new edge.
	source := `function leaf(){return 1;} function identity(value:any){return value;}
 const alias:any=identity;function get():any{return invoke(alias,leaf);}
 const probe:any=get();probe();
 function invoke(f:any,value:any):any{return f(value);}`
	withReflectionProgram(t, source, func(b *irBuilder, file *ast.SourceFile) { requireCallees(t, b, file, []string{"leaf"}) })
}
func TestCalleeSummaryGenericDeclaration(t *testing.T) {
	source := `function leaf<T>(value:T):T{return value;}
 const values={a:leaf<number>,b:leaf<string>};const key:keyof typeof values='a';const probe=values[key];`
	withReflectionProgram(t, source, func(b *irBuilder, file *ast.SourceFile) {
		b.invalidateCalleeSummaries()
		requireCallees(t, b, file, []string{"leaf"})
		query := b.calleeSummaries.queries[file.Locals["probe"].ValueDeclaration.Initializer()]
		if len(query.values) != 1 || len(query.values[0].Parameters()) != 1 || query.values[0].Parameters()[0].ValueDeclaration == nil {
			t.Fatal("generic instantiations did not retain one original parameter declaration")
		}
	})
}
func requireCallees(t *testing.T, b *irBuilder, file *ast.SourceFile, want []string) {
	t.Helper()
	symbol := file.Locals["probe"]
	if symbol == nil {
		t.Fatal("probe missing")
	}
	names := map[string]bool{}
	b.indirectSourceSignatures(symbol.ValueDeclaration.Initializer(), func(signature *checker.Signature) {
		if signature.Target() != nil {
			t.Fatal("summary retained an instantiated signature")
		}
		declaration := signature.Declaration()
		if declaration != nil && declaration.Name() != nil {
			names[declaration.Name().Text()] = true
		}
	})
	for _, name := range want {
		if !names[name] {
			t.Errorf("missing callee %s; got %v", name, names)
		}
	}
}
