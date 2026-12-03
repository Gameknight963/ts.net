export {};
class LabelRow {
    constructor(public label: string) {}
}
function writeLabels(rows: LabelRow[]): void {
    const selected = rows;
    for (let i = 0; i < selected.length; i++) selected[i].label = 'ready';
}
const firstRow = new LabelRow('first');
const middleRow = new LabelRow('middle');
const lastRow = new LabelRow('last');
const labelRows = [firstRow, firstRow, middleRow, lastRow];
Object.defineProperty(middleRow, 'label', { set(value) {
    console.log('setter sees', firstRow.label, lastRow.label, value);
    labelRows.pop();
    throw new Error('setter stopped the loop');
} });
try { writeLabels(labelRows); }
catch (error) { console.log('setter stopped', error instanceof Error, labelRows.length, lastRow.label); }
const beforeFrozen = new LabelRow('before frozen');
const frozenLabel = Object.freeze(new LabelRow('frozen label'));
try { writeLabels([beforeFrozen, frozenLabel]); }
catch (error) { console.log('frozen label', error instanceof TypeError, beforeFrozen.label, frozenLabel.label); }
