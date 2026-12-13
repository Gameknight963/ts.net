export {};

interface Row { value: number }
interface Patch { header?: string; rows: Row[] }

function makePatches(include: boolean, withHeader: boolean): Patch[] {
    const patches: Patch[] = [];
    if (include) {
        const patch: Patch = { rows: [{ value: 3 }] };
        if (withHeader) patch.header = "header";
        patches.push(patch);
    }
    return patches as Patch[];
}

function copy(patch: Patch): Patch {
    return { ...patch, rows: patch.rows.map(row => ({ ...row, value: row.value + 7 })) };
}

const [present] = makePatches(true, true);
const [withoutHeader] = makePatches(true, false);
const [missing] = makePatches(false, false);
const first = copy(present);
const second = copy(withoutHeader);
console.log(first.header, first.rows[0].value, present.rows[0].value);
console.log(second.header === undefined, second.rows.length);
try {
    copy(missing);
} catch {
    console.log("missing receiver threw");
}
