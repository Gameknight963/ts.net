export {};

function collect(text: string): string[] {
    const parts = text.split(","), result: string[] = [];
    for (let i = 0; i < parts.length; i++) {
        parts.pop();
        const part = parts[i];
        result[i] += part;
    }
    return result;
}

const values = collect("only");
console.log(values.length, typeof values[0], values[0]);
