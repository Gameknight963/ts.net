/// <reference lib="esnext.disposable" />
export {};
const events: string[] = [];
function resource(name: string, failing = false): Disposable {
    return { [Symbol.dispose]() { events.push(name); if (failing) throw name; } };
}
function normal(): number { using first = resource("first"); using second = resource("second"); return 7; }
console.log(normal(), events.join("|")); events.length = 0;
for (let i = 0; i < 3; i++) { using value = resource("loop" + i); if (i === 0) continue; break; }
console.log(events.join("|")); events.length = 0;
const original = resource("captured");
{ using value = original; original[Symbol.dispose] = () => events.push("replacement"); }
console.log(events.join("|")); events.length = 0;
try { using first = resource("acquired"); using invalid = 1 as any; }
catch (error: any) { console.log(error.name, events.join("|")); } events.length = 0;
try { using value = resource("dispose-error", true); throw undefined; }
catch (error: any) { console.log(error.name, error.error, error.suppressed === undefined); }
{ using empty = null; using absent = undefined; }
const stack = new DisposableStack(); stack.defer(() => events.push("deferred")); stack.use(resource("stack")); stack.dispose(); stack.dispose();
console.log(stack.disposed, events.join("|"));
function* owned(): Generator<number, void, unknown> { using value = resource("generator"); yield 1; yield 2; }
const generator = owned(); generator.next(); generator.return(); console.log(events.join("|"));
