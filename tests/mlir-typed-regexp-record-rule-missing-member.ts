export {};

const disabled = { exec: () => null } as unknown as RegExp;
const rules = { tag: /^</, disabled };

function input(): string {
    console.log("argument");
    return "<a>";
}

console.log(rules.tag.test("<a>"));
try { console.log(rules.disabled.test(input())); }
catch { console.log("test is missing"); }
