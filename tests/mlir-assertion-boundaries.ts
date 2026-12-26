export {};
function identity<T>(value: T): T { return value; }
function representation(): any { const values: string[] = []; return identity(values[99] + 1); }
function badNumber(): number { const value: unknown = "bad"; return value as number; }
function badBoolean(): boolean { const value: unknown = 1; return value as boolean; }
function badString(): string { const value: unknown = 1; return value as string; }
function nullString(): string { const value: unknown = null; return value as string; }
function badDeferredString(): string { const values: string[] = []; return (values[99] + 1) as string; }
export { representation, badNumber, badBoolean, badString, nullString, badDeferredString };
