import { importedMatch } from "./mlir-typed-module-arrows-source";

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
console.log(sum(4));
