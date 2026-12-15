export {};

class Child {
    constructor(parent: Parent) {
        if (parent.child) console.log(parent.read());
    }
}

class Parent {
    child!: Child;
    constructor() { this.child = new Child(this); }
    read(): number { return 1; }
}

console.log(new Parent().child instanceof Child);
