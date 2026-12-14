export {};

class Matcher {
    test(value = ""): boolean {
        return /^null$/.test(value);
    }
}

const matcher = new Matcher();
const value: string = null as unknown as string;
console.log(matcher.test(), matcher.test(value));
