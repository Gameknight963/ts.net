export {};

class Child {
    value = 3;

    add(amount: number): number {
        this.value += amount;
        return this.value;
    }
}

class Parent {
    child!: Child;

    constructor(child: Child) {
        this.child = child;
    }

    run(amount: number): number {
        return this.child.add(amount);
    }
}

const child = new Child();
const parent = new Parent(child);
console.log(parent.run(4), parent.run(2), child.value);
