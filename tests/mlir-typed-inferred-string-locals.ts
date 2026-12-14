export {};

function show(enabled: boolean): string {
    let value;
    if (enabled) value = "typed";
    return typeof value;
}

function search(text: string, first: boolean): number {
    let value;
    if (first) value = text.replace(/^ +/, " ");
    else value = text.replace(/^\t+/, "  ");
    return value.search(/\S/);
}

console.log(show(false), show(true));
console.log(search("   foo", true), search("\tfoo", false), search("", false));
