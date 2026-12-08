export {};

const rules = {
    heading: /^#/,
    fromText: (text: string): RegExp => new RegExp(text),
};

function replaceMethod(): string {
    rules.fromText = (text: string): RegExp => new RegExp(text + "!");
    return "title";
}

console.log(rules.heading.test("# title"));
console.log(rules.fromText(replaceMethod()).test("title"));
console.log(rules.fromText("title").test("title"));
const detached = rules.fromText;
console.log(detached("title").test("title!"));
