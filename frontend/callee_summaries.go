package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

// Summaries union possible source functions independently of a caller's DFS
// exclusions. Re-reading an incomplete provider registers a dependency instead
// of recursively walking the same factories and returned objects again.
type calleeQuery struct {
	source  *ast.Node
	values  []*checker.Signature
	known   map[*ast.Node]bool
	users   []*calleeQuery
	userSet map[*calleeQuery]bool
	queued  bool
}
type calleeSummaries struct {
	builder *irBuilder
	queries map[*ast.Node]*calleeQuery
	pending []*calleeQuery
	current *calleeQuery
}

func (s *calleeSummaries) enqueue(q *calleeQuery) {
	if !q.queued {
		q.queued = true
		s.pending = append(s.pending, q)
	}
}
func (s *calleeSummaries) query(source *ast.Node) *calleeQuery {
	if q := s.queries[source]; q != nil {
		return q
	}
	q := &calleeQuery{source: source, known: map[*ast.Node]bool{}, userSet: map[*calleeQuery]bool{}}
	s.queries[source] = q
	s.enqueue(q)
	return q
}
func (s *calleeSummaries) collect(q *calleeQuery, signature *checker.Signature) {
	for signature.Target() != nil {
		signature = signature.Target()
	}
	declaration := signature.Declaration()
	if declaration == nil || declaration.Body() == nil || q.known[declaration] {
		return
	}
	q.known[declaration] = true
	q.values = append(q.values, signature)
	for _, user := range q.users {
		s.enqueue(user)
	}
}
func (s *calleeSummaries) solve() {
	defer func() { s.current = nil }()
	for len(s.pending) > 0 {
		q := s.pending[0]
		s.pending[0] = nil
		s.pending = s.pending[1:]
		q.queued = false
		s.current = q
		s.builder.walkIndirectSourceSignatures(q.source, map[*ast.Node]bool{}, func(signature *checker.Signature) { s.collect(q, signature) })
	}
	s.pending = nil
}
func (b *irBuilder) invalidateCalleeSummaries() {
	if b.calleeSummaries != nil && b.calleeSummaries.current != nil {
		panic("callee sources changed during summary evaluation")
	}
	b.calleeSummaries = nil
}

// Only completed root queries call external consumers. Parameter-source growth
// can then discard this entire cache without mutating a running evaluation.
func (b *irBuilder) indirectSourceSignatures(source *ast.Node, found func(*checker.Signature)) {
	if source == nil {
		return
	}
	s := b.calleeSummaries
	if s == nil {
		s = &calleeSummaries{builder: b, queries: map[*ast.Node]*calleeQuery{}}
		b.calleeSummaries = s
	}
	q := s.query(source)
	if user := s.current; user != nil {
		if !q.userSet[user] {
			q.userSet[user] = true
			q.users = append(q.users, user)
		}
	} else {
		s.solve()
	}
	for _, signature := range q.values {
		found(signature)
	}
}
