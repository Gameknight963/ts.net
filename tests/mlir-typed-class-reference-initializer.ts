export {};

class Child {
    value: number = 1;
    add(amount: number): void { this.value += amount; }
}

class Parent {
    child: Child = new Child();
    add(amount: number): number {
        this.child.add(amount);
        return this.child.value;
    }
}

const first = new Parent();
const second = new Parent();
console.log(first.add(2), second.add(4), first.add(3));
