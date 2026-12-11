export {};

function show(entries: Record<string, Uint8Array>): void {
    for (const key in entries) console.log(key);
}

show({ ["__proto__"]: new Uint8Array([1, 2]), file: new Uint8Array([3]) });
show({ __proto__: new Uint8Array([4, 5]), file: new Uint8Array([6]) });
