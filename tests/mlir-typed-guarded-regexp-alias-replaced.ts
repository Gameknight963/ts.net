export {};

const disabledRule = { exec: () => null } as unknown as RegExp;
const disabled = { start: disabledRule, end: disabledRule };
const enabled = { start: /^a/, end: /a/g };

function scan(useRegex: boolean): boolean {
    const rules = { profile: enabled };
    if (!useRegex) rules.profile = disabled;
    const match = rules.profile.start.exec("a");
    if (!match) return false;
    const sameRules = rules;
    sameRules.profile = disabled;
    const alias = rules.profile.end;
    alias.lastIndex = 7;
    return alias.exec("a") !== null;
}

console.log(scan(false), scan(true));
