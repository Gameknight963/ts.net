export {};

function collect(text: string): string[] {
    const parts = text.split(/(x)|(y)/), result: string[] = [];
    for (let i = 0; i < parts.length; i++) {
        const part = parts[i];
        result[i] += part;
    }
    return result;
}

const values = collect("axb");
console.log(values.length, values[0], values[1], typeof values[2], values[2], values[3]);
