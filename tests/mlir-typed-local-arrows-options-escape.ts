export {};

type Options = { compare?: (actual: string, expected: string) => boolean };

function countMatches(text: string, options: Options = {}): number {
    const lines = text.split(",");
    const compare = options.compare || ((actual: string, expected: string): boolean => actual === expected);
    function visit(index: number): number {
        if (index >= lines.length) return 0;
        return (compare(lines[index], "target") ? 1 : 0) + visit(index + 1);
    }
    return visit(0);
}

function forward(text: string, options: Options = {}): number {
    return countMatches(text, options);
}

console.log(forward("target,other,target"));
console.log(forward("target,other,target", {
    compare: (actual: string, expected: string): boolean => actual !== expected
}));

class ObserveCapturedOptions {
    run(options: { limit?: number }): number {
        const observe = (): number => Object.keys(options).length + (options.limit ?? 1);
        return observe();
    }
}
console.log(new ObserveCapturedOptions().run({}), new ObserveCapturedOptions().run({ limit: 4 }));
