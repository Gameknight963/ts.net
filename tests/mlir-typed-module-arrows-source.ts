export const importedMatch = (pattern: RegExp, text: string): boolean => pattern.test(text);
function recordInitialization(label: string): number {
    console.log(label);
    return 2;
}

export const unusedCache = {
    initialization: {
        first: recordInitialization("first cache field"),
        second: recordInitialization("second cache field"),
    },
    strings: new Array(recordInitialization("cache length")).fill(0)
        .map((_, index: number): string => " ".repeat(index)),
};
