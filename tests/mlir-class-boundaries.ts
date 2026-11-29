export {};
function temporal(): any {
    const read = () => C.name;
    class C { [read()](): number { return 1; } }
    return C;
}
