export {};

function cachedRegex(createRegex: (indent: number) => RegExp) {
    const cache: RegExp[] = [];
    return (indent: number): RegExp => {
        const cacheIndex = Math.max(0, Math.min(3, indent - 1));
        let regex = cache[cacheIndex];
        if (!regex) {
            regex = createRegex(cacheIndex);
            cache[cacheIndex] = regex;
        }
        return regex;
    };
}

const first = cachedRegex((indent: number): RegExp => new RegExp("x", "g"));
const second = cachedRegex((indent: number): RegExp => new RegExp("y", "g"));
console.log(first(2).test("x"), first(2).test("x"), first(2).test("x"));
console.log(second(2).test("y"), second(2).test("y"), second(2).test("y"));
