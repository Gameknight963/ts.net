export {};
function temporal(): any { const read = () => value; read(); let value = 1; return read; }
function writeTemporal(): number { const write = () => { value = 1; }; write(); let value = 2; return value; }
// @ts-expect-error Invoke a default-created closure before the later parameter initializes.
function defaultTemporal(read: any = (() => later)(), later = 4): any { return read; }
function variableHoist(): any { const read = () => value; const result = read(); var value: any = 1; return result; }
