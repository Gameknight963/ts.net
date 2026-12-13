export {};

interface Hunk { lines: string[] }

function check(text: string): void {
    const hunk: Hunk = { lines: text.split("\n") };
    function last(lines: string[], index: number = 0): string {
        if (index + 1 === lines.length) return lines[index];
        return last(lines, index + 1);
    }
    function inspect(lines: string[]): string {
        return last(lines);
    }

    console.log(inspect(hunk.lines), hunk.lines.some((line: string): boolean => line === "stop"));
}

check("first\nstop");
check("last");
