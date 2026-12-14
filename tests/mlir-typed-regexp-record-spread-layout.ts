export {};

const disabled = { exec: () => null } as unknown as RegExp;

function useLater(): boolean {
    const copy = { ...later, rule: /^m/ };
    return copy.rule.test("m");
}

try { console.log(useLater()); }
catch { console.log("spread source not initialized"); }
const later = { rule: disabled };
console.log(useLater());

const source = { marker: /m/g, revision: 1, rule: disabled };
const copy = { ...source, revision: "second", rule: /^x/ };
console.log(copy.marker.test("m"), source.marker.lastIndex);
console.log(source.rule.exec("x") === null, copy.rule.test("x"));
console.log(source.revision === 1, copy.revision === "second");
