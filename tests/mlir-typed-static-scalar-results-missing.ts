export {};

class Formatter {
    static format(code: number): unknown {
        if (code === 0) return "value";
        if (code === 1) return;
    }
}

console.log(Formatter.format(0), Formatter.format(1), Formatter.format(2));
