export {};
function make(payload: any) {
    class Item {
        value = 1;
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
