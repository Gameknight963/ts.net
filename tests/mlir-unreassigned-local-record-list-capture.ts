interface Entry { value: number }

function collect(): number {
    let entries: Entry[] = [];
    function append(value: number): void { entries.push({ value }); }
    function first(): number { return entries[0].value; }
    append(3);
    append(5);
    return first() + entries.length;
}

console.log(collect());
