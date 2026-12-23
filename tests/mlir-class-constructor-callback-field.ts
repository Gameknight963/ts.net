type Transform = (value: number, ignored: number) => number;

class CallbackOwner {
    transform!: Transform;
    bias: number;

    constructor(bias: number) {
        this.bias = bias;
    }

    apply(value: number): number {
        if (!this.transform) throw new Error("missing callback");
        return this.transform(value, 99) + this.bias;
    }
}

const owner = new CallbackOwner(4);
owner.transform = (value: number): number => value * 2;
console.log(owner.apply(3));
