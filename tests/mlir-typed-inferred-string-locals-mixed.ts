export {};

function show(text: string, enabled: boolean): number {
    let value;
    if (enabled) value = text;
    else value = 19;
    return typeof value === "string" ? value.search(/\S/) : value;
}

console.log(show("  foo", true), show("  foo", false));
