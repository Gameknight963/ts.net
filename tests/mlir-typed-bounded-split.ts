export {};

function tokenize(value: string, options: { newlineIsToken: boolean, stripTrailingCr: boolean }) {
    if (options.stripTrailingCr) value = value.replace(/\r\n/g, "\n");
    const result = [], parts = value.split(/(\n|\r\n)/);
    if (!parts[parts.length - 1]) parts.pop();
    for (let i = 0; i < parts.length; i++) {
        const part = parts[i];
        if (i % 2 && !options.newlineIsToken) result[result.length - 1] += part;
        else result.push(part);
    }
    return result;
}

function show(text: string, newlineIsToken: boolean, stripTrailingCr: boolean): void {
    const result = tokenize(text, { newlineIsToken, stripTrailingCr });
    console.log(result.length, result.join("|").replace(/\r/g, "R").replace(/\n/g, "N"));
}

show("a\r\nb\n", false, false);
show("a\r\nb\n", true, false);
show("a\r\nb\n", true, true);
show("a\nb", false, false);
show("", false, false);
show("\n\n", true, false);

function emptyCapture(text: string) {
    const parts = text.split(/(x|)/), result = [];
    for (let i = 0; i < parts.length; i++) {
        const part = parts[i];
        result.push(".");
        result[i] += part;
    }
    return result;
}
console.log(emptyCapture("ab").join("|"), emptyCapture("axb").join("|"));
