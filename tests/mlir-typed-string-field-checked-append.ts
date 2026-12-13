export {};

interface Lines { values: string[] }

function collect(text: string): Lines {
    const source = text.split("\n");
    const result: Lines = { values: [] as string[] };
    for (let i: number = 0; i < source.length; i++) {
        const kind: string = source[i].length === 0 ? "-" : source[i][0];
        if (kind === "+") result.values.push(source[i]);
    }
    return result;
}

function removePrefix(record: Lines): string[] {
    return record.values.map((line: string): string => line.substring(1));
}

console.log(removePrefix(collect("+one\n\n-no\n+two")).join("|"));
console.log(removePrefix(collect("-no")).length);
