export {};

class Child { value = 1; }
class Parent {
    child!: Child;
    constructor(child: Child) { this.child = child; }
    read(): number { return this.child.value; }
}

const ChildFactory = Child;
console.log(new Parent(new ChildFactory()).read());
