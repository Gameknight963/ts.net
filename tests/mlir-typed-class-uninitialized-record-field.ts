type Config = { group: { pattern: RegExp; label: string }; count: number };

class Holder {
    config!: Config;

    matches(text: string): boolean {
        return this.config.group.pattern.test(text);
    }
}

const holder = new Holder();
const empty = new Holder();
holder.config = { group: { pattern: /a/, label: "a" }, count: 1 };

console.log(holder.matches("a"), holder.matches("b"), holder.config.count);
try {
    empty.matches("a");
} catch {
    console.log("missing");
}
