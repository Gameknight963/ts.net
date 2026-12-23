type Transform = (value: number, ignored: number) => number;

function double(value: number): number {
    return value * 2;
}

class CallbackOwner {
    transform!: Transform;

    apply(value: number): number {
        if (!this.transform) throw new Error("missing callback");
        return this.transform(value, 99);
    }
}

const owner = new CallbackOwner();
owner.transform = double;
console.log(double(3), owner.apply(3));
