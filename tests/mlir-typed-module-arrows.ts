import { importedMatch } from "./mlir-typed-module-arrows-source";
import * as helpers from "./mlir-typed-module-arrows-source";

function useNamespaceFunction(value: number): number {
    return helpers.addOffset(value);
}
console.log(useNamespaceFunction(40));

function argument(): RegExp {
    console.log("argument");
    return new RegExp("^list");
}

function use(): boolean {
    return matches(argument());
}

try { use(); } catch { console.log("uninitialized"); }
const matches = (pattern: RegExp): boolean => pattern.test("list");
console.log(use());

const make = (suffix: number) => ({ heading: new RegExp(`^h${suffix}$`, "g") });
const first = make(1);
const second = make(2);
console.log(importedMatch(first.heading, "h1"), first.heading.lastIndex);
console.log(importedMatch(second.heading, "h2"), second.heading.lastIndex);

const sum = (count: number): number => count === 0 ? 0 : count + sum(count - 1);
export { sum as sumFromModule };
console.log(sum(4));

const lookup = (() => {
    const entries = new Int32Array(8);
    for (let i: number = 0; i < entries.length; ++i) entries[i] = i * 23 - 11;
    return entries;
})();
function hash(value: number): number { return lookup[value & 7] ^ value; }
console.log(hash(0), hash(8), hash(11), hash(63));

function evaluatedArgument(value: number): number { console.log("argument", value); return value; }
console.log(((left: number, right: number): number => left - right)(evaluatedArgument(6), evaluatedArgument(4)));

function noteString(value: string): string { console.log(value); return value; }

const defaultedString = ((first: string = noteString("default"), second: string = "missing") => first + second)(
    undefined, noteString("supplied"));
console.log(defaultedString);
console.log(((text = noteString("unexpected default")) => text)("explicit"));
console.log(((first: number = 3, second: number = first + 1) => first * second)());
console.log(((flag: boolean = true) => !flag)(undefined));
