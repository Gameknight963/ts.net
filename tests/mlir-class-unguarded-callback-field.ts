type Transform = (value: number) => number;

class CallbackOwner {
    transform!: Transform;

    constructor() {}

    apply(value: number): number {
        return this.transform(value);
    }
}

console.log(new CallbackOwner().apply(3));
