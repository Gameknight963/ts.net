export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^</, url: disabled };
const gfm = { ...normal, url: /^https:/ };

function scan(useGfm: boolean, text: string): boolean {
    const options = { profile: normal };
    if (useGfm) options.profile = gfm;
    return options.profile.url.exec(text) !== null;
}

console.log(normal.tag.test("<a>"), scan(false, "https://a"), scan(true, "https://a"));
