export {};
const trace: string[] = [];
function effect(label: string, value: number): number { trace.push(label); return value; }
class Base {
    value = effect("base field", 1);
    constructor(public parameter = effect("base default", 2)) { trace.push("base body"); }
    static value = effect("base static", 3);
}
class Derived extends (trace.push("heritage"), Base) {
    // @ts-expect-error Runtime-computed fields are observed through an any view below.
    ["computed" + effect("key", 4)] = effect("derived field", 5);
    constructor(value = effect("derived default", 6)) { trace.push("before super"); super(value); trace.push("after super"); }
    static value = effect("derived static", 7);
    static { trace.push("static block"); }
}
console.log(trace.join("|"));
trace.length = 0;
const first: any = new Derived();
console.log(trace.join("|"), first.value, first.parameter, first.computed4);
trace.length = 0;
new Derived(8);
console.log(trace.join("|"));
class Replacement { constructor() { return { replaced: 10 }; } }
class Replaced extends Replacement { own = 11; }
const replaced: any = new Replaced();
console.log(replaced.replaced, replaced.own, replaced instanceof Replacement, replaced instanceof Replaced);
class NullBase extends null { constructor() { return Object.create(null); } }
console.log(Object.getPrototypeOf(new NullBase()) === null);
