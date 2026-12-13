export {};

function readLine(text: string, keep: boolean): string | false {
    if (keep) return text;
    return false;
}

function forwardLine(text: string, keep: boolean): string | false {
    return readLine(text, keep);
}

function printLine(text: string, keep: boolean): void {
    const result = forwardLine(text, keep);
    console.log(result);
    console.log(typeof result, false === result ? "no match" : result);
    if (result !== false) {
        console.log(result);
    }
}

function readValue(text: string, keep: boolean): string | number | null | undefined {
    if (keep) return text;
    if (text === "none") return undefined;
    if (text === "null") return null;
    return -0;
}

function printValue(text: string, keep: boolean): void {
    const result = readValue(text, keep);
    console.log(typeof result, result);
    if (typeof result === "number") console.log(1 / result);
    if (typeof result === "string") console.log(result.length);
    console.log(result === null, result === undefined);
}

const lines: string[] = ["line", ""];
printLine(lines[0], true);
printLine(lines[1], true);
printLine(lines[2], true);
printLine(lines[0], false);
printValue("text", true);
printValue("none", false);
printValue("null", false);
printValue("number", false);

function expectedLine(): string {
    console.log("compare");
    return "match";
}

function guardedLine(text: string, keep: boolean): void {
    const result = forwardLine(text, keep);
    const nonempty = typeof result === "string" && result.length > 0;
    const different = typeof result !== "string" || result !== expectedLine();
    const matches = false !== result && result.length === 5;
    console.log(nonempty, different, matches);
}

guardedLine("match", true);
guardedLine("", true);
guardedLine("match", false);
