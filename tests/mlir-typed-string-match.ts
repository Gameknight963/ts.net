export {};

const rules = { firstWord: /^\S*/, pair: /(a)(b)?/i };
const pair = rules.pair;

function language(text: string): string {
    return text.trim().match(rules.firstWord)?.[0] ?? "<no match>";
}

function capture(text: string): string {
    return text.match(pair)?.[2] ?? "<no capture>";
}

console.log(language("   ts extra"), language("") === "");
console.log(capture("A"), capture("AB"), capture("c"));

function receiver(): string {
    console.log("receiver");
    return "a";
}

function pattern(): string {
    console.log("pattern");
    return "(a)";
}

console.log(receiver().match(new RegExp(pattern()))?.[1]);
