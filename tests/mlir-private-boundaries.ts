export {};
function wrongField(): number {
    class C { #value = 1; read(): number { return this.#value; } }
    const read = C.prototype.read; return read.call({});
}
function wrongMethod(): number {
    class C { #read(): number { return 1; } read(): number { return this.#read(); } }
    const read = C.prototype.read; return read.call({});
}
function wrongAccessor(): number {
    class C { get #value(): number { return 1; } read(): number { return this.#value; } }
    const read = C.prototype.read; return read.call({});
}
function primitive(): boolean {
    class C { #value = 1; has(value: any): boolean { return #value in value; } }
    return new C().has(1);
}
function staticBrand(): number {
    class C { static #value = 1; static read(): number { return this.#value; } }
    class D extends C { }
    return D.read();
}
function wrongAuto(): any {
    class C { accessor value = 1; }
    const read = Object.getOwnPropertyDescriptor(C.prototype, "value")!.get!;
    return read.call({});
}
export { wrongField, wrongMethod, wrongAccessor, primitive, staticBrand, wrongAuto };
