export {};

function optionalStore(run: boolean): string {
    let cap;
    while (run && (cap = /a/.exec("a"))) {
        break;
    }
    return cap === undefined ? "undefined" : cap === null ? "null" : cap[0];
}

function earlierRead(text: string): string {
    let cap;
    if (cap === undefined && (cap = /a/.exec(text))) return cap[0];
    return cap === null ? "null" : "undefined";
}

function mixed(useRegex: boolean): string {
    let cap;
    if (useRegex) cap = /a/.exec("a");
    else cap = ["array"];
    return cap ? cap[0] : "none";
}

function overwrite(): string {
    let cap;
    cap = /a/.exec("a")!;
    cap[0] = ((cap = /b/.exec("b")!), "changed");
    return cap[0];
}

console.log(optionalStore(false), optionalStore(true), earlierRead("a"), earlierRead("b"));
console.log(mixed(true), mixed(false), overwrite());
