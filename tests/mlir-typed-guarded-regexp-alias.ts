export {};

const disabledRule = { exec: () => null } as unknown as RegExp;
const disabled = { start: disabledRule, end: disabledRule };
const closingRegex = /a/g;
const enabled = { start: /^a/, end: closingRegex };

function scan(useRegex: boolean, text: string): boolean {
    const rules = { profile: enabled };
    if (!useRegex) rules.profile = disabled;
    let match = rules.profile.start.exec(text);
    if (match === null) return false;
    const input = match[0];
    if (input.length !== 0) {
        const alias = rules.profile.end;
        rules.profile = disabled;
        alias.lastIndex = 0;
        match = alias.exec(text);
        return match !== null;
    }
    return false;
}

console.log(scan(false, "a"), closingRegex.lastIndex);
console.log(scan(true, "a"), closingRegex.lastIndex);
console.log(scan(true, "a"), closingRegex.lastIndex);
