export {};
const events: string[] = [];
function mutate(): number {
    let x = 0;
    try { x = 1; throw 2; } catch { }
    return x;
}
function ordinary(mode: number): number {
    try {
        events.push("try" + mode);
        if (mode === 1) throw "failure";
        return 3;
    } catch (error) {
        events.push("catch" + String(error));
        return 4;
    } finally { events.push("finally" + mode); }
}
function override(): number {
    try { return 1; } finally { return 2; }
}
function nested(): string {
    try {
        try { throw "inner"; }
        catch (error) { events.push("inner" + error); throw "outer"; }
        finally { events.push("inner-finally"); }
    } catch (error) { return String(error); }
    finally { events.push("outer-finally"); }
}
function loops(): number {
    let sum = 0;
    for (let i = 0; i < 5; i++) {
        try {
            if (i === 1) continue;
            if (i === 3) break;
            sum += i;
        } finally { sum += 10; }
    }
    return sum;
}
function overrideJump(): number {
    let sum = 0;
    for (let i = 0; i < 4; i++) {
        try { break; }
        finally { sum += i; if (i < 2) continue; }
    }
    return sum;
}
function capture(): () => string {
    try { throw "outer"; }
    catch (error) {
        try { throw "inner"; } catch (error) { events.push(String(error)); }
        return () => String(error);
    } finally { events.push("capture-finally"); }
}
function runtimeError(): string {
    let x = 0;
    try {
        for (let i = 0; i < 3; i++) {
            x += 1;
            if (i === 1) { const value: any = null; value.missing(); }
        }
    } catch (error: any) { return error.name + ":" + x; }
    return "missed";
}
function identity(): boolean {
    const marker = { value: 1 };
    try { try { throw marker; } finally { events.push("identity"); } }
    catch (error) { return error === marker; }
}
function internalJump(): number {
    let sum = 0;
    try {
        for (let i = 0; i < 4; i++) { if (i === 1) continue; if (i === 3) break; sum += i; }
    } finally { sum += 5; }
    return sum;
}
console.log(mutate(), ordinary(0), ordinary(1), override(), nested());
console.log(loops(), overrideJump(), capture()(), runtimeError(), identity(), internalJump());
console.log(events.join("|"));
function frozen(): number {
    let value = 1;
    try { return value; } finally { value = 9; }
}
function labeled(): number {
    let sum = 0;
    outer: for (let i = 0; i < 4; i++) {
        for (let j = 0; j < 4; j++) {
            try {
                if (i === 2) break outer;
                sum += j;
                continue outer;
            } finally { sum += 10; }
        }
    }
    return sum;
}
function replaceThrow(): string {
    try {
        try { throw "original"; }
        finally { throw "replacement"; }
    } catch (error) { return String(error); }
}
function finalizerBypassesCatch(): string {
    try {
        try { return "pending"; }
        catch { events.push("wrong-catch"); }
        finally { throw new Error("finalizer"); }
    } catch (error: any) { return error.message; }
    return "missed";
}
function primitives(): string {
    let result = "";
    try { throw undefined; } catch (error) { result += typeof error; }
    try { throw null; } catch (error) { result += ":" + (error === null); }
    try { throw false; } catch (error) { result += ":" + error; }
    return result;
}
console.log(frozen(), labeled(), replaceThrow(), finalizerBypassesCatch(), primitives());
