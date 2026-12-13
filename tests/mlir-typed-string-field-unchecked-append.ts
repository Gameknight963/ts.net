export {};

interface Lines { values: string[] }

function collect(text: string, advance: boolean): Lines {
    const source = text.split("\n");
    const result: Lines = { values: [] as string[] };
    let index: number = 0;
    if (advance) {
        const checked = source[index].length;
        index++;
        if (checked > 0) result.values.push(source[index]);
    } else {
        index++;
        const wouldCheck = advance && source[index].length > 0;
        if (!wouldCheck) result.values.push(source[index]);
    }
    return result;
}

function describe(record: Lines): string[] {
    return record.values.map((line: string): string => line === undefined ? "missing" : line);
}

console.log(describe(collect("one", true)).join("|"));
console.log(describe(collect("one", false)).join("|"));
