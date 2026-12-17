export {};

class Child { value = 1; }
class Derived extends Child { extra = 2; }
class Parent {
    child!: Child;
    constructor(child: Child) { this.child = child; }
    read(): number { return this.child.value; }
}

console.log(new Parent(new Derived()).read());
