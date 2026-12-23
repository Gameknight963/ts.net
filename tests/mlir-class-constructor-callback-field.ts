type Transform = (value: number) => number;

function double(value: number): number {
    return value * 2;
}

class CallbackOwner {
    transform!: Transform;
    bias: number;

    constructor(bias: number) {
        this.bias = bias;
    }

    apply(value: number): number {
        if (!this.transform) throw new Error("missing callback");
        return this.transform(value) + this.bias;
    }
}

const owner = new CallbackOwner(4);
owner.transform = double;
console.log(owner.apply(3));
