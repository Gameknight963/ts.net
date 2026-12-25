interface FirstVisitor {
    run?: (value: number) => void;
}

interface SecondVisitor {
    run?: (value: number) => void;
}

interface NumberReader {
    read?: (value: number) => number;
}

interface StringReader {
    read: (value: number) => string;
}

interface BooleanReader {
    read: (value: number) => boolean;
}

interface RegExpReader {
    read: (source: string) => RegExp;
}

interface AnySink {
    write: (value: any) => void;
}

interface OptionalAnySink {
    write?: (value: any) => void;
}

function invokeFirst(visitor: FirstVisitor): number {
    visitor.run?.(4);
    return 1;
}

function invokeSecond(visitor: SecondVisitor): number {
    visitor.run?.(4);
    return 2;
}

function readNumber(reader: NumberReader): number {
    return reader.read?.(5) ?? 0;
}

function readString(reader: StringReader): string {
    return reader.read(5);
}

function readBoolean(reader: BooleanReader): boolean {
    return reader.read(5);
}

function readRegex(reader: RegExpReader): boolean {
    return reader.read("^x").test("xyz");
}

function writeAny(sink: AnySink): number {
    sink.write(17);
    sink.write("text");
    return 2;
}

function writeOptionalAny(sink: OptionalAnySink): number {
    sink.write?.(17);
    sink.write?.("text");
    return 2;
}

type NullableHandler = (value: number) => number;
type NullableHandlerRecord = { handler: NullableHandler | null };

function invokeNullableHandler(): number {
    const record: NullableHandlerRecord = { handler: null };
    let result = record.handler === null ? 100 : 0;
    record.handler = (value: number): number => value + 3;
    if (record.handler !== null) result += record.handler(2);
    record.handler = null;
    return result + (record.handler === null ? 1000 : 0);
}

class AnyCallbackOwner {
    read: (value: any) => number;

    constructor() {
        this.read = (value: any): number => 1;
    }

    readBoth(): number {
        return this.read(17) + this.read("text");
    }
}

console.log(
    invokeFirst({ run: (value: number): void => { console.log("double", value * 2); } }),
    invokeSecond({ run: (value: number): void => { console.log("triple", value * 3); } }),
    readNumber({ read: (value: number): number => value * 4 }),
    readString({ read: (value: number): string => `v${value}` }),
    readBoolean({ read: (value: number): boolean => value > 2 }),
    readRegex({ read: (source: string): RegExp => new RegExp("^z") }),
    readRegex({ read: (source: string): RegExp => new RegExp(source) }),
    writeAny({ write: (value: any): void => { } }),
    writeOptionalAny({ write: (value: any): void => { } }),
    writeOptionalAny({}),
    invokeNullableHandler()
);

const anyCallbackOwner = new AnyCallbackOwner();
console.log(anyCallbackOwner.readBoth());

let anyCalls = 0;
const anySink: (value: any) => void = (value: any): void => { anyCalls++; };
anySink(17);
anySink("text");
console.log(anyCalls);
