export {};

class Child { value = 1; }
class Parent {
    child!: Child;
    constructor(child: Child) { this.child = child; }
    read(): number { return this.child.value; }
}

let child = new Child();
const parent = new Parent(child);
console.log(parent.read());
