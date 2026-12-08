export {};

function make(base: number): (value: number) => number {
    return value => {
        base += value;
        return base;
    };
}

const callback = make(7);
console.log(callback(1), callback(2));
