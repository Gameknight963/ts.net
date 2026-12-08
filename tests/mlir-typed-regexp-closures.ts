export {};

type Factory = (indent: number) => RegExp;

function cache(create: Factory): Factory {
    const entries: RegExp[] = [];
    return (indent: number): RegExp => {
        const key = Math.max(0, Math.min(indent, 3));
        let regex = entries[key];
        if (!regex) {
            regex = create(key);
            entries[key] = regex;
        }
        return regex;
    };
}

function argument(value: number): number {
    console.log("argument", value);
    return value;
}

function useLater(): RegExp {
    return later(argument(1));
}

try { useLater(); } catch { console.log("before initialization"); }
const later = cache((indent: number): RegExp => new RegExp(`^ {${indent}}#`, "g"));
const alias = later;
const first = useLater();
const same = alias(1);
console.log(first.test(" #"), same.lastIndex);
console.log(alias(1).test(" #"), first.lastIndex);

function makeLocal(): RegExp {
    const pick = cache((indent: number): RegExp => new RegExp(`^ {${indent}}-`, "y"));
    const alias = pick;
    return alias(2);
}

const second = makeLocal();
console.log(second.test("  -"), second.lastIndex, same.lastIndex);
const immediate = cache((indent: number): RegExp => new RegExp(`^ {${indent}}x`))(2);
console.log(immediate.test("  x"));

function scalar(spaces: number): Factory {
    return (indent: number): RegExp => new RegExp(`^ {${spaces + indent}}z`);
}
console.log(scalar(2)(1).test("   z"));
