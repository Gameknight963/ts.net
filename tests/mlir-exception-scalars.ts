export {};
function numbers(limit: number): number {
    let total = 0;
    for (let i = 0; i < limit; i++) {
        try {
            total += i;
            if (i === 2) throw i;
            if (i === 3) return total;
        } catch { total += 100; }
        finally { total += 10; }
    }
    return total;
}
function missing(): number | undefined {
    try { return undefined; } finally { const effect = 1; console.log(effect); }
}
function booleans(): boolean {
    try { return false; } finally { const effect = 2; console.log(effect); }
}
function replaceCheck(): number {
    try { const value: any = "wrong"; return value; }
    finally { return 8; }
}
function nestedMutation(): number {
    let value = 0;
    try {
        try { value = 1; throw 2; }
        catch { value += 3; throw 4; }
        finally { value += 5; }
    } catch { value += 6; }
    finally { value += 7; }
    return value;
}
console.log(numbers(2), numbers(5), missing(), booleans(), replaceCheck(), nestedMutation());
