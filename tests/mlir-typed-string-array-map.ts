export {};

function normalize(text: string): string[] {
    const lines = text.split("\n");
    return lines.map(line => line.endsWith("\r") ? line.substring(0, line.length - 1) : line);
}

function indexed(): string {
    const lines: string[] = ["first", "", "last"];
    const mapped = lines.map((line, index): string => (console.log(index, line), line + "!"));
    return mapped.join("|");
}

const normalized = normalize("one\r\ntwo\nthree\r\n");
console.log(normalized.length, normalized.join("|"));
console.log(indexed());
console.log("".split("").map((): string => "unused").length);
const hunk = { lines: "one|two".split("|").map(line => line + "!") };
console.log(hunk.lines.join("|"));
