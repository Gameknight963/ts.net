export {};

const rules = { pattern: /a|undefined/g };
const replacement: RegExp = /b/g;
rules.pattern = replacement;
console.log(rules.pattern.test("b"), rules.pattern.lastIndex);

const unsafe: any = "a";
(rules as any).pattern = unsafe;

try {
    console.log(rules.pattern.test("a"));
} catch (error) {
    console.log((error as Error).name);
}
