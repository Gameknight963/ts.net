export {};

function value(n: number): number {
    try {
        n += 2;
        if (n > 3) return n;
    } finally {
        n += 10;
        console.log("cleanup", n);
    }
    return n;
}

function runAction(action: (early: boolean) => void): void {
    action(true);
    action(false);
}

runAction((early: boolean): void => {
    try {
        if (early) return;
        console.log("try");
    } finally {
        console.log("void cleanup");
    }
    console.log("after");
});

function nested(): number {
    try {
        try { return value(3); }
        finally { console.log("inner"); }
    } finally {
        console.log("outer");
    }
}

function fail(first: boolean, last: boolean): number {
    try {
        if (first) throw new Error("try failed");
        return 4;
    } finally {
        console.log("exception cleanup");
        if (last) throw new Error("finally failed");
    }
}

function checkReplacement(first: boolean): number {
    const original = new Error("original");
    const replacement = new Error("replacement");
    try {
        try {
            if (first) throw original;
            return 5;
        } finally {
            throw replacement;
        }
    } catch (error) {
        if (error !== replacement) throw error;
        return 6;
    }
}

console.log("return", value(3), "fallthrough", value(1));
console.log("nested", nested());
try { console.log(fail(true, false)); } catch { console.log("caught try"); }
try { console.log(fail(false, true)); } catch { console.log("caught finally"); }
try { console.log(fail(true, true)); } catch { console.log("caught replacement"); }
console.log("replacement identity", checkReplacement(true), checkReplacement(false));
