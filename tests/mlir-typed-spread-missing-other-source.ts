export {};

interface Row { value: number }
interface Patch { id: number; rows: Row[] }

function makePatches(include: boolean): Patch[] {
    const patches: Patch[] = [];
    if (include) patches.push({ id: 1, rows: [{ value: 3 }] });
    return patches;
}

function copy(patch: Patch, other: Patch): Patch {
    return { ...patch, rows: other.rows.map(row => ({ ...row, value: row.value + 7 })) };
}

const [missing] = makePatches(false);
const other: Patch = { id: 2, rows: [{ value: 5 }] };
const result = copy(missing, other);
console.log(typeof result.id, result.rows[0].value);
