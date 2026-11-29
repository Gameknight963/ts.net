export {};
function makeNumber() { return async (value: number): Promise<number> => value; }
function makeDefault() {
    return async (value: number = (() => { throw "bad default"; })()): Promise<number> => value;
}
function makePattern() { return async ({ value }: { value: number }): Promise<number> => value; }
function makeReturn() {
    return async (): Promise<number> => { const value: unknown = "wrong"; return value as number; };
}
