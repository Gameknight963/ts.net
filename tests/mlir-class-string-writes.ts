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
class OtherLabelRow {
    constructor(public label: string) {}
}
const mixedLabels: LabelRow[] = [new LabelRow('first'), new OtherLabelRow('second'), new LabelRow('third')];
writeLabels(mixedLabels);
console.log('mixed layouts', mixedLabels[0].label, mixedLabels[1].label, mixedLabels[2].label);
function writeOtherLabels(rows: LabelRow[]): void {
    const selected = rows;
    for (let i = 0; i < selected.length; i++) selected[i].label = '\uD800ø';
}
writeOtherLabels([]);
writeOtherLabels(mixedLabels);
console.log('different literal', mixedLabels[0].label.charCodeAt(0), mixedLabels[1].label.charCodeAt(1), mixedLabels[2].label.length);

function labelLengths(rows: LabelRow[]): number {
    const selected = rows;
    let total = -0;
    for (let i = 0; i < selected.length; i++) total += selected[i].label.length;
    return total;
}
const shared = new LabelRow('same');
const lengthRows = [shared, new LabelRow('x'), shared, new LabelRow('last')];
console.log('label lengths', labelLengths(lengthRows));
let lengthReads = 0;
lengthRows[1].label = {get length() {
    lengthReads++;
    lengthRows.pop();
    return 9;
}} as any;
console.log('length accessor', labelLengths(lengthRows), lengthReads, lengthRows.length);
lengthRows[1].label = null as any;
try { console.log(labelLengths(lengthRows)); }
catch { console.log('null label failed'); }
console.log('negative zero', Object.is(labelLengths([]), -0), Object.is(labelLengths([new LabelRow('')]), -0));
