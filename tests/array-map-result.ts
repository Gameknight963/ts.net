export {};
let escaped: any;
function CapturingSpecies(length: number): any {escaped = new Array(length).fill(0); return escaped;}
const custom = [1, 2, 3];
Object.defineProperty(custom, 'constructor', {value: {[Symbol.species]: CapturingSpecies}});
try {
    custom.map((value, index) => {if (index === 0) Object.freeze(escaped); return value;});
} catch(error) {console.log('escaped map result', (error as Error).name, escaped[0], Object.isFrozen(escaped));}
let setters = 0;
const source = [1, 2, 3];
const mapped = source.map((value, index, array) => {
    if (index === 0) {
        Object.defineProperty(Array.prototype, '0', {set(value: unknown) {setters++;}, configurable: true});
        array.length = 1;
        Object.defineProperty(Array.prototype, '1', {get() {return 5;}, configurable: true});
    }
    return value * 2;
});
Reflect.deleteProperty(Array.prototype, '0');
Reflect.deleteProperty(Array.prototype, '1');
console.log('private map result', setters, mapped.length, Object.keys(mapped).join(','), JSON.stringify(mapped));
console.log('own mapped values', Object.hasOwn(mapped, '0'), Object.hasOwn(mapped, '1'), Object.hasOwn(mapped, '2'));

type Cell = { text: string; index: number };
const sparse: string[] = new Array<string>(3);
sparse[1] = "present";
const sparseCells: Cell[] = sparse.map((text: string, index: number): Cell => ({ text, index }));
console.log(sparseCells.length, Object.keys(sparseCells).join(","), sparseCells[1].text);

function mapWithAliasedInput(text: string): number {
    const parts = text.split(",");
    const alias = parts;
    const cells: Cell[] = parts.map((text: string, index: number): Cell => {
        if (index === 0) alias.pop();
        return { text, index };
    });
    return cells.length + Object.keys(cells).length;
}
console.log(mapWithAliasedInput("a,b,c"));

function splitWithCapture(value: string): string[] {
    return value.split(/(-)|(,)/);
}
const captured: Cell[] = splitWithCapture("a,b").map((text: string, index: number): Cell => ({ text, index }));
console.log(captured.length, Object.hasOwn(captured, 1), captured[1].text === undefined);

function shrinkWhileWriting(value: string): string[] {
    const parts = value.split(",");
    for (let index = 0; index < parts.length; index++) {
        parts[index] = (index === 1 ? parts.splice(0).join(",") : parts[index]).trim();
    }
    return parts;
}
const interrupted: Cell[] = shrinkWhileWriting("a,b,c").map((text: string, index: number): Cell => ({ text, index }));
console.log(interrupted.length, Object.keys(interrupted).join(","), interrupted[1].text);

function mixedNestedRows(a: string, b: string): number {
    type WideCell = { text: string; index: number; extra?: number };
    const rows: WideCell[][] = [];
    rows.push(a.split("|").map((text: string, index: number): WideCell => ({ text, index })));
    rows.push(b.split("|").map((text: string, index: number): WideCell => ({ text, index, extra: 7 })));
    return (rows[0][0].extra ?? 0) + (rows[1][0].extra ?? 0);
}
console.log(mixedNestedRows("first", "second"));

function replaceRowField(text: string): number {
    const item: { rows: Cell[][] } = { rows: [] };
    item.rows.push(text.split("|").map((text: string, index: number): Cell => ({ text, index })));
    const oldRows = item.rows;
    item.rows = [[{ text: "replaced", index: oldRows[0].length }]];
    return oldRows[0][0].text.length + item.rows[0][0].index;
}
console.log(replaceRowField("one|two"));

function escapedRowFactory(text: string): { rows: Cell[][] } {
    const item: { rows: Cell[][] } = { rows: [] };
    item.rows.push(text.split("|").map((text: string, index: number): Cell => ({ text, index })));
    return item;
}
const invokeEscapedFactory = escapedRowFactory;
console.log(invokeEscapedFactory("left|right").rows[0][1].text);
