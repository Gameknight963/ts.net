export {};

class Child {
    value: number = 1;
    add(amount: number): void { this.value += amount; }
}

class Parent {
    child: Child = new Child();
}

const parent = new Parent();
parent.child = {
    value: 4,
    add(amount: number): void { this.value += amount; },
};
console.log(parent.child.value);
parent.child.add(3);
console.log(parent.child.value);
