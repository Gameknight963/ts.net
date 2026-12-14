export {};

class Formatter {
    static format(text: boolean): unknown {
        if (text) return "value";
        return 42;
    }
}

console.log(Formatter.format(true), Formatter.format(false));
