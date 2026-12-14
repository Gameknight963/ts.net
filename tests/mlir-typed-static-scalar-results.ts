export {};

class Joiner {
    static join<T = string>(values: string[]): NoInfer<T> {
        return values.join("|") as NoInfer<T>;
    }
}

const join = Joiner.join;

class Formatter {
    static format<T = string>(values: string[]): NoInfer<T> {
        return join<T>(values);
    }
    static flag(value: boolean): unknown {
        if (value) return true;
        return false;
    }
}

const words: string[] = ["a", "b"];
console.log(Joiner.join(words), Formatter.format(["x", "y"]), Formatter.flag(false));
