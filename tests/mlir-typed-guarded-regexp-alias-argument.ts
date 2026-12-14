export {};

const disabledRule = { exec: () => null } as unknown as RegExp;
const disabled = { start: disabledRule, end: disabledRule };
const enabled = { start: /^a/, end: /a/g };

function scan(useRegex: boolean): boolean {
    const rules = { profile: enabled };
    if (!useRegex) rules.profile = disabled;
    const match = rules.profile.start.exec((rules.profile = disabled, "a"));
    if (!match) return false;
    const alias = rules.profile.end;
    alias.lastIndex = 8;
    return alias.exec("a") !== null;
}

console.log(scan(false), scan(true));
