export {};
function numeric(_value: any, context: any): any {
    const initialize = function(value: any): any { console.log("original", String(context.name), value.name); return 123; };
    return context.kind === "accessor" ? { init: initialize } : initialize;
}
function replace(_value: any, context: any): any {
    return function(value: any): any {
        console.log("replacement input", String(context.name), value.name);
        return function replacement() { return 9; };
    };
}
const symbol = Symbol("field");
class Example {
    @numeric field: any = () => 1;
    @numeric #private: any = () => 1;
    @numeric accessor accessor: any = () => 1;
    @numeric accessor #privateAccessor: any = () => 1;
    @numeric [symbol]: any = () => 1;
    @replace changed = () => 1;
    @replace named = function Explicit() { return 1; };
    @numeric anonymousClass: any = class {};
    @numeric namedClass: any = class ExplicitClass {};
    @numeric static field: any = () => 1;
    read() { return [this.#private, this.#privateAccessor]; }
}
const example = new Example();
console.log(example.field, example.accessor, example[symbol], Example.field, example.read().join("|"));
console.log(example.changed.name, example.named.name, example.changed(), example.named());
class Controls {
    plain = () => 1;
    @numeric decorated: any = () => 1;
    following = () => 1;
}
const controls = new Controls(); console.log("controls", controls.plain.name, controls.following());
