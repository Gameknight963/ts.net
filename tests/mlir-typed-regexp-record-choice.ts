export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { main: { tag: /^a/ }, url: disabled };

function choose(gfm: boolean): boolean {
    console.log("choose", gfm);
    return gfm;
}

function scan(useGfm: boolean, changeNormal: boolean, text: string): boolean {
    const rules = choose(useGfm) ? gfm : normal;
    if (changeNormal) normal.main = { tag: /^c/ };
    return rules.main.tag.test(text);
}

console.log(scan(false, false, "abc"));
try { console.log(scan(true, false, "abc")); }
catch { console.log("gfm not initialized"); }

const gfm = { ...normal, main: { tag: /^b/ }, url: /^https:/ };

console.log(scan(false, true, "c"));
console.log(scan(true, true, "b"));
console.log(scan(false, false, "a"));
