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

function index(value: number): number {
    console.log("index", value);
    return value;
}
function forward(value: string | Entry, offset: number): number {
    if (typeof value === "string") return value.length + offset;
    return value.size + offset;
}
function useCaptured(): number {
    return forward(captured, index(1));
}
function useMissing(): number {
    return forward(missing, index(2));
}
try { console.log(useCaptured()); }
catch { console.log("before initialization"); }
const items: Entry[] = [{ size: 9 }];
const captured: Entry = items[index(0)];
const missing: Entry = items[index(5)];
console.log(forward("abc", 4));
console.log(useCaptured(), useCaptured());
try { console.log(useMissing()); }
catch { console.log("missing record"); }

function tupleInputs(suffix: string, count: number): [number, string] {
    let text: string = "seed";
    for (let i: number = 0; i < count; i++) text += suffix;
    return [count, text];
}
function measureTuple(input: string | Entry): number {
    if (typeof input === "string") return input.length;
    return input.size;
}
function measureCapturedTuple(): number { return measureTuple(tupleText); }
try { console.log(measureCapturedTuple()); }
catch { console.log("before tuple initialization"); }
const [, tupleText] = tupleInputs("!", 3);
console.log(measureCapturedTuple(), measureTuple({ size: 8 }));
