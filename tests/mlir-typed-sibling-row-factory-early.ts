export {};

function report(seed: number): number {
    function makeProcessor(): () => number {
        let count: number = 0;
        return (): number => {
            count++;
            return skip ? 0 : count;
        };
    }
    const parse = (read: boolean): number => {
        if (!read) return -1;
        const next: () => number = makeProcessor();
        return next();
    };
    const before: number = parse(false);
    const skip: boolean = seed < 0;
    return before + parse(true);
}

console.log(report(-1), report(2));
