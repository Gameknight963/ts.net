export function make(value: number, target: object) {
    return {pure: () => value, keep: () => target};
}
export function traverse(callbacks: (() => number)[]): number {
    let total = 0;
    for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    return total;
}
export function after(callbacks: (() => number)[], release: () => number): number {
    let total = 0;
    for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    return total + release();
}
export function makeBoolean(value: number) { return () => value > 0; }
export function caught(callbacks: (() => number)[]): number {
    let total = 0;
    try {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    } catch { }
    return total;
}
export function finalize(callbacks: (() => number)[], observe: (total: number) => void): void {
    let total = 0;
    try {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    } finally { observe(total); }
}
export function insideFinally(callbacks: (() => number)[]): number {
    let total = 0;
    try { } finally {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    }
    return total;
}
export function insideCatch(callbacks: (() => number)[]): number {
    let total = 0;
    try {throw 0;} catch {
        for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
    }
    return total;
}
export function nested(callbacks: (() => number)[]): number {
    try {
        function nestedInner(): number {
            let total = 0;
            for (let i = 0; i < callbacks.length; i++) total += callbacks[i]();
            return total;
        }
        return nestedInner();
    } catch {return -1;}
}
