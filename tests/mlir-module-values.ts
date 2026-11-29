export let value = 0;
export function next(): number { return ++value; }
export const readers: (() => number)[] = [];
{ let value = 10; readers.push(() => ++value); }
{ let value = 20; readers.push(() => ++value); }
export function local(value: number): () => number { return () => ++value; }
export var before: number | undefined;
export const snapshot = before;
await 0;
before = 3;
