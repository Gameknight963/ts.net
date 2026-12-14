export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { tag: /^a/, url: disabled };
const gfm = { ...normal, tag: /^b/, url: /^https:/ };
type Options = { profile: typeof normal };

function read(options: Options): string {
    return options.profile.tag.source;
}

function scan(enabled: boolean): string {
    const selected: Options = { profile: normal };
    if (enabled) selected.profile = gfm;
    return read(selected);
}

const plain: Options = { profile: normal };
console.log(scan(true), read(plain));
