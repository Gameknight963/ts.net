function announce(label: string): number {
    console.log(label);
    return 1;
}

function makePattern(): RegExp {
    console.log("pattern");
    return /x/g;
}

const defaults = { disabled: { exec: () => null } as unknown as RegExp };
const grammar = {
    ...defaults,
    before: announce("before"),
    pattern: makePattern(),
    after: announce("after"),
};

export const matched = grammar.pattern.test("x");
export const lastIndex = grammar.pattern.lastIndex;
