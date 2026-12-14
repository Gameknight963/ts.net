export {};

function replaceText(raw: string): string {
    const rule: { text: any; pattern: RegExp } = { text: raw, pattern: /at/g };
    rule.pattern.lastIndex = 2;
    const result: string = rule.text.replace(rule.pattern, "ow");
    return result + ":" + rule.pattern.lastIndex;
}

function callCustomReplace(ending: string): string {
    const rule: { text: any; pattern: RegExp } = {
        text: {
            replace(pattern: RegExp, suffix: string): string { return pattern.source + suffix; },
        },
        pattern: /at/g,
    };
    return rule.text.replace(rule.pattern, ending);
}

console.log(replaceText("cat sat"), replaceText("hat"), callCustomReplace("!"));
