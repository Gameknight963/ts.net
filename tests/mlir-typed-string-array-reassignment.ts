export {};

function consumeLines(text: string): number {
    let lines = text.split("\n");
    const original = lines;
    let total: number = 0;
    while (lines.length > 0) {
        let i;
        for (i = 0; i < lines.length; i++) {
            if (lines[i][0] === "#") break;
            total += lines[i].length;
        }
        lines = lines.slice(i + 1);
    }
    console.log(original[1], original.length, lines.length);
    return total;
}

function replaceLines(useLiteral: boolean): number {
    let lines: string[] = "first,middle,last".split(",");
    lines.length = 4;
    const original = lines;
    lines = useLiteral ? ["replacement"] : lines.slice(1);
    original[2] = "mutated";
    console.log(lines[0], lines[1], lines[2], original[2]);
    return lines.length;
}

function separator(text: string): number {
    let i;
    for (i = 0; i < text.length; i++) {
        if (text[i] === ":") break;
    }
    return i;
}

console.log(consumeLines("abc\n#header\nde\nf\n#other\ng"));
console.log(replaceLines(true), replaceLines(false));
console.log(separator(""), separator("ab:cd"), separator("abc"), Array.isArray([1]));
