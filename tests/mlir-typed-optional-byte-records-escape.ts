export {};

type ExtraFields = Record<string, Uint8Array>;

function countFields(fields: ExtraFields): number {
    let length = 0;
    for (const key of Object.keys(fields)) length += fields[key].length;
    return length;
}

function uncheckedCount(fields?: ExtraFields): number {
    // @ts-expect-error Deliberately exercise an unchecked call.
    return countFields(fields);
}

console.log(uncheckedCount({ 2: new Uint8Array([3, 4]) }));
try {
    console.log(uncheckedCount());
} catch (error) {
    console.log(error instanceof TypeError);
}
