export {};

class Child { value = 1; }
class Parent {
    child!: Child;
    constructor(child: Child) { this.child = child; }
    read(): number { return this.child.value; }
}

const structural: Child = { value: 4 };
console.log(new Parent(structural).read());
