export {};

type Factory = (indent: number) => RegExp;

function echo(indent: number): number {
    console.log("argument", indent);
    return indent;
}

function apply(factory: Factory, indent: number): RegExp {
    return factory(indent);
}

function only(factory: Factory, indent: number): RegExp {
    return factory(indent);
}

const heading: Factory = (indent: number): RegExp => new RegExp(`^ {${indent}}#`, "g");
const hash = apply(heading, echo(1));
const bullet = apply((indent: number): RegExp => new RegExp(`^ {${indent}}-`, "y"), echo(2));
console.log(hash.test(" #"), hash.lastIndex, bullet.test("  -"), bullet.lastIndex);
console.log(hash.test(" #"), hash.lastIndex);

function delayedCall(): RegExp {
    return only(delayed, echo(3));
}

try { delayedCall(); } catch { console.log("before initialization"); }
const delayed: Factory = (indent: number): RegExp => new RegExp(`^ {${indent}}x`);
console.log(delayedCall().test("   x"));
