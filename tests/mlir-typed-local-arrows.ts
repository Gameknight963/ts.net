export {};

function writeFirst(data: Uint8Array, value: number): number {
    data[0] = value;
    return 0;
}

function checksum(data: Uint8Array, bits: number, write: boolean): number {
    if (bits > 0) {
        const firstShift = Math.ceil(bits / 3), secondShift = 2 * firstShift;
        const mask = (1 << bits) - 1;
        const hash = (i: number): number =>
            (data[i] ^ (data[i + 1] << firstShift) ^ (data[i + 2] << secondShift)) & mask;
        const offset = (value: number): number => write ? value + mask : value;
        let sum = hash(-3);
        if (write) sum += hash(writeFirst(data, 130));
        for (let i = 0; i + 2 < data.length; i++) sum += hash(i);
        return offset(sum);
    }
    return 0;
}

const first: Uint8Array = new Uint8Array([10, 20, 30, 40]);
const second: Uint8Array = new Uint8Array([1, 2, 3, 4, 5]);
console.log(checksum(first, 12, true), first[0], checksum(second, 9, false));
console.log(checksum(first, 0, false), checksum(first, 12, false));

function positions(source: string, data: Uint8Array): number {
    const original = source;
    const taken = (extra: number): number => (original.length - source.length) * 10 + data[0] + extra;
    const start = taken(1);
    const next = taken((source = source.slice(1), 2));
    source = source.slice(1);
    return start * 100 + next * 10 + taken(3);
}

console.log(positions("abc", new Uint8Array([7])), positions("", new Uint8Array([2])));

class Parser {
    readonly offset: number = 5;

    measure(source: string): number {
        const original = source;
        const taken = () => original.length - source.length;
        let total = this.offset + taken();
        for (let i = 0; i < 3; i++) {
            source = source.substring(1);
            total += taken();
        }
        return total;
    }
}

const parser = new Parser();
console.log(parser.measure("abcd"), parser.measure("x"), parser.measure(""));

function walkText(text: string, limit: number): void {
    const lines = text.split("\n");
    function visit(index: number, first: boolean = true): number {
        if (index >= limit) return 0;
        const credit = first ? 1 : 0;
        return lines[index].length + credit + visit(index + 1, false);
    }
    console.log(visit(0), visit(0, false), visit(0, true), visit(0, undefined));
    console.log(visit(0, void console.log("evaluate before default")));
}

walkText("one\ntwo", 2);
walkText("abc\ndef", 1);

function collectLines(text: string, count: number): void {
    const lines = text.split("\n");
    function even(index: number, output: string[] = []): number {
        if (index >= count) return output.length;
        output.push(lines[index]);
        return odd(index + 1, output);
    }
    function odd(index: number, output: string[]): number {
        if (index >= count) return output.length;
        output.push(lines[index]);
        return even(index + 1, output);
    }
    console.log(even(0), even(0, ["prefix"]), even(0));
}

function countRecordLines(count: number): number {
    const rows: { lines: string[] }[] = [];
    rows.push({ lines: ["one", "two"] });
    function countLetters(lines: string[], index: number): number {
        if (index >= count) return 0;
        return lines[index].length + countLetters(lines, index + 1);
    }
    return rows.length === 1 ? countLetters(rows[0].lines, 0) : 0;
}

collectLines("one\ntwo\nthree", 3);
collectLines("", 0);
console.log(countRecordLines(0), countRecordLines(2));

type ScanOptions = {
    compareLine?: (actual: string, expected: string) => boolean;
    extra?: number;
    enabled?: boolean;
};

function scanLines(text: string, options: ScanOptions = {}): number {
    const lines = text.split(",");
    const compare = options.compareLine || ((actual: string, expected: string): boolean => actual === expected);
    function visitLine(index: number): number {
        if (index >= lines.length) return 0;
        return (compare(lines[index], "target") ? 1 : 0) + visitLine(index + 1);
    }
    const extra = options.extra ?? 5;
    if (options.enabled || options.enabled == null) return visitLine(0) + extra;
    return 100;
}

function scanWithOptions(text: string, options: ScanOptions = {}): number {
    return scanLines(text, options);
}

console.log(scanLines("target,other,target"), scanWithOptions("target"), scanWithOptions("other", {}));

function collectLineResult(text: string, start: number, limit: number): number {
    const lines = text.split(",");
    function collect(index: number, output: string[] = []): { lines: string[]; end: number } | undefined {
        if (index < 0) return undefined;
        if (index >= limit) return { lines: output, end: index };
        output.push(lines[index]);
        return collect(index + 1, output);
    }
    const result = collect(start);
    if (!result) return -1;
    const shared = "seed".split(",");
    const supplied = collect(start, shared);
    shared.push("tail");
    if (supplied) console.log(supplied.lines.length);
    return result.lines.length + result.end;
}

console.log(collectLineResult("one,two,three", 0, 2), collectLineResult("one", -1, 1));

function writeStableByteArray(): number {
    let bytes = new Uint8Array(3);
    let position = 0;
    const write = (value: number): void => { bytes[position++] = value; };
    write(7);
    write(11);
    return bytes[0] * 100 + bytes[1] * 10 + position;
}

function writeReassignedByteArray(): number {
    let bytes = new Uint8Array(3);
    let position = 0;
    const write = (value: number): void => { bytes[position++] = value; };
    bytes = new Uint8Array(2);
    write(13);
    write(17);
    return bytes[0] * 100 + bytes[1] * 10 + position;
}

console.log(writeStableByteArray(), writeReassignedByteArray());
