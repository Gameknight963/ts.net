export {};

interface Entry { size: number }

function offset(value: number): number {
    console.log("offset", value);
    return value;
}

function measure(input: string | Entry, extra: number): number {
    const amount: number = extra;
    if (typeof input === "string") {
        if (input.length === 0) throw new Error("empty text");
        return input.length + amount;
    }
    return input.size + amount;
}

const entry: Entry = { size: offset(5) };
console.log(measure("text", offset(1)), measure(entry, offset(2)));
console.log(measure({ size: offset(7) }, 4));
try {
    console.log(measure("", offset(3)));
} catch {
    console.log("empty text caught");
}

function measureCaptured(): number {
    return measure(capturedText, offset(4));
}

try {
    console.log(measureCaptured());
} catch {
    console.log("text not initialized");
}
const capturedText: string = "captured";
console.log(measureCaptured());
