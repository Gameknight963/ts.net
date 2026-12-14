export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^</, url: /^https:/ };
const gfm = { ...normal, url: /^http:/, extra: disabled };
const pedantic = { ...normal, url: disabled };

function scan(useGfm: boolean, usePedantic: boolean, text: string): boolean {
    const options = { profile: normal };
    if (useGfm) options.profile = gfm;
    if (usePedantic) options.profile = pedantic;
    return options.profile.url.exec(text) !== null;
}

const alias = disabled;
alias.exec = (text: string): RegExpExecArray | null => /^https:/.exec(text);

console.log(normal.tag.test("<a>"), scan(false, false, "https://a"),
    scan(true, false, "http://a"), scan(true, true, "https://a"));
