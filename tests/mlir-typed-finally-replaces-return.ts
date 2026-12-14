export {};

function value(fail: boolean): number {
    try {
        if (fail) throw new Error("replaced exception");
        return 3;
    } finally {
        return 5;
    }
}

console.log(value(false), value(true));
