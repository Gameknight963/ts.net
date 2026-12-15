export {};

class Child {
    value: number = 1;
    add(amount: number): void { this.value += amount; }
}

class Parent {
    child!: Child;

    constructor(seed: number) {
        if (seed > 0) this.child = new Child();
        else this.child = new Child();
    }

    add(amount: number): number {
        this.child.add(amount);
        return this.child.value;
    }
}

const first = new Parent(1);
const second = new Parent(0);
console.log(first.add(2), second.add(4), first.add(3));
