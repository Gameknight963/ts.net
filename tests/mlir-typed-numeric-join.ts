export {};

const values: number[] = new Array<number>(4);
values[0] = -2147483648;
values[2] = -0;
const empty: number[] = [];
values[3] = empty[0];

function separator(): string {
    values.push(2147483647);
    return "|";
}

console.log(values.join(), values.join(undefined), values.join(""));
console.log(values.join(separator()));
function append(): number { return values.push(5); }
// @ts-expect-error Extra arguments are evaluated before join reads the array.
console.log(values.join("+", append()));

const other: number[] = [1.25, 0 / 0, -1 / 0, 1e21, 1e-7];
console.log(other.join(" / "));
const sparse: number[] = new Array<number>(65538).fill(3);
sparse[65537] = 8;
const joined = sparse.join("");
// @ts-expect-error A missing charCodeAt index is converted to zero at runtime.
console.log(joined.length, joined.charCodeAt(), joined.charCodeAt(joined.length - 1));

const word = "a🙂";
console.log(word.repeat(2.8).slice(-3), word.slice(1, undefined).length, word.slice(1, 0 / 0));
console.log(word.charCodeAt(0 / 0), word.charCodeAt(1.8), word.charCodeAt(99));
console.log(word.charCodeAt(-0.75), word.charCodeAt(-1), word.charCodeAt(1 / 0), "".charCodeAt(0 / 0));
function characterOrFirst(position?: number): number {
    // @ts-expect-error A missing numeric index is converted to zero.
    return word.charCodeAt(position);
}
console.log(characterOrFirst(), characterOrFirst(1));
console.log(word.repeat(0 / 0), word.repeat(1));
try { word.repeat(-1); } catch { console.log("repeat failed"); }

let missing!: string;
console.log(values.join(missing));
function effect(): number { console.log("argument ran"); return 0; }
try { missing.charCodeAt(effect()); } catch { console.log("receiver failed"); }
// @ts-expect-error The void expression is evaluated and then converted to zero.
console.log(word.charCodeAt(void effect()));
let position = 1;
// @ts-expect-error Surplus arguments are evaluated, then ignored.
console.log(word.charCodeAt(position++, effect()), position);

const indentCount: number = 4;
const indents: string[] = new Array(indentCount).fill(0).map((_, index: number): string => {
    return "|" + " ".repeat(index);
});
console.log(indents.length, indents.join(","));

function mapArgument(label: string, value: number): number {
    console.log(label);
    return value;
}
const mapped: string[] = new Array<number>(mapArgument("length", 3))
    .fill(mapArgument("fill", 2))
    .map((value: number, index: number): string => "x".repeat(value + index));
console.log(mapped.join(","));

const noResults: string[] = new Array<number>(0).fill(0).map((): string => "x".repeat(-1));
console.log(noResults.length);
try {
    new Array<number>(-1).fill(mapArgument("not evaluated", 2)).map((): string => "unexpected");
} catch {
    console.log("invalid length");
}

function joinPieces(): string {
    let pieces: string[] = [], index: number = 0;
    const alias = pieces;
    pieces.push("a", "b");
    alias[index++] = "A";
    return pieces.join("-") + index;
}
console.log(joinPieces());
