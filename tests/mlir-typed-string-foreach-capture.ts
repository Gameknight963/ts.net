export {};

function visit(text: string): void {
    const parts: string[] = text.match(/\w+/g) || [];
    let previous: string | null = null;
    parts.forEach((part: string): void => {
        if (previous != null && (/^a/).test(previous)) {
            console.log(previous, part);
        }
        previous = part;
    });
}

visit("alpha beta apple pear");
visit("no match");
visit("!!!");

function collect(text: string): string[] {
    const parts: string[] = text.match(/\w+/g) || [];
    const output: string[] = [];
    let previous: string | null = null;
    parts.forEach((part: string): void => {
        if (previous != null) {
            output.push(previous + ":" + part);
            if (output[output.length - 1] === previous + ":" + part) {
                output.push((output.pop() || "") + "!");
            }
        }
        previous = part;
    });
    return output;
}

console.log(collect("first second third").join("|"));
console.log(collect("???").join("|"));
