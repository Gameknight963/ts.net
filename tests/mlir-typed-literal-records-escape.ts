export {};

function run(): number {
    const records: { value: number }[] = [];
    records.push({ value: 3 });
    const record = records[0];
    const alias = record;
    alias.value = 7;
    return record.value;
}

console.log(run());
