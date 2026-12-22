export {};

type Rules = { other: { anyLine: RegExp; label: string } };

class Child {
    rules!: Rules;

    matches(source: string): boolean {
        return this.rules.other.anyLine.test(source);
    }
}

class Holder {
    child: Child;

    constructor(child: Child) {
        this.child = child;
    }
}

const structural: Child = {
    rules: { other: { anyLine: /x/, label: "structural" } },
    matches(source: string): boolean {
        return this.rules.other.anyLine.test(source);
    },
};

const holder = new Holder(structural);
holder.child.rules = { other: { anyLine: /y/, label: "replacement" } };
console.log(holder.child.matches("y"));
