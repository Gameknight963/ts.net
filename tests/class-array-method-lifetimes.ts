export {};
function make(payload: any) {
    class Item {
        value = 1;
        name = '';
        read(): number {return this.value;}
        hold(): any {return payload;}
    }
    return new Item();
}
let source: ReturnType<typeof make>[] = [];
export function install(payload: any, tail: any): void {
    source = tail === undefined ? [make(payload)] : [make(payload), tail];
}
export function current(): any {return source[0];}
export function release(): void {
    for (let i = 0; i < source.length; i++) source[i] = null as any;
    source = [];
}
export function success(probe: () => void): number {
    let total = 0;
    for (let i = 0; i < source.length; i++) total += source[i].read();
    probe();
    return total;
}
export function fallback(): number {
    let total = 0;
    for (let i = 0; i < source.length; i++) total += source[i].read();
    return total;
}
export function prepareThrow(late: boolean): void {
    if (late) {
        const tail = make(source[0].hold());
        tail.name = null!;
        source.push(tail);
    } else source[0].name = null!;
}
export function throwing(probe: () => void): number {
    let total = 0;
    try {
        for (let i = 0; i < source.length; i++) total += source[i].read() + source[i].name.length;
    } catch {probe(); return total;}
    return -1;
}
export function beforeThrowing(probe: () => void): number {
    let total = 0;
    try {
        for (let i = 0; i < source.length; i++) total += source[i].name.length + source[i].read();
    } catch {probe(); return total;}
    return -1;
}
export function finallyThrowing(probe: () => void): number {
    let total = 0;
    try {
        for (let i = 0; i < source.length; i++) total += source[i].read() + source[i].name.length;
    } finally {probe();}
    return total;
}
export function aliasThrowing(probe: () => void): number {
    let total = 0;
    try {
        for (let i = 0; i < source.length; i++) {
            const item = source[i];
            total += item.read() + item.name.length;
        }
    } catch {probe(); return total;}
    return -1;
}
