export {};

const disabled = { exec: () => null } as unknown as RegExp;
const normal = { main: { tag: /^a/ }, url: disabled };

function choose(useGfm: boolean): boolean {
    console.log("choose", useGfm);
    return useGfm;
}

function initialize(useGfm: boolean): string {
    const options = { profile: choose(useGfm) ? gfm : normal };
    return options.profile.main.tag.source;
}

function update(useGfm: boolean): void {
    const options = { profile: normal };
    try { options.profile = useGfm ? gfm : normal; }
    catch { console.log("replacement not initialized"); }
    console.log(options.profile.main.tag.source);
    options.profile = normal;
    console.log(options.profile.main.tag.source);
}

console.log(initialize(false));
try { console.log(initialize(true)); }
catch { console.log("gfm not initialized"); }
update(true);

const gfm = { ...normal, main: { tag: /^b/ }, url: /^https:/ };
const pedantic = { ...normal, main: { tag: /^c/ }, fences: disabled };

console.log(initialize(true));
update(true);

function cycle(): void {
    const options = { profile: normal };
    console.log(options.profile.main.tag.source);
    options.profile = gfm;
    console.log(options.profile.main.tag.source);
    options.profile = pedantic;
    console.log(options.profile.main.tag.source);
    options.profile = normal;
    console.log(options.profile.main.tag.source);
}

cycle();

function mutateSource(useGfm: boolean): string {
    const options = { profile: useGfm ? gfm : normal };
    normal.main = { tag: /^updated/ };
    return options.profile.main.tag.source;
}

console.log(mutateSource(false), mutateSource(true));
