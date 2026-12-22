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

const holder = new Holder(new Child());
const first = { other: { anyLine: /x/, label: "before" } };
holder.child.rules = first;
first.other.label = "changed through alias";
console.log(holder.child.matches("x"), holder.child.rules.other.label);

const replacement = { other: { anyLine: /y/, label: "replacement" } };
holder.child.rules = replacement;
replacement.other.label = "changed after replacement";
console.log(holder.child.matches("x"), holder.child.matches("y"), holder.child.rules.other.label);
