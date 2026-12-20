let calls = 0;

function read(text: string): string {
    calls++;
    return text;
}

function fail(): string {
    calls++;
    throw new Error("conversion failed");
}

function parse(parts: string[]) {
    const result = {
        start: +parts[0],
        count: typeof parts[1] === "undefined" ? 1 : +parts[1]
    };
    return result;
}

const present = parse(["42", "3"]);
const missing = parse([]);
const converted = { value: +read("12") };
const defaulted = { value: calls === 1 ? 2 : +read("3") };
const parsed = { value: calls === 0 ? 2 : +read("3") };
console.log(present.start, present.count, Number.isNaN(missing.start), missing.count,
    converted.value, defaulted.value, parsed.value, calls);

try {
    const stopped = { value: +fail() };
    console.log(stopped.value);
} catch (error) {
    console.log("caught", calls);
}
