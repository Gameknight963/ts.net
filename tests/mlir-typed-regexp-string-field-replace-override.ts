export {};

function replaceText(raw: string): string {
    const rule: { text: any; pattern: RegExp } = { text: raw, pattern: /at/g };
    return rule.text.replace(rule.pattern, "ow");
}

console.log(replaceText("cat sat"));
String.prototype.replace = (): string => "custom";
console.log(replaceText("cat sat"));
