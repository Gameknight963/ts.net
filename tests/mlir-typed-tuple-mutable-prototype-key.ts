export {};

function collect(replace: boolean): void {
    const output: Record<string, [Uint8Array, number]> = {};
    let path = "archive/file";
    if (replace) path = "__proto__";
    output[path] = [new Uint8Array([7]), 4];
    for (const name in output) console.log(name);
}

collect(false);
collect(true);
