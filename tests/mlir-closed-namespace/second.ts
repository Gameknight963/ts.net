namespace Options {
    export const DEFAULT = { score: 20 };
}

export function alternate(options: { score: number } = Options.DEFAULT): number {
    return options.score;
}
