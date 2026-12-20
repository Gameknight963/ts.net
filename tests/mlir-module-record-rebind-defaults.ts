export type Options = { verbose: boolean };
export let defaults: Options = { verbose: false };
export function changeDefaults(next: Options): void { defaults = next; }
