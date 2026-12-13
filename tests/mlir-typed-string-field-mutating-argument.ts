export {};

interface Hunk { lines: string[] }

function check(text: string): boolean {
    const hunk: Hunk = { lines: text.split("\n") };
    function add(lines: string[]): void {
        lines[4] = "stop";
    }
    function inspect(lines: string[]): void {
        add(lines);
    }

    inspect(hunk.lines);
    return hunk.lines.some((line: string, index: number): boolean =>
        (console.log(index), line === "stop"));
}

console.log(check("first"));
