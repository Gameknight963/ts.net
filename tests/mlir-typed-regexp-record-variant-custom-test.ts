export {};

const normal = { pattern: /a/ };
const customRule = { exec: () => null, test: (text: string): boolean => text === "custom" } as unknown as RegExp;
const custom = { pattern: customRule };

function scan(useCustom: boolean, input: string): boolean {
    const rules = { block: normal };
    if (useCustom) rules.block = custom;
    return rules.block.pattern.test(input);
}

console.log(scan(false, "a"), scan(true, "custom"), scan(true, "a"));
