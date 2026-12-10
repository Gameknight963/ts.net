namespace Options {
    export const DEFAULT = { score: 10 };
}

export function next(options: { score: number } = Options.DEFAULT): number {
    options.score = options.score + 1;
    return options.score;
}

export function current(): number {
    return Options.DEFAULT.score;
}
