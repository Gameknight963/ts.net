export {};

function make(payload: any) {
    class Item {
        name = 'initial';
        count = 0;
        hold(): any { return payload; }
    }
    return new Item();
}

let source: ReturnType<typeof make>[] = [];

export function install(payload: any, fallback: any): void {
    source = fallback === undefined ? [make(payload)] : [make(payload), fallback];
}

// Invoked by the native probe. Clear the SAME backing buffer before replacing
// the binding, so an obsolete buffer cannot account for a retained owner.
export function release(): void {
    for (let i = 0; i < source.length; i++) source[i] = null as any;
    source = [];
}

export function success(probe: () => void): void {
    for (let i = 0; i < source.length; i++) source[i].name = 'changed';
    probe();
}

export function fallback(): void {
    for (let i = 0; i < source.length; i++) source[i].name = 'changed';
}

export function readFallback(): number {
    let total = 0;
    for (let i = 0; i < source.length; i++) total += source[i].name.length;
    return total;
}
