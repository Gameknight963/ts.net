function beforeDeclaration(): string {
    const state = typeof index;
    var index;
    index = 3;
    return state;
}

function beforeSeed(): string {
    var index;
    const state = typeof index;
    index = 3;
    return state;
}

function conditional(flag: boolean): string {
    var index;
    if (flag) index = 3;
    return typeof index;
}

function selfSeed(): string {
    var index: any;
    index = index + 1;
    return typeof index;
}

function throwingSeed(): string {
    var index;
    const source = { get value(): number { throw new Error("seed"); } };
    try { index = source.value >> 1; } catch { return typeof index; }
    return "unreachable";
}

console.log(beforeDeclaration(), beforeSeed(), conditional(false), conditional(true), selfSeed(), throwingSeed());
