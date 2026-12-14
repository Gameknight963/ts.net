export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^a/, url: disabled };
const gfm = { ...normal, tag: /^b/, url: /^https:/ };
type Options = { profile: typeof normal };

function replace(options: Options, enabled: boolean): void {
    options.profile = enabled ? gfm : normal;
}

function forward(options: Options, enabled: boolean): void {
    const alias = options;
    replace(alias, enabled);
}

function read(options: Options): string {
    return options.profile.tag.source;
}

function compare(): void {
    const first: Options = { profile: normal };
    const second: Options = { profile: normal };
    const alias = first;
    forward(alias, true);
    console.log(read(first), read(second), alias.profile.tag.source);
    forward(first, false);
    forward(second, true);
    console.log(read(first), read(second));
}

compare();
