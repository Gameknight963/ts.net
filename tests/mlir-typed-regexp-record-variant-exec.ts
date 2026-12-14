export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { pattern: /^(https):/g };
const alternate = { ...normal, pattern: /^(http):/, extra: disabled };
const pedantic = { ...normal, pattern: disabled };

function input(text: string): string {
    console.log("input", text);
    return text;
}

function scan(useAlternate: boolean, usePedantic: boolean, text: string): void {
    const rules = { block: normal };
    if (useAlternate) rules.block = alternate;
    if (usePedantic) rules.block = pedantic;
    const match = rules.block.pattern.exec(input(text));
    console.log(match === null, match ? match[1] : "no match");
}

scan(false, false, "https://a");
scan(false, false, "https://a");
scan(true, false, "http://a");
scan(true, true, "https://a");
