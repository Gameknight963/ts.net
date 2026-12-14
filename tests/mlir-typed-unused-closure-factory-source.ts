function announce(label: string): number {
    console.log(label);
    return 1;
}

function memoize(seed: number, make: () => number): () => number {
    const cache: number[] = [];
    return () => {
        cache.push(seed + make());
        return cache.length;
    };
}

const grammar = {
    before: announce("before"),
    unused: memoize(announce("factory argument"), () => 2),
    after: announce("after"),
    pattern: /x/g,
};

export const matched = grammar.pattern.test("x");
