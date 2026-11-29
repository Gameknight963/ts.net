export {};
const events: string[] = [];
function initial(): number { events.push("default"); return 3; }
function* values(value = initial()): Generator<number, number, number> {
    var value: number;
    events.push("body");
    try { const input = yield value; yield input + value; return value + 1; }
    finally { events.push("finally"); }
}
const first = values();
console.log(events.join("|"));
console.log(first.next().value, first.next(4).value, first.next(0).value, first.next(0).done);
console.log(events.join("|"));
function* parameter([value = 2]: number[] = [], read = () => value): Generator<number, void, unknown> {
    var value: number;
    yield read() + value;
    value = 9;
    yield read() + value;
}
const parameters = parameter(); console.log(parameters.next().value, parameters.next().value);
const early = values(); console.log(early.return(8).value, events.join("|"));
const thrown = values(); try { thrown.throw("early"); } catch (error) { console.log(String(error), events.join("|")); }
function* delegate(): Generator<number, number, unknown> { yield* [1, 2]; return 3; }
const delegated = delegate(); console.log(delegated.next().value, delegated.next().value, delegated.next().value);
const selected: number[] = [];
for (const value of values(7) as Iterable<number>) { selected.push(value); break; }
console.log(selected.join(","), events.join("|"));
const named = function* self(value: number): Generator<number, void, unknown> {
    yield value;
    if (value > 0) yield* self(value - 1);
};
console.log(Array.from(named(2)).join(","), named.name, Object.hasOwn(named, "prototype"));
try { new (named as any)(1); } catch (error: any) { console.log(error.name); }
function fail(): number { events.push("bad-default"); throw "default-error"; }
function* badDefault(value = fail()): Generator<number, void, unknown> { yield value; }
try { badDefault(); } catch (error) { console.log(String(error)); }
function* badBody(): Generator<number, void, unknown> { throw "body-error"; }
const failure = badBody(); console.log("body created");
try { failure.next(); } catch (error) { console.log(String(error)); }
class Holder {
    value = 3;
    *method(this: Holder, input: number): Generator<number, void, unknown> { yield this.value + arguments[0]; }
}
console.log(new Holder().method(4).next().value);
function* defining(): Generator<string, number, string> {
    class Defined { [yield "key"]() { return 12; } }
    return (new Defined() as any).method();
}
const defined = defining(); console.log(defined.next().value, defined.next("method").value);
