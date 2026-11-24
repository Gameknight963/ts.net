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
