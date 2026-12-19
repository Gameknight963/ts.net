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

console.log(
    invokeFirst({ run: (value: number): void => { console.log("double", value * 2); } }),
    invokeSecond({ run: (value: number): void => { console.log("triple", value * 3); } }),
    readNumber({ read: (value: number): number => value * 4 }),
    readString({ read: (value: number): string => `v${value}` }),
    readBoolean({ read: (value: number): boolean => value > 2 })
);
